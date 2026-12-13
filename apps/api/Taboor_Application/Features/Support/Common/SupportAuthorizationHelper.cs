using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Support.Common;

public static class SupportAuthorizationHelper
{
    public static async Task<(bool IsAdmin, IReadOnlySet<string> Permissions, string DisplayName)> ResolveUserAsync(
        IApplicationDbContext context,
        ICurrentUserService currentUser,
        IPlatformPermissionService permissionService,
        CancellationToken ct)
    {
        var userId = currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId) || !currentUser.IsAuthenticated)
        {
            throw Taboor_Application.Common.Exceptions.AppException.Unauthorized("Authentication is required.");
        }

        var isAdmin = await permissionService.IsPlatformAdminAsync(userId, ct);
        var perms = isAdmin
            ? PermissionRegistry.Default.AllKeys
            : await permissionService.GetEffectivePermissionsAsync(userId, ct);

        var name = await context.ApplicationUsers
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.FullName ?? u.Email)
            .FirstOrDefaultAsync(ct) ?? userId;

        return (isAdmin, perms, name);
    }

    public static bool HasAnySupportStaffAccess(bool isAdmin, IReadOnlySet<string> perms) =>
        isAdmin ||
        perms.Contains(Permissions.Support.ViewAll) ||
        perms.Contains(Permissions.Support.ViewAssigned) ||
        perms.Contains(Permissions.Support.ViewUnassigned) ||
        perms.Contains(Permissions.Support.ManageSettings) ||
        perms.Contains(Permissions.Support.ViewReports);

    public static bool CanViewTicket(
        SupportTicket ticket,
        string userId,
        bool isAdmin,
        IReadOnlySet<string> perms,
        bool isTenantMemberForTicket = false)
    {
        if (isAdmin || perms.Contains(Permissions.Support.ViewAll)) return true;
        if (ticket.OwnerUserId == userId) return true;
        if (ticket.AssignedAgentId == userId && perms.Contains(Permissions.Support.ViewAssigned)) return true;
        if (ticket.AssignedAgentId is null && perms.Contains(Permissions.Support.ViewUnassigned)) return true;
        if (isTenantMemberForTicket && ticket.Source == TicketSource.BusinessDashboard) return true;
        return false;
    }

    public static void EnsurePermission(bool isAdmin, IReadOnlySet<string> perms, string requiredPermission)
    {
        if (isAdmin || perms.Contains(requiredPermission)) return;
        throw Taboor_Application.Common.Exceptions.AppException.Forbidden($"Missing required permission: {requiredPermission}");
    }
}
