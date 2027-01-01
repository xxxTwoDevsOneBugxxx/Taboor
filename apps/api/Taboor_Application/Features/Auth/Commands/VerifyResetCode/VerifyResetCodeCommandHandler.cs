using MediatR;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Auth.Common;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Auth.Commands.VerifyResetCode;

/// <summary>
/// Handler for VerifyResetCodeCommand.
/// Validates the password reset OTP code with attempt limits and extends validity window for password completion.
/// </summary>
public class VerifyResetCodeCommandHandler(
    IApplicationDbContext context,
    IPlatformSettingsService? platformSettingsService = null,
    IStringLocalizer<SettingsResources>? settingsLocalizer = null) 
    : IRequestHandler<VerifyResetCodeCommand>
{
    public async Task Handle(VerifyResetCodeCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLower();

        var authSettings = platformSettingsService is not null
            ? await platformSettingsService.GetAuthenticationSettingsAsync(cancellationToken)
            : null;
        var maxAttempts = authSettings?.OtpMaxVerificationAttempts ?? AuthenticationSettingsDefaults.OtpMaxVerificationAttempts;
        var verifiedWindow = authSettings?.OtpVerifiedWindowMinutes ?? AuthenticationSettingsDefaults.OtpVerifiedWindowMinutes;

        await OtpPolicyHelper.VerifyOtpCodeAsync(
            context,
            normalizedEmail,
            request.Code,
            OtpPurpose.PasswordReset,
            maxAttempts,
            verifiedWindow,
            settingsLocalizer,
            "The reset code is invalid or has expired.",
            cancellationToken);
    }
}
