using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Common;

internal static class UserDomainHelpers
{
    public static UserAccountStatus DeriveStatus(
        ApplicationUser user,
        UserInvitation? latestInvitation,
        DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;

        if (user.IsDeleted)
        {
            return UserAccountStatus.Deleted;
        }

        if (user.IsBlocked && (!user.BlockedUntil.HasValue || user.BlockedUntil.Value > now))
        {
            return UserAccountStatus.Blocked;
        }

        if (!user.IsActivated)
        {
            if (latestInvitation == null)
            {
                return UserAccountStatus.Invited;
            }

            if (latestInvitation.Status == InvitationStatus.Cancelled || latestInvitation.Status == InvitationStatus.Revoked)
            {
                return UserAccountStatus.InvitationCancelled;
            }

            if (latestInvitation.Status == InvitationStatus.Pending && latestInvitation.ExpiresAt <= now)
            {
                return UserAccountStatus.InvitationExpired;
            }

            return UserAccountStatus.Invited;
        }

        return UserAccountStatus.Active;
    }

    public static string GenerateSecureToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    public static string HashToken(string rawToken)
    {
        var bytes = Encoding.UTF8.GetBytes(rawToken.Trim());
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash);
    }

    public static string? MaskNationalId(string? nationalId)
    {
        if (string.IsNullOrWhiteSpace(nationalId)) return null;
        var trimmed = nationalId.Trim();
        if (trimmed.Length <= 4) return new string('*', trimmed.Length);
        return new string('*', trimmed.Length - 4) + trimmed[^4..];
    }

    public static async Task EnsureNotLastPlatformAdminAsync(
        IApplicationDbContext context,
        string targetUserId,
        CancellationToken ct)
    {
        var platformAdminNames = new[]
        {
            SD.PlatformAdmin.ToLowerInvariant(),
            SD.LegacyAdmin.ToLowerInvariant(),
            SD.LegacyPlatformAdmin.ToLowerInvariant()
        };

        var targetIsPlatformAdmin = await (
            from ur in context.UserRoles.AsNoTracking()
            join r in context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == targetUserId
                && r.IsActive
                && r.Name != null
                && platformAdminNames.Contains(r.Name.ToLower())
            select ur.RoleId
        ).AnyAsync(ct);

        if (!targetIsPlatformAdmin)
        {
            return;
        }

        var adminRoleIds = await context.Roles
            .AsNoTracking()
            .Where(r => r.IsActive && r.Name != null && platformAdminNames.Contains(r.Name.ToLower()))
            .Select(r => r.Id)
            .ToListAsync(ct);

        var otherActiveAdminUserIds = await (
            from ur in context.UserRoles.AsNoTracking()
            join u in context.ApplicationUsers.AsNoTracking() on ur.UserId equals u.Id
            where adminRoleIds.Contains(ur.RoleId)
                && u.Id != targetUserId
                && !u.IsDeleted
                && u.IsActivated
                && !u.IsBlocked
            select u.Id
        ).AnyAsync(ct);

        if (!otherActiveAdminUserIds)
        {
            throw AppException.Conflict("Cannot modify or remove the last active Platform Administrator.");
        }
    }

    public static async Task<IReadOnlyList<ApplicationRole>> ValidateRequestedRolesAsync(
        IApplicationDbContext context,
        IPlatformPermissionService permissionService,
        ICurrentUserService currentUserService,
        IReadOnlyList<string> requestedRoleIds,
        IReadOnlySet<string> existingRoleIds,
        CancellationToken ct)
    {
        var distinctIds = requestedRoleIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (distinctIds.Count == 0)
        {
            return Array.Empty<ApplicationRole>();
        }

        var roles = await context.Roles
            .Where(r => distinctIds.Contains(r.Id))
            .ToListAsync(ct);

        if (roles.Count != distinctIds.Count)
        {
            throw AppException.Validation("One or more specified roles do not exist.");
        }

        // Reject newly assigning inactive roles; preserve existing inactive assignments if retained
        foreach (var role in roles)
        {
            if (!role.IsActive && !existingRoleIds.Contains(role.Id))
            {
                throw AppException.Conflict($"Inactive role '{role.Name}' cannot be newly assigned.");
            }
        }

        // Prevent privilege escalation for non-PlatformAdmin actors
        var actorId = currentUserService.UserId;
        if (!string.IsNullOrWhiteSpace(actorId))
        {
            var actorIsPlatformAdmin = await permissionService.IsPlatformAdminAsync(actorId, ct);
            if (!actorIsPlatformAdmin)
            {
                var actorPermissions = await permissionService.GetEffectivePermissionsAsync(actorId, ct);
                foreach (var role in roles)
                {
                    if (existingRoleIds.Contains(role.Id))
                    {
                        continue;
                    }

                    if (SD.IsPlatformAdminRoleName(role.Name))
                    {
                        throw AppException.Forbidden("Only Platform Administrators can assign the PlatformAdmin role.");
                    }

                    var roleClaims = await context.RoleClaims
                        .AsNoTracking()
                        .Where(rc => rc.RoleId == role.Id && rc.ClaimType == Permissions.ClaimType && rc.ClaimValue != null)
                        .Select(rc => rc.ClaimValue!)
                        .ToListAsync(ct);

                    if (roleClaims.Any(c => !actorPermissions.Contains(c)))
                    {
                        throw AppException.Forbidden($"You cannot assign role '{role.Name}' because it grants permissions you do not possess.");
                    }
                }
            }
        }

        return roles;
    }
}
