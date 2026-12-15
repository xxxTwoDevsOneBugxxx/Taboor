using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Resources;

namespace Taboor_Application.Features.Settings.Authentication;

public sealed record AuthenticationProviderRuntimeStatus(
    bool GoogleWebConfigured,
    bool GoogleMobileConfigured,
    bool FacebookWebConfigured,
    bool FacebookMobileConfigured,
    bool AppleSupported,
    bool PhoneVerificationSupported)
{
    public bool GoogleAnyConfigured => GoogleWebConfigured || GoogleMobileConfigured;
    public bool FacebookAnyConfigured => FacebookWebConfigured || FacebookMobileConfigured;
}

public interface IAuthenticationPolicyService
{
    AuthenticationProviderRuntimeStatus GetProviderStatus();

    Task<AuthenticationSettingsStatusDto> GetAdminStatusAsync(
        AuthenticationPlatformSettings settings,
        CancellationToken ct = default);

    Task ValidateProposedSettingsAsync(
        AuthenticationPlatformSettings proposed,
        CancellationToken ct = default);

    Task<bool> CanAdminUsePasswordRecoveryAsync(
        string userId,
        CancellationToken ct = default);
}

public sealed class AuthenticationPolicyService(
    IApplicationDbContext context,
    IConfiguration configuration,
    IStringLocalizer<SettingsResources> localizer) : IAuthenticationPolicyService
{
    public AuthenticationProviderRuntimeStatus GetProviderStatus()
    {
        var googleClientId = configuration["Authentication:Google:ClientId"];
        var googleClientSecret = configuration["Authentication:Google:ClientSecret"];
        var googleIosClientId = configuration["Authentication:Google:IosClientId"];
        var googleAndroidClientId = configuration["Authentication:Google:AndroidClientId"];

        var hasValidGoogleClientId = IsConfiguredValue(googleClientId, "YOUR_GOOGLE_CLIENT_ID");
        var hasValidGoogleSecret = IsConfiguredValue(googleClientSecret, "YOUR_GOOGLE_CLIENT_SECRET");
        var googleWebConfigured = hasValidGoogleClientId && hasValidGoogleSecret;
        var googleMobileConfigured =
            hasValidGoogleClientId ||
            IsConfiguredValue(googleIosClientId, "YOUR_GOOGLE_IOS_CLIENT_ID") ||
            IsConfiguredValue(googleAndroidClientId, "YOUR_GOOGLE_ANDROID_CLIENT_ID");

        var fbAppId = configuration["Authentication:Facebook:AppId"];
        var fbAppSecret = configuration["Authentication:Facebook:AppSecret"];
        var hasValidFbAppId = IsConfiguredValue(fbAppId, "YOUR_FACEBOOK_APP_ID");
        var hasValidFbSecret = IsConfiguredValue(fbAppSecret, "YOUR_FACEBOOK_APP_SECRET");
        var facebookWebConfigured = hasValidFbAppId && hasValidFbSecret;
        var facebookMobileConfigured = hasValidFbAppId;

        return new AuthenticationProviderRuntimeStatus(
            GoogleWebConfigured: googleWebConfigured,
            GoogleMobileConfigured: googleMobileConfigured,
            FacebookWebConfigured: facebookWebConfigured,
            FacebookMobileConfigured: facebookMobileConfigured,
            AppleSupported: false,
            PhoneVerificationSupported: false);
    }

    public async Task<AuthenticationSettingsStatusDto> GetAdminStatusAsync(
        AuthenticationPlatformSettings settings,
        CancellationToken ct = default)
    {
        var providerStatus = GetProviderStatus();
        var nowUtc = DateTime.UtcNow;
        var nowOffset = DateTimeOffset.UtcNow;

        var rawUsers = await context.ApplicationUsers
            .AsNoTracking()
            .Where(u => !u.IsDeleted && u.IsActivated && !u.IsBlocked)
            .Select(u => new
            {
                u.Id,
                u.BlockedUntil,
                u.LockoutEnd,
                HasPassword = u.PasswordHash != null && u.PasswordHash != ""
            })
            .ToListAsync(ct);

        var activeUsers = rawUsers
            .Where(u =>
                (!u.BlockedUntil.HasValue || u.BlockedUntil.Value <= nowUtc) &&
                (!u.LockoutEnd.HasValue || u.LockoutEnd.Value <= nowOffset))
            .ToList();

        var activeUserIds = activeUsers.Select(u => u.Id).ToHashSet(StringComparer.Ordinal);

        var logins = await context.UserLogins
            .AsNoTracking()
            .Where(l => l.LoginProvider == "Google" || l.LoginProvider == "Facebook")
            .Select(l => new { l.UserId, l.LoginProvider })
            .ToListAsync(ct);

        var googleUserIds = logins
            .Where(l => l.LoginProvider == "Google" && activeUserIds.Contains(l.UserId))
            .Select(l => l.UserId)
            .ToHashSet(StringComparer.Ordinal);

        var facebookUserIds = logins
            .Where(l => l.LoginProvider == "Facebook" && activeUserIds.Contains(l.UserId))
            .Select(l => l.UserId)
            .ToHashSet(StringComparer.Ordinal);

        var usersWithPassword = activeUsers.Count(u => u.HasPassword);
        var passwordOnlyUsers = activeUsers.Count(u =>
            u.HasPassword && !googleUserIds.Contains(u.Id) && !facebookUserIds.Contains(u.Id));
        var googleOnlyUsers = activeUsers.Count(u =>
            !u.HasPassword && googleUserIds.Contains(u.Id) && !facebookUserIds.Contains(u.Id));
        var facebookOnlyUsers = activeUsers.Count(u =>
            !u.HasPassword && !googleUserIds.Contains(u.Id) && facebookUserIds.Contains(u.Id));

        var adminIds = await GetActiveSettingsAdminIdsAsync(activeUserIds, ct);
        var activeAdminsCount = adminIds.Count;
        var activeAdminsWithPassword = activeUsers.Count(u => adminIds.Contains(u.Id) && u.HasPassword);
        var activeAdminsWithGoogle = adminIds.Count(id => googleUserIds.Contains(id));
        var activeAdminsWithFacebook = adminIds.Count(id => facebookUserIds.Contains(id));

        var providers = new List<AuthenticationProviderStatusItemDto>
        {
            BuildProviderItem(
                key: "emailPassword",
                isSupported: true,
                isWebConfigured: true,
                isMobileConfigured: true,
                isEnabled: settings.EmailPasswordEnabled),
            BuildProviderItem(
                key: "google",
                isSupported: true,
                isWebConfigured: providerStatus.GoogleWebConfigured,
                isMobileConfigured: providerStatus.GoogleMobileConfigured,
                isEnabled: settings.GoogleEnabled),
            BuildProviderItem(
                key: "facebook",
                isSupported: true,
                isWebConfigured: providerStatus.FacebookWebConfigured,
                isMobileConfigured: providerStatus.FacebookMobileConfigured,
                isEnabled: settings.FacebookEnabled),
            BuildProviderItem(
                key: "apple",
                isSupported: false,
                isWebConfigured: false,
                isMobileConfigured: false,
                isEnabled: false),
        };

        return new AuthenticationSettingsStatusDto(
            Providers: providers,
            PhoneVerificationSupported: false,
            Accessibility: new AuthenticationAccessibilitySummaryDto(
                TotalActiveUsers: activeUsers.Count,
                UsersWithPassword: usersWithPassword,
                UsersWithGoogle: googleUserIds.Count,
                UsersWithFacebook: facebookUserIds.Count,
                PasswordOnlyUsers: passwordOnlyUsers,
                GoogleOnlyUsers: googleOnlyUsers,
                FacebookOnlyUsers: facebookOnlyUsers,
                ActiveAdminsCount: activeAdminsCount,
                ActiveAdminsWithPassword: activeAdminsWithPassword,
                ActiveAdminsWithGoogle: activeAdminsWithGoogle,
                ActiveAdminsWithFacebook: activeAdminsWithFacebook));
    }

    public async Task ValidateProposedSettingsAsync(
        AuthenticationPlatformSettings proposed,
        CancellationToken ct = default)
    {
        var status = GetProviderStatus();
        var nowUtc = DateTime.UtcNow;
        var nowOffset = DateTimeOffset.UtcNow;

        var rawUsers = await context.ApplicationUsers
            .AsNoTracking()
            .Where(u => !u.IsDeleted && u.IsActivated && !u.IsBlocked)
            .Select(u => new
            {
                u.Id,
                u.BlockedUntil,
                u.LockoutEnd,
                HasPassword = u.PasswordHash != null && u.PasswordHash != ""
            })
            .ToListAsync(ct);

        var activeUsers = rawUsers
            .Where(u =>
                (!u.BlockedUntil.HasValue || u.BlockedUntil.Value <= nowUtc) &&
                (!u.LockoutEnd.HasValue || u.LockoutEnd.Value <= nowOffset))
            .ToList();

        var activeUserIds = activeUsers.Select(u => u.Id).ToHashSet(StringComparer.Ordinal);
        var adminIds = await GetActiveSettingsAdminIdsAsync(activeUserIds, ct);

        if (adminIds.Count == 0)
        {
            if (!proposed.EmailPasswordEnabled &&
                !(proposed.GoogleEnabled && status.GoogleAnyConfigured) &&
                !(proposed.FacebookEnabled && status.FacebookAnyConfigured))
            {
                throw AppException.Validation(
                    AuthenticationSettingKeys.EmailPasswordEnabled,
                    localizer["Authentication.Validation.AdminLockoutProtection"]);
            }

            return;
        }

        var adminLogins = await context.UserLogins
            .AsNoTracking()
            .Where(l => adminIds.Contains(l.UserId) && (l.LoginProvider == "Google" || l.LoginProvider == "Facebook"))
            .Select(l => new { l.UserId, l.LoginProvider })
            .ToListAsync(ct);

        var adminGoogle = adminLogins
            .Where(l => l.LoginProvider == "Google")
            .Select(l => l.UserId)
            .ToHashSet(StringComparer.Ordinal);
        var adminFacebook = adminLogins
            .Where(l => l.LoginProvider == "Facebook")
            .Select(l => l.UserId)
            .ToHashSet(StringComparer.Ordinal);

        var usableAdmins = 0;
        var adminsWithAlternativeProvider = 0;

        foreach (var admin in activeUsers.Where(u => adminIds.Contains(u.Id)))
        {
            var canPassword = proposed.EmailPasswordEnabled && admin.HasPassword;
            var canGoogle = proposed.GoogleEnabled && status.GoogleAnyConfigured && adminGoogle.Contains(admin.Id);
            var canFacebook = proposed.FacebookEnabled && status.FacebookAnyConfigured && adminFacebook.Contains(admin.Id);

            if (canGoogle || canFacebook)
            {
                adminsWithAlternativeProvider++;
            }

            if (canPassword || canGoogle || canFacebook)
            {
                usableAdmins++;
            }
        }

        if (usableAdmins == 0 || (!proposed.EmailPasswordEnabled && adminsWithAlternativeProvider == 0))
        {
            throw AppException.Validation(
                AuthenticationSettingKeys.EmailPasswordEnabled,
                localizer["Authentication.Validation.AdminLockoutProtection"]);
        }
    }

    public async Task<bool> CanAdminUsePasswordRecoveryAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var nowUtc = DateTime.UtcNow;
        var nowOffset = DateTimeOffset.UtcNow;
        var userState = await context.ApplicationUsers
            .AsNoTracking()
            .Where(u => u.Id == userId && !u.IsDeleted && u.IsActivated && !u.IsBlocked)
            .Select(u => new { u.BlockedUntil, u.LockoutEnd })
            .FirstOrDefaultAsync(ct);

        if (userState is null ||
            (userState.BlockedUntil.HasValue && userState.BlockedUntil.Value > nowUtc) ||
            (userState.LockoutEnd.HasValue && userState.LockoutEnd.Value > nowOffset))
        {
            return false;
        }

        var adminRoles = await (
            from ur in context.UserRoles.AsNoTracking()
            join r in context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == userId && r.IsActive
            select new { r.Id, r.Name }
        ).ToListAsync(ct);

        if (adminRoles.Count == 0)
        {
            return false;
        }

        if (adminRoles.Any(r => SD.IsPlatformAdminRoleName(r.Name)))
        {
            return true;
        }

        var roleIds = adminRoles.Select(r => r.Id).ToList();
        return await context.RoleClaims
            .AsNoTracking()
            .AnyAsync(rc =>
                roleIds.Contains(rc.RoleId) &&
                rc.ClaimType == Permissions.ClaimType &&
                (rc.ClaimValue == Permissions.Settings.Manage ||
                 rc.ClaimValue == Permissions.Settings.Authentication.Manage), ct);
    }

    private async Task<HashSet<string>> GetActiveSettingsAdminIdsAsync(
        HashSet<string> activeUserIds,
        CancellationToken ct)
    {
        if (activeUserIds.Count == 0)
        {
            return [];
        }

        var userRoleRows = await (
            from ur in context.UserRoles.AsNoTracking()
            join r in context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where activeUserIds.Contains(ur.UserId) && r.IsActive
            select new { ur.UserId, r.Id, r.Name }
        ).ToListAsync(ct);

        if (userRoleRows.Count == 0)
        {
            return [];
        }

        var roleIds = userRoleRows.Select(x => x.Id).Distinct().ToList();
        var authManageRoles = await context.RoleClaims
            .AsNoTracking()
            .Where(rc =>
                roleIds.Contains(rc.RoleId) &&
                rc.ClaimType == Permissions.ClaimType &&
                (rc.ClaimValue == Permissions.Settings.Manage ||
                 rc.ClaimValue == Permissions.Settings.Authentication.Manage))
            .Select(rc => rc.RoleId)
            .Distinct()
            .ToListAsync(ct);

        var authManageSet = authManageRoles.ToHashSet(StringComparer.Ordinal);

        return userRoleRows
            .Where(x => SD.IsPlatformAdminRoleName(x.Name) || authManageSet.Contains(x.Id))
            .Select(x => x.UserId)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static AuthenticationProviderStatusItemDto BuildProviderItem(
        string key,
        bool isSupported,
        bool isWebConfigured,
        bool isMobileConfigured,
        bool isEnabled)
    {
        var anyConfigured = isWebConfigured || isMobileConfigured;
        var effectiveStatus = !isSupported
            ? "NotSupported"
            : !isEnabled
                ? "Disabled"
                : !anyConfigured
                    ? "NotConfigured"
                    : "Available";

        return new AuthenticationProviderStatusItemDto(
            ProviderKey: key,
            IsSupported: isSupported,
            IsWebConfigured: isWebConfigured,
            IsMobileConfigured: isMobileConfigured,
            IsEnabled: isEnabled,
            EffectiveStatus: effectiveStatus);
    }

    private static bool IsConfiguredValue(string? value, string placeholder)
        => !string.IsNullOrWhiteSpace(value) &&
           !string.Equals(value.Trim(), placeholder, StringComparison.OrdinalIgnoreCase);
}
