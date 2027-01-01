using System.Globalization;
using Google.Apis.Auth;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Auth.DTOs;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.Security;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using RefreshTokenEntity = Taboor_Domain.Entities.RefreshToken;

namespace Taboor_Application.Features.Auth.Commands.GoogleMobileLogin;

/// <summary>
/// Handler for GoogleMobileLoginCommand.
/// Validates Google ID token cryptographically and logs in or creates user.
/// </summary>
public class GoogleMobileLoginCommandHandler(
    UserManager<ApplicationUser> userManager,
    RoleManager<ApplicationRole> roleManager,
    ITokenService tokenService,
    IApplicationDbContext context,
    IConfiguration configuration,
    IPlatformSettingsService? platformSettingsService = null,
    IAuthenticationPolicyService? authenticationPolicyService = null,
    IStringLocalizer<SettingsResources>? settingsLocalizer = null,
    ISecurityRuntimeService? securityRuntimeService = null) 
    : IRequestHandler<GoogleMobileLoginCommand, ExternalAuthResponseDto>
{
    public async Task<ExternalAuthResponseDto> Handle(GoogleMobileLoginCommand request, CancellationToken cancellationToken)
    {
        var authSettings = platformSettingsService is not null
            ? await platformSettingsService.GetAuthenticationSettingsAsync(cancellationToken)
            : null;
        var providerStatus = authenticationPolicyService?.GetProviderStatus();

        if (authSettings is not null &&
            (!authSettings.GoogleEnabled || (providerStatus is not null && !providerStatus.GoogleMobileConfigured)))
        {
            var msg = settingsLocalizer?["Authentication.Runtime.GoogleDisabled"].Value
                ?? "Google sign-in is currently unavailable.";
            throw AppException.Forbidden(msg, "GOOGLE_AUTH_DISABLED");
        }

        GoogleJsonWebSignature.Payload payload;

        try
        {
            var allowedAudiences = new List<string>();
            var googleClientId = configuration["Authentication:Google:ClientId"];
            var iosClientId = configuration["Authentication:Google:IosClientId"] ?? "619082841226-c65esvlhc7h2p9arqiq2jl00i6d1qsor.apps.googleusercontent.com";
            var androidClientId = configuration["Authentication:Google:AndroidClientId"] ?? "619082841226-m5lfnuj0l17auih60cfj97iq96r6aik3.apps.googleusercontent.com";

            if (!string.IsNullOrEmpty(googleClientId) && googleClientId != "YOUR_GOOGLE_CLIENT_ID")
            {
                allowedAudiences.Add(googleClientId);
            }
            if (!string.IsNullOrEmpty(iosClientId))
            {
                allowedAudiences.Add(iosClientId);
            }
            if (!string.IsNullOrEmpty(androidClientId))
            {
                allowedAudiences.Add(androidClientId);
            }

            var settings = new GoogleJsonWebSignature.ValidationSettings();
            if (allowedAudiences.Count > 0)
            {
                settings.Audience = allowedAudiences;
            }

            payload = await GoogleJsonWebSignature.ValidateAsync(request.IdToken, settings);
        }
        catch (InvalidJwtException ex)
        {
            throw AppException.Unauthorized($"Invalid Google token: {ex.Message}");
        }
        catch (Exception ex)
        {
            throw AppException.Unauthorized($"Google authentication failed: {ex.Message}");
        }

        var email = payload.Email;
        var name = payload.Name ?? email;
        var providerKey = payload.Subject;

        // 1. Check if user exists by Google provider login
        var user = await userManager.FindByLoginAsync("Google", providerKey);
        if (user != null)
        {
            return await GenerateAuthResponseAsync(user, isNewUser: false, cancellationToken);
        }

        // 2. Check if user exists by email, and link login
        if (!string.IsNullOrEmpty(email))
        {
            var existingUser = await userManager.FindByEmailAsync(email);
            if (existingUser != null)
            {
                await userManager.AddLoginAsync(existingUser, new UserLoginInfo("Google", providerKey, "Google"));
                return await GenerateAuthResponseAsync(existingUser, isNewUser: false, cancellationToken);
            }
        }

        // 3. Create new user
        if (authSettings is { CustomerRegistrationEnabled: false })
        {
            var msg = settingsLocalizer?["Authentication.Runtime.CustomerRegistrationDisabled"].Value
                ?? "Public customer registration is currently disabled.";
            throw AppException.Forbidden(msg, "CUSTOMER_REGISTRATION_DISABLED");
        }

        var newUser = new ApplicationUser
        {
            FullName = name ?? string.Empty,
            Email = email,
            UserName = email,
            EmailConfirmed = !string.IsNullOrEmpty(email),
            PreferredLanguage = CultureInfo.CurrentUICulture.Name,
            CreatedAt = DateTime.UtcNow
        };

        var createResult = await userManager.CreateAsync(newUser);
        if (!createResult.Succeeded)
        {
            var errors = createResult.Errors
                .GroupBy(e => e.Code)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());
            throw AppException.Validation(errors);
        }

        if (!await roleManager.RoleExistsAsync(SD.Customer))
        {
            await roleManager.CreateAsync(new ApplicationRole { Name = SD.Customer });
        }
        await userManager.AddToRoleAsync(newUser, SD.Customer);
        await userManager.AddLoginAsync(newUser, new UserLoginInfo("Google", providerKey, "Google"));

        return await GenerateAuthResponseAsync(newUser, isNewUser: true, cancellationToken);
    }

    private async Task<ExternalAuthResponseDto> GenerateAuthResponseAsync(
        ApplicationUser user,
        bool isNewUser,
        CancellationToken cancellationToken)
    {
        if (user.IsDeleted)
        {
            throw AppException.Forbidden("This account has been deleted.");
        }

        if (user.IsCurrentlyBlocked)
        {
            throw AppException.Forbidden("This account has been blocked. Please contact support.");
        }

        if (!user.IsActivated)
        {
            throw AppException.Forbidden("Account is pending invitation acceptance.");
        }

        var secSettings = platformSettingsService is not null
            ? await platformSettingsService.GetSecuritySettingsAsync(cancellationToken)
            : null;
        var sessionId = Guid.NewGuid();
        var accessToken = await tokenService.GenerateAccessToken(user, sessionId);
        var refreshToken = tokenService.GenerateRefreshToken();
        var expiryDays = secSettings?.RefreshTokenExpiryDays ?? 7;
        var refreshTokenExpiry = DateTime.UtcNow.AddDays(expiryDays);

        if (securityRuntimeService is not null && secSettings is not null)
        {
            await securityRuntimeService.EnsureSessionCapacityAsync(user.Id, secSettings.MaxConcurrentSessions, cancellationToken);
        }

        user.RecordLogin();
        var refreshTokenEntity = RefreshTokenEntity.CreateSession(
            user.Id,
            TokenHasher.Hash(refreshToken),
            refreshTokenExpiry,
            sessionId,
            "mobile",
            "Google Sign-In",
            null,
            null,
            null);
        context.RefreshTokens.Add(refreshTokenEntity);
        await context.SaveChangesAsync(cancellationToken);

        if (securityRuntimeService is not null && secSettings is not null)
        {
            await securityRuntimeService.NotifyNewSessionAsync(
                user,
                sessionId,
                "mobile",
                "Google Sign-In",
                null,
                secSettings,
                cancellationToken);
        }

        var hasPassword = await userManager.HasPasswordAsync(user);

        return new ExternalAuthResponseDto(
            Email: user.Email,
            IsNewUser: isNewUser,
            HasPassword: hasPassword,
            Token: accessToken,
            RefreshToken: refreshToken,
            RefreshTokenExpiry: refreshTokenExpiry,
            Message: "Google login successful");
    }
}
