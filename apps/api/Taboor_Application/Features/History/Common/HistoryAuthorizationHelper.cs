using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;

namespace Taboor_Application.Features.History.Common;

public sealed record HistoryAccessContext(
    string UserId,
    bool CanViewSensitiveData,
    IReadOnlySet<string> AllowedModules
);

public static class HistoryAuthorizationHelper
{
    private static readonly Dictionary<string, string> ModuleViewPermissions = new(StringComparer.OrdinalIgnoreCase)
    {
        [HistoryModuleKeys.Roles] = Permissions.Roles.View,
        [HistoryModuleKeys.Users] = Permissions.Users.View,
        [HistoryModuleKeys.Plans] = Permissions.Plans.View,
        [HistoryModuleKeys.Tenants] = Permissions.Tenants.View,
        [HistoryModuleKeys.Subscriptions] = Permissions.Subscriptions.View,
        [HistoryModuleKeys.Features] = Permissions.Features.View,
        [HistoryModuleKeys.History] = Permissions.History.View,
        [HistoryModuleKeys.Reports] = Permissions.Reports.View,
        [HistoryModuleKeys.Support] = Permissions.Support.ViewAssigned,
        [HistoryModuleKeys.Settings] = Permissions.Settings.ViewHistory
    };

    public static IReadOnlySet<string> GetAllowedModules(IReadOnlySet<string> effectivePermissions)
    {
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (moduleKey, requiredPermission) in ModuleViewPermissions)
        {
            if (effectivePermissions.Contains(requiredPermission))
            {
                allowed.Add(moduleKey);
            }
        }
        if (effectivePermissions.Contains(Permissions.Support.ViewAll) ||
            effectivePermissions.Contains(Permissions.Support.ViewUnassigned) ||
            effectivePermissions.Contains(Permissions.Support.ManageSettings))
        {
            allowed.Add(HistoryModuleKeys.Support);
        }
        return allowed;
    }

    public static async Task<HistoryAccessContext> ResolvePlatformAccessAsync(
        ICurrentUserService currentUserService,
        IPlatformPermissionService permissionService,
        CancellationToken ct)
    {
        var userId = currentUserService.UserId;
        if (string.IsNullOrWhiteSpace(userId) || !currentUserService.IsAuthenticated)
        {
            throw AppException.Unauthorized("Authentication is required.");
        }

        var isPlatformAdmin = await permissionService.IsPlatformAdminAsync(userId, ct);
        if (isPlatformAdmin)
        {
            return new HistoryAccessContext(
                userId,
                CanViewSensitiveData: true,
                AllowedModules: new HashSet<string>(HistoryModuleKeys.PlatformModules, StringComparer.OrdinalIgnoreCase));
        }

        var effectivePermissions = await permissionService.GetEffectivePermissionsAsync(userId, ct);
        if (!effectivePermissions.Contains(Permissions.History.View))
        {
            throw AppException.Forbidden("You do not have permission to view history logs.");
        }

        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (moduleKey, requiredPermission) in ModuleViewPermissions)
        {
            if (effectivePermissions.Contains(requiredPermission))
            {
                allowed.Add(moduleKey);
            }
        }

        var canViewSensitive = effectivePermissions.Contains(Permissions.History.ViewSensitiveData);
        return new HistoryAccessContext(userId, canViewSensitive, allowed);
    }

    public static string? GetRequiredPermissionForModule(string moduleKey)
        => ModuleViewPermissions.TryGetValue(moduleKey, out var permission) ? permission : null;
}
