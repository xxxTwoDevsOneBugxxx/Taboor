using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Roles.Common;

internal static class RolePermissionValidationHelper
{
    public static async Task<IReadOnlyList<string>> ValidateAndNormalizeAsync(
        IReadOnlyList<string>? permissions,
        ICurrentUserService currentUserService,
        IPlatformPermissionService permissionService,
        IPermissionLocalizer localizer,
        CancellationToken ct)
    {
        if (permissions == null || permissions.Count == 0)
        {
            return Array.Empty<string>();
        }

        var normalized = new List<string>(permissions.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var raw in permissions)
        {
            var key = raw?.Trim() ?? string.Empty;

            if (!seen.Add(key))
            {
                throw AppException.Validation(
                    localizer.GetMessage("Errors.DuplicatePermission", key),
                    RoleErrorCodes.DuplicatePermission);
            }

            if (!key.StartsWith(Permissions.PlatformPrefix, StringComparison.Ordinal))
            {
                throw AppException.Validation(
                    localizer.GetMessage("Errors.TenantPermissionForbidden", key),
                    RoleErrorCodes.TenantPermissionForbidden);
            }

            if (!PermissionRegistry.Default.IsValid(key))
            {
                throw AppException.Validation(
                    localizer.GetMessage("Errors.InvalidPermission", key),
                    RoleErrorCodes.InvalidPermission);
            }

            normalized.Add(key);
        }

        // Prevent privilege escalation: non-PlatformAdmin actors can only delegate permissions they themselves possess
        var actorId = currentUserService.UserId;
        if (!string.IsNullOrWhiteSpace(actorId))
        {
            var isPlatformAdmin = await permissionService.IsPlatformAdminAsync(actorId, ct);
            if (!isPlatformAdmin)
            {
                var actorPermissions = await permissionService.GetEffectivePermissionsAsync(actorId, ct);
                foreach (var perm in normalized)
                {
                    if (!actorPermissions.Contains(perm))
                    {
                        throw AppException.Forbidden(
                            localizer.GetMessage("Errors.PrivilegeEscalationDenied"),
                            RoleErrorCodes.PrivilegeEscalationDenied);
                    }
                }
            }
        }

        return normalized;
    }
}
