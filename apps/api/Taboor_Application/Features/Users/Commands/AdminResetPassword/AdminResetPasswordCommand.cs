using System.Globalization;
using System.Security.Cryptography;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.Email;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Commands.AdminResetPassword;

public record AdminResetPasswordCommand(string UserId) : IRequest<Unit>;

public class AdminResetPasswordCommandHandler(
    IApplicationDbContext context,
    IEmailSender emailSender,
    IEmailTemplateService emailTemplateService,
    IAuditLogService auditLogService,
    IConfiguration configuration,
    IPlatformSettingsService? platformSettingsService = null,
    IEmailManagementService? emailManagementService = null)
    : IRequestHandler<AdminResetPasswordCommand, Unit>
{
    public async Task<Unit> Handle(AdminResetPasswordCommand request, CancellationToken ct)
    {
        var user = await context.ApplicationUsers.FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
        if (user == null)
        {
            throw AppException.NotFound("User not found.");
        }

        if (user.IsDeleted)
        {
            throw AppException.Conflict("Cannot reset password for a deleted user.");
        }

        if (user.IsCurrentlyBlocked)
        {
            throw AppException.Conflict("Cannot reset password for a blocked user.");
        }

        if (!user.IsActivated)
        {
            throw AppException.Conflict("Account is pending invitation acceptance. Resend the invitation instead.");
        }

        if (string.IsNullOrWhiteSpace(user.Email))
        {
            throw AppException.Validation("User does not have an email address.");
        }

        var normalizedEmail = user.Email.Trim().ToLowerInvariant();
        var authSettings = platformSettingsService is not null
            ? await platformSettingsService.GetAuthenticationSettingsAsync(ct)
            : null;
        var expiryMinutes = authSettings is { SectionVersion: > 0 }
            ? authSettings.PasswordResetExpiryMinutes
            : (configuration.GetValue<int?>("Users:PasswordResetExpiryMinutes") ?? authSettings?.PasswordResetExpiryMinutes ?? 60);

        var existingOtps = await context.OtpCodes
            .Where(o => o.Email == normalizedEmail && o.Purpose == OtpPurpose.PasswordReset && !o.IsUsed)
            .ToListAsync(ct);

        foreach (var existing in existingOtps)
        {
            existing.Invalidate();
        }

        var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        var otp = OtpCode.Create(normalizedEmail, code, OtpPurpose.PasswordReset, expiryMinutes);
        context.OtpCodes.Add(otp);
        await context.SaveChangesAsync(ct);

        var localization = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : null;
        var language = localization is not null
            ? localization.ResolveEffectiveLanguage(userPreferredLanguage: user.PreferredLanguage)
            : (user.PreferredLanguage ?? "en");
        if (emailManagementService is not null)
        {
            await emailManagementService.SendTemplatedEmailAsync(
                EmailTemplateKeys.PasswordResetOtp,
                normalizedEmail,
                language,
                new Dictionary<string, string?>
                {
                    ["OtpCode"] = code,
                    ["ExpiryMinutes"] = expiryMinutes.ToString(CultureInfo.InvariantCulture)
                },
                deliveryPurpose: "AdminPasswordResetOtp",
                ct: ct);
        }
        else
        {
            var html = emailTemplateService.GeneratePasswordResetEmail(code, language);
            var subject = language.StartsWith("ar") ? "طابور - إعادة تعيين كلمة المرور" : "Taboor - Password Reset";
            await emailSender.SendEmailAsync(normalizedEmail, subject, html);
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "User.PasswordResetRequested",
            EntityType: "User",
            EntityId: user.Id,
            TargetUserId: user.Id,
            Metadata: new Dictionary<string, object?> { ["expiryMinutes"] = expiryMinutes }),
            saveChanges: true,
            ct: ct);

        return Unit.Value;
    }
}
