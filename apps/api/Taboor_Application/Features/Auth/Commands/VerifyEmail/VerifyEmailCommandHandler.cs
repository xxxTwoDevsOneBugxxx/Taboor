using MediatR;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Auth.Common;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Auth.Commands.VerifyEmail;

/// <summary>
/// Handler for VerifyEmailCommand.
/// Verifies the OTP code against database with attempt limits and extends its validity for registration completion.
/// </summary>
public class VerifyEmailCommandHandler(
    IApplicationDbContext context,
    IPlatformSettingsService? platformSettingsService = null,
    IStringLocalizer<SettingsResources>? settingsLocalizer = null) 
    : IRequestHandler<VerifyEmailCommand>
{
    public async Task Handle(VerifyEmailCommand request, CancellationToken cancellationToken)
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

        var maxAttempts = authSettings?.OtpMaxVerificationAttempts ?? AuthenticationSettingsDefaults.OtpMaxVerificationAttempts;
        var verifiedWindow = authSettings?.OtpVerifiedWindowMinutes ?? AuthenticationSettingsDefaults.OtpVerifiedWindowMinutes;

        await OtpPolicyHelper.VerifyOtpCodeAsync(
            context,
            normalizedEmail,
            request.Code,
            OtpPurpose.EmailVerification,
            maxAttempts,
            verifiedWindow,
            settingsLocalizer,
            "The verification code is invalid or has expired.",
            cancellationToken);
    }
}
