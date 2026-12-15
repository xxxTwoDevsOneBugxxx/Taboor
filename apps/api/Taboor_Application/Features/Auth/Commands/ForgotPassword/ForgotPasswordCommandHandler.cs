using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Auth.Common;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.Email;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Auth.Commands.ForgotPassword;

/// <summary>
/// Handler for ForgotPasswordCommand.
/// Generates a password reset OTP and emails it without leaking account existence.
/// </summary>
public class ForgotPasswordCommandHandler(
    UserManager<ApplicationUser> userManager,
    IApplicationDbContext context,
    IEmailSender emailSender,
    IEmailTemplateService emailTemplateService,
    IPlatformSettingsService? platformSettingsService = null,
    IStringLocalizer<SettingsResources>? settingsLocalizer = null,
    IEmailManagementService? emailManagementService = null) 
    : IRequestHandler<ForgotPasswordCommand>
{
    public async Task Handle(ForgotPasswordCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLower();

        var authSettings = platformSettingsService is not null
            ? await platformSettingsService.GetAuthenticationSettingsAsync(cancellationToken)
            : null;
        var expiryMinutes = authSettings?.OtpExpiryMinutes ?? AuthenticationSettingsDefaults.OtpExpiryMinutes;
        var cooldownSeconds = authSettings?.OtpResendCooldownSeconds ?? AuthenticationSettingsDefaults.OtpResendCooldownSeconds;

        var user = await userManager.FindByEmailAsync(normalizedEmail);
        if (user == null)
        {
            // Security: Prevent account enumeration, do not reveal whether the email exists
            return;
        }

        var resetCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        if (cooldownSeconds > 0)
        {
            await using var resendLock = await OtpPolicyHelper.AcquireResendLockScopeAsync(
                context,
                normalizedEmail,
                OtpPurpose.PasswordReset,
                cancellationToken);
            await OtpPolicyHelper.EnforceResendCooldownAsync(
                context,
                normalizedEmail,
                OtpPurpose.PasswordReset,
                cooldownSeconds,
                settingsLocalizer,
                cancellationToken);

            await InvalidateAndCreateOtpAsync(normalizedEmail, resetCode, expiryMinutes, cancellationToken);
            await resendLock.CompleteAsync(cancellationToken);
        }
        else
        {
            await InvalidateAndCreateOtpAsync(normalizedEmail, resetCode, expiryMinutes, cancellationToken);
        }

        // 4. Send email template
        var localization = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(cancellationToken)
            : null;
        var language = localization is not null
            ? localization.ResolveEffectiveLanguage(userPreferredLanguage: user.PreferredLanguage)
            : (user.PreferredLanguage ?? CultureInfo.CurrentUICulture.Name);
        var isArabic = language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
        if (emailManagementService is not null)
        {
            await emailManagementService.SendTemplatedEmailAsync(
                EmailTemplateKeys.PasswordResetOtp,
                normalizedEmail,
                language,
                new Dictionary<string, string?>
                {
                    ["OtpCode"] = resetCode,
                    ["ExpiryMinutes"] = expiryMinutes.ToString(CultureInfo.InvariantCulture)
                },
                deliveryPurpose: "PasswordResetOtp",
                ct: cancellationToken);
        }
        else
        {
            var emailBody = emailTemplateService.GeneratePasswordResetEmail(resetCode, language);
            var plainText = isArabic
                ? $"رمز إعادة تعيين كلمة المرور الخاص بك في طابور هو: {resetCode}\n\nهذا الرمز صالح لمدة {expiryMinutes} دقيقة.\nيرجى عدم مشاركة هذا الرمز مع أي شخص."
                : $"Your Taboor password reset code is: {resetCode}\n\nThis code is valid for {expiryMinutes} minutes.\nPlease do not share this code with anyone.";
            await emailSender.SendEmailAsync(normalizedEmail, "[Taboor] Password reset verification code", emailBody, plainText);
        }
    }

    private async Task InvalidateAndCreateOtpAsync(
        string normalizedEmail,
        string resetCode,
        int expiryMinutes,
        CancellationToken cancellationToken)
    {
        var activeOtps = await context.OtpCodes
            .Where(o => o.Email == normalizedEmail && o.Purpose == OtpPurpose.PasswordReset && !o.IsUsed)
            .ToListAsync(cancellationToken);

        foreach (var otp in activeOtps)
        {
            otp.Invalidate();
        }

        var newOtp = OtpCode.Create(normalizedEmail, resetCode, OtpPurpose.PasswordReset, expiryMinutes);
        context.OtpCodes.Add(newOtp);
        await context.SaveChangesAsync(cancellationToken);
    }
}
