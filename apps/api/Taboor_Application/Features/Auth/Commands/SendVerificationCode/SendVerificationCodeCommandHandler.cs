using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Auth.Common;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.Email;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Auth.Commands.SendVerificationCode;

/// <summary>
/// Handler for SendVerificationCodeCommand.
/// Enforces registration policy, OTP resend cooldown, email uniqueness, invalidates stale codes, creates a new OTP code, and emails it.
/// </summary>
public class SendVerificationCodeCommandHandler(
    UserManager<ApplicationUser> userManager,
    IApplicationDbContext context,
    IEmailSender emailSender,
    IEmailTemplateService emailTemplateService,
    IPlatformSettingsService? platformSettingsService = null,
    IStringLocalizer<SettingsResources>? settingsLocalizer = null,
    IEmailManagementService? emailManagementService = null) 
    : IRequestHandler<SendVerificationCodeCommand>
{
    public async Task Handle(SendVerificationCodeCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLower();

        var authSettings = platformSettingsService is not null
            ? await platformSettingsService.GetAuthenticationSettingsAsync(cancellationToken)
            : null;

        if (authSettings is { CustomerRegistrationEnabled: false })
        {
            var message = settingsLocalizer is not null
                ? settingsLocalizer["Authentication.Runtime.CustomerRegistrationDisabled"].Value
                : "Public customer registration is currently disabled.";
            throw AppException.Forbidden(message, "CUSTOMER_REGISTRATION_DISABLED");
        }

        // 1. Check if email is already registered
        var existingUser = await userManager.FindByEmailAsync(normalizedEmail);
        if (existingUser != null)
        {
            throw AppException.Conflict("This email is already registered.");
        }

        var expiryMinutes = authSettings?.OtpExpiryMinutes ?? AuthenticationSettingsDefaults.OtpExpiryMinutes;
        var cooldownSeconds = authSettings?.OtpResendCooldownSeconds ?? AuthenticationSettingsDefaults.OtpResendCooldownSeconds;
        var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        if (cooldownSeconds > 0)
        {
            await using var resendLock = await OtpPolicyHelper.AcquireResendLockScopeAsync(
                context,
                normalizedEmail,
                OtpPurpose.EmailVerification,
                cancellationToken);
            await OtpPolicyHelper.EnforceResendCooldownAsync(
                context,
                normalizedEmail,
                OtpPurpose.EmailVerification,
                cooldownSeconds,
                settingsLocalizer,
                cancellationToken);

            await InvalidateAndCreateOtpAsync(normalizedEmail, code, expiryMinutes, cancellationToken);
            await resendLock.CompleteAsync(cancellationToken);
        }
        else
        {
            await InvalidateAndCreateOtpAsync(normalizedEmail, code, expiryMinutes, cancellationToken);
        }

        // 5. Generate template and send verification email
        var localization = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(cancellationToken)
            : null;
        var language = localization is not null
            ? localization.ResolveEffectiveLanguage(explicitLanguage: CultureInfo.CurrentUICulture.Name)
            : CultureInfo.CurrentUICulture.Name;
        var isArabic = language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
        if (emailManagementService is not null)
        {
            await emailManagementService.SendTemplatedEmailAsync(
                EmailTemplateKeys.EmailVerificationOtp,
                normalizedEmail,
                language,
                new Dictionary<string, string?>
                {
                    ["OtpCode"] = code,
                    ["ExpiryMinutes"] = expiryMinutes.ToString(CultureInfo.InvariantCulture)
                },
                deliveryPurpose: "EmailVerificationOtp",
                ct: cancellationToken);
        }
        else
        {
            var emailBody = emailTemplateService.GenerateVerificationEmail(code, language);
            var plainText = isArabic
                ? $"رمز التحقق الخاص بك في طابور هو: {code}\n\nهذا الرمز صالح لمدة {expiryMinutes} دقيقة.\nيرجى عدم مشاركة هذا الرمز مع أي شخص."
                : $"Your Taboor verification code is: {code}\n\nThis code is valid for {expiryMinutes} minutes.\nPlease do not share this code with anyone.";
            await emailSender.SendEmailAsync(normalizedEmail, "[Taboor] Email verification code", emailBody, plainText);
        }
    }

    private async Task InvalidateAndCreateOtpAsync(
        string normalizedEmail,
        string code,
        int expiryMinutes,
        CancellationToken cancellationToken)
    {
        var activeOtps = await context.OtpCodes
            .Where(o => o.Email == normalizedEmail && o.Purpose == OtpPurpose.EmailVerification && !o.IsUsed)
            .ToListAsync(cancellationToken);

        foreach (var otp in activeOtps)
        {
            otp.Invalidate();
        }

        var newOtp = OtpCode.Create(normalizedEmail, code, OtpPurpose.EmailVerification, expiryMinutes);
        context.OtpCodes.Add(newOtp);
        await context.SaveChangesAsync(cancellationToken);
    }
}
