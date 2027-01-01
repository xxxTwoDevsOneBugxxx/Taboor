using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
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

namespace Taboor_Application.Features.Auth.Commands.Login;

/// <summary>
/// Handler for authenticating a user and issuing JWT access &amp; refresh tokens.
/// </summary>
public class LoginCommandHandler(
    UserManager<ApplicationUser> userManager,
    ITokenService tokenService,
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformSettingsService? platformSettingsService = null,
    IAuthenticationPolicyService? authenticationPolicyService = null,
    IStringLocalizer<SettingsResources>? settingsLocalizer = null,
    ISecurityRuntimeService? securityRuntimeService = null,
    IAuditLogService? auditLogService = null)
    : IRequestHandler<LoginCommand, LoginResponseDto>
{
    public async Task<LoginResponseDto> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var authSettings = platformSettingsService is not null
            ? await platformSettingsService.GetAuthenticationSettingsAsync(cancellationToken)
            : null;
        var secSettings = platformSettingsService is not null
            ? await platformSettingsService.GetSecuritySettingsAsync(cancellationToken)
            : null;

        var normalizedEmail = request.Email.Trim().ToLower();
        var user = await userManager.FindByEmailAsync(normalizedEmail);

        if (user == null || user.IsDeleted)
        {
            throw AppException.Unauthorized("Invalid email or password.");
        }

        // 1. Account status checks
        if (!user.IsActivated)
        {
            throw AppException.Forbidden("Account is pending invitation acceptance.");
        }

        if (user.IsCurrentlyBlocked)
        {
            throw AppException.Forbidden("This account has been blocked. Please contact support.");
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            var lockoutEnd = await userManager.GetLockoutEndDateAsync(user);
            throw AppException.Forbidden($"Account is locked out until {lockoutEnd?.LocalDateTime:yyyy-MM-dd HH:mm:ss}.");
        }

        // 2. Validate password with ASP.NET Identity
        var passwordValid = await userManager.CheckPasswordAsync(user, request.Password);
        if (!passwordValid)
        {
            var lockoutEnabled = secSettings?.AccountLockoutEnabled ?? true;
            if (lockoutEnabled)
            {
                var maxAttempts = secSettings?.MaxFailedLoginAttempts ?? 10;
                var lockoutMinutes = secSettings?.AccountLockoutMinutes ?? 120;

                if (maxAttempts == 10 && lockoutMinutes == 120)
                {
                    await userManager.AccessFailedAsync(user);

                    if (await userManager.IsLockedOutAsync(user))
                    {
                        var lockoutEnd = await userManager.GetLockoutEndDateAsync(user);
                        if (securityRuntimeService is not null && secSettings is not null && lockoutEnd.HasValue)
                        {
                            await securityRuntimeService.NotifyAccountLockoutAsync(user, lockoutEnd.Value, secSettings, cancellationToken);
                        }

                        throw AppException.Forbidden("Account has been locked due to multiple failed login attempts.");
                    }
                }
                else if (user.LockoutEnabled)
                {
                    await context.ApplicationUsers
                        .Where(u => u.Id == user.Id)
                        .ExecuteUpdateAsync(s => s.SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount + 1), cancellationToken);

                    var updatedCount = await context.ApplicationUsers
                        .AsNoTracking()
                        .Where(u => u.Id == user.Id)
                        .Select(u => u.AccessFailedCount)
                        .FirstOrDefaultAsync(cancellationToken);

                    if (updatedCount >= maxAttempts)
                    {
                        var lockoutEnd = DateTimeOffset.UtcNow.AddMinutes(lockoutMinutes);
                        await context.ApplicationUsers
                            .Where(u => u.Id == user.Id)
                            .ExecuteUpdateAsync(s => s
                                .SetProperty(u => u.LockoutEnd, lockoutEnd)
                                .SetProperty(u => u.AccessFailedCount, 0), cancellationToken);

                        if (securityRuntimeService is not null && secSettings is not null)
                        {
                            await securityRuntimeService.NotifyAccountLockoutAsync(user, lockoutEnd, secSettings, cancellationToken);
                        }

                        throw AppException.Forbidden("Account has been locked due to multiple failed login attempts.");
                    }
                }
            }

            throw AppException.Unauthorized("Invalid email or password.");
        }

        // Reset failed attempt counter on successful login
        await userManager.ResetAccessFailedCountAsync(user);

        if (authSettings is not null &&
            (!authSettings.EmailPasswordEnabled || (authSettings.EmailVerificationRequired && !user.EmailConfirmed)))
        {
            var isAdminRecovery = authenticationPolicyService is not null &&
                                  await authenticationPolicyService.CanAdminUsePasswordRecoveryAsync(user.Id, cancellationToken);

            if (!authSettings.EmailPasswordEnabled && !isAdminRecovery)
            {
                var message = settingsLocalizer is not null
                    ? settingsLocalizer["Authentication.Runtime.EmailPasswordDisabled"].Value
                    : "Email and password sign-in is currently disabled.";
                throw AppException.Forbidden(message, "EMAIL_PASSWORD_DISABLED");
            }

            if (authSettings.EmailVerificationRequired && !user.EmailConfirmed && !isAdminRecovery)
            {
                var message = settingsLocalizer is not null
                    ? settingsLocalizer["Authentication.Runtime.EmailVerificationRequired"].Value
                    : "Please verify your email address before signing in.";
                throw AppException.Forbidden(message, "EMAIL_VERIFICATION_REQUIRED");
            }

            if (isAdminRecovery && !authSettings.EmailPasswordEnabled && auditLogService is not null)
            {
                await auditLogService.WriteAsync(
                    new AuditLogEntry(
                        Action: "Authentication.AdminRecoveryLogin",
                        EntityType: "User",
                        EntityId: user.Id,
                        TargetUserId: user.Id,
                        ResourceNameSnapshot: user.FullName,
                        Scope: HistoryScope.Platform,
                        ActorUserIdOverride: user.Id),
                    saveChanges: true,
                    ct: cancellationToken);
            }
        }

        // 3. Retrieve user roles
        var roles = await userManager.GetRolesAsync(user);
        var primaryRole = roles.FirstOrDefault() ?? "Customer";

        // 4. Generate session-aware JWT and cryptographic refresh token
        var sessionId = Guid.NewGuid();
        var accessToken = await tokenService.GenerateAccessToken(user, sessionId);
        var rawRefreshToken = tokenService.GenerateRefreshToken();
        var expiryDays = secSettings is not null
            ? (request.RememberMe ? secSettings.RememberMeExpiryDays : secSettings.RefreshTokenExpiryDays)
            : (request.RememberMe ? 30 : 7);
        var refreshTokenExpiry = DateTime.UtcNow.AddDays(expiryDays);

        if (securityRuntimeService is not null && secSettings is not null)
        {
            await securityRuntimeService.EnsureSessionCapacityAsync(user.Id, secSettings.MaxConcurrentSessions, cancellationToken);
        }

        user.RecordLogin();

        // 5. Persist hashed refresh token & session metadata directly via IApplicationDbContext
        var refreshTokenEntity = RefreshTokenEntity.CreateSession(
            user.Id,
            TokenHasher.Hash(rawRefreshToken),
            refreshTokenExpiry,
            sessionId,
            currentUserService.ClientType,
            currentUserService.DeviceName,
            currentUserService.OperatingSystem,
            currentUserService.Browser,
            currentUserService.IpAddress,
            isRememberMe: request.RememberMe);

        context.RefreshTokens.Add(refreshTokenEntity);
        await context.SaveChangesAsync(cancellationToken);

        if (securityRuntimeService is not null && secSettings is not null)
        {
            await securityRuntimeService.NotifyNewSessionAsync(
                user,
                sessionId,
                currentUserService.ClientType,
                currentUserService.Browser,
                currentUserService.OperatingSystem,
                secSettings,
                cancellationToken);
        }

        // 6. Project to UserDto and return response
        var userDto = new UserDto(
            user.Id,
            user.FullName,
            user.Email ?? normalizedEmail,
            user.PhoneNumber,
            user.NationalId,
            user.PreferredLanguage,
            user.NoShowCount,
            user.IsCurrentlyBlocked,
            primaryRole,
            user.IsLocked,
            user.CreatedAt);

        return new LoginResponseDto(
            accessToken,
            rawRefreshToken,
            refreshTokenExpiry,
            userDto);
    }
}
