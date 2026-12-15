using System.Data;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Auth.DTOs;
using Taboor_Application.Features.Settings.Security;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using RefreshTokenEntity = Taboor_Domain.Entities.RefreshToken;

namespace Taboor_Application.Features.Auth.Commands.RefreshToken;

/// <summary>
/// Handler for RefreshTokenCommand.
/// Enforces reuse detection, token rotation, revocation check, and issues a new token pair.
/// </summary>
public class RefreshTokenCommandHandler(
    UserManager<ApplicationUser> userManager,
    ITokenService tokenService,
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    ISessionValidationService sessionValidationService,
    IPlatformSettingsService? platformSettingsService = null) 
    : IRequestHandler<RefreshTokenCommand, TokenResponseDto>
{
    public async Task<TokenResponseDto> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        var hashedToken = TokenHasher.Hash(request.RefreshToken);

        // 1. Locate the stored refresh token by hash
        var storedToken = await context.RefreshTokens
            .FirstOrDefaultAsync(rt => rt.Token == hashedToken, cancellationToken);

        if (storedToken == null)
        {
            throw AppException.Unauthorized("Invalid refresh token.");
        }

        // 2. Reuse (theft) detection: If already used, revoke all tokens for this user family
        if (storedToken.IsUsed)
        {
            var activeUserTokens = await context.RefreshTokens
                .Where(rt => rt.UserId == storedToken.UserId && !rt.IsRevoked)
                .ToListAsync(cancellationToken);

            foreach (var token in activeUserTokens)
            {
                token.Revoke(storedToken.UserId, "Refresh token reuse detected");
            }

            var compromisedUser = await userManager.FindByIdAsync(storedToken.UserId);
            compromisedUser?.MarkAllSessionsRevoked();
            await context.SaveChangesAsync(cancellationToken);
            sessionValidationService.InvalidateUser(storedToken.UserId);

            throw AppException.Unauthorized("Refresh token reuse detected. All active sessions have been revoked for security.");
        }

        // 3. Revocation check
        if (storedToken.IsRevoked)
        {
            throw AppException.Unauthorized("Refresh token has been revoked.");
        }

        // 4. Expiration check
        if (storedToken.Expiry <= DateTime.UtcNow)
        {
            throw AppException.Unauthorized("Refresh token has expired.");
        }

        // 5. User lookup & status checks
        var user = await userManager.FindByIdAsync(storedToken.UserId);
        if (user == null || user.IsDeleted || user.IsCurrentlyBlocked || !user.IsActivated)
        {
            throw AppException.Unauthorized("User not found or account is inactive/blocked.");
        }

        // 6. Single-use rotation: Atomically claim current token in DB to prevent concurrent refresh/revocation races
        var sessionId = storedToken.SessionId == Guid.Empty ? Guid.NewGuid() : storedToken.SessionId;
        var newAccessToken = await tokenService.GenerateAccessToken(user, sessionId);
        var newRefreshToken = tokenService.GenerateRefreshToken();
        var secSettings = platformSettingsService is not null
            ? await platformSettingsService.GetSecuritySettingsAsync(cancellationToken)
            : null;
        var expiryDays = secSettings is not null
            ? (storedToken.IsRememberMe ? secSettings.RememberMeExpiryDays : secSettings.RefreshTokenExpiryDays)
            : (storedToken.IsRememberMe ? 30 : 7);
        var newExpiry = DateTime.UtcNow.AddDays(expiryDays);

        await using (var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken))
        {
            var claimed = await context.RefreshTokens
                .Where(rt => rt.Id == storedToken.Id && !rt.IsUsed && !rt.IsRevoked)
                .ExecuteUpdateAsync(s => s.SetProperty(rt => rt.IsUsed, true), cancellationToken);

            if (claimed == 0)
            {
                throw AppException.Unauthorized("Refresh token has already been used or revoked.");
            }

            // 7. Generate new token pair preserving SessionId
            var newRefreshTokenEntity = RefreshTokenEntity.CreateSession(
                user.Id,
                TokenHasher.Hash(newRefreshToken),
                newExpiry,
                sessionId,
                storedToken.ClientType ?? currentUserService.ClientType,
                storedToken.DeviceName ?? currentUserService.DeviceName,
                storedToken.OperatingSystem ?? currentUserService.OperatingSystem,
                storedToken.Browser ?? currentUserService.Browser,
                currentUserService.IpAddress ?? storedToken.IpAddress,
                isRememberMe: storedToken.IsRememberMe);
            context.RefreshTokens.Add(newRefreshTokenEntity);

            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // 8. Map user details to UserDto
        var roles = await userManager.GetRolesAsync(user);
        var primaryRole = roles.FirstOrDefault() ?? SD.Customer;
        var userDto = new UserDto(
            user.Id,
            user.FullName,
            user.Email ?? string.Empty,
            user.PhoneNumber,
            user.NationalId,
            user.PreferredLanguage,
            user.NoShowCount,
            user.IsCurrentlyBlocked,
            primaryRole,
            user.IsLocked,
            user.CreatedAt);

        return new TokenResponseDto(
            newAccessToken,
            newRefreshToken,
            newExpiry,
            userDto);
    }
}
