using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Common;

/// <summary>
/// Shared transactional business rules and invariants for tenant memberships,
/// ownership protection, and MaxStaff capacity across Tenants and Users management.
/// </summary>
public static class TenantMembershipRules
{
    public static Task LockTenantAsync(
        IApplicationDbContext context,
        Guid tenantId,
        CancellationToken ct)
    {
        return context.Tenants
            .Where(t => t.Id == tenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);
    }

    /// <summary>
    /// Counts active members plus non-expired pending tenant invitations (distinct by UserId)
    /// so pending invitations reserve MaxStaff capacity.
    /// </summary>
    public static async Task<int> GetReservedStaffUsageAsync(
        IApplicationDbContext context,
        Guid tenantId,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        var activeUserIds = await context.TenantMembers
            .AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.IsActive)
            .Select(m => m.UserId)
            .ToListAsync(ct);

        var pendingInvitedUserIds = await context.UserInvitations
            .AsNoTracking()
            .Where(inv => inv.TenantId == tenantId
                && inv.Status == InvitationStatus.Pending
                && inv.ExpiresAt > now)
            .Select(inv => inv.UserId)
            .Distinct()
            .ToListAsync(ct);

        var activeSet = activeUserIds.ToHashSet(StringComparer.Ordinal);
        var pendingOnlyCount = pendingInvitedUserIds.Count(uid => !activeSet.Contains(uid));
        return activeUserIds.Count + pendingOnlyCount;
    }

    public static async Task EnsureStaffCapacityAsync(
        IApplicationDbContext context,
        Tenant tenant,
        bool isAlreadyReservedInvitation,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var activeSub = await context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => s.TenantId == tenant.Id
                && ((s.Status == SubscriptionStatus.Active && s.EndDate >= now)
                    || (s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now)))
            .OrderByDescending(s => s.StartDate)
            .ThenByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (activeSub?.MaxStaff is not int limit)
        {
            return;
        }

        var used = await GetReservedStaffUsageAsync(context, tenant.Id, ct);

        var exceeds = isAlreadyReservedInvitation ? used > limit : used >= limit;
        if (exceeds)
        {
            throw AppException.Conflict(
                limit <= 0
                    ? "The tenant's current subscription does not permit active staff members."
                    : $"The tenant's current subscription allows up to {limit} active staff members.");
        }
    }

    /// <summary>
    /// Ensures at least one effective active owner remains for an operational (non-deleted, non-pending) tenant.
    /// </summary>
    public static async Task EnsureNotLastEffectiveOwnerAsync(
        IApplicationDbContext context,
        Guid tenantId,
        string? excludingUserId,
        Guid? excludingMembershipId,
        CancellationToken ct)
    {
        var tenantInfo = await context.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new { t.IsDeleted, t.Status })
            .FirstOrDefaultAsync(ct);

        if (tenantInfo is null || tenantInfo.IsDeleted || tenantInfo.Status == TenantStatus.Pending)
        {
            return;
        }

        var now = DateTime.UtcNow;
        var hasOtherEffectiveOwner = await context.TenantMembers
            .AsNoTracking()
            .AnyAsync(tm =>
                tm.TenantId == tenantId
                && tm.IsActive
                && tm.Role == TenantRole.Owner
                && (!excludingMembershipId.HasValue || tm.Id != excludingMembershipId.Value)
                && (excludingUserId == null || tm.UserId != excludingUserId)
                && !tm.User.IsDeleted
                && (!tm.User.IsBlocked || (tm.User.BlockedUntil.HasValue && tm.User.BlockedUntil <= now)),
                ct);

        if (!hasOtherEffectiveOwner)
        {
            throw AppException.Conflict("Cannot leave an operational company without at least one active eligible owner.");
        }
    }

    /// <summary>
    /// Ensures blocking or deleting a user does not leave any operational company without an effective owner.
    /// </summary>
    public static async Task EnsureUserIsNotSoleEffectiveOwnerAsync(
        IApplicationDbContext context,
        string userId,
        CancellationToken ct)
    {
        var ownerTenantIds = await context.TenantMembers
            .AsNoTracking()
            .Where(tm => tm.UserId == userId
                && tm.IsActive
                && tm.Role == TenantRole.Owner
                && !tm.Tenant.IsDeleted
                && tm.Tenant.Status != TenantStatus.Pending)
            .Select(tm => tm.TenantId)
            .Distinct()
            .ToListAsync(ct);

        foreach (var tenantId in ownerTenantIds)
        {
            await EnsureNotLastEffectiveOwnerAsync(context, tenantId, excludingUserId: userId, excludingMembershipId: null, ct);
        }
    }

    /// <summary>
    /// Prevents Platform.Users.ManageMemberships callers without Platform.Tenants.ManageOwnership
    /// from adding, promoting, demoting, or removing company owners.
    /// </summary>
    public static async Task EnsureOwnershipPermissionIfNeededAsync(
        IPlatformPermissionService permissionService,
        string? actorUserId,
        TenantRole? existingRole,
        TenantRole? targetRole,
        CancellationToken ct)
    {
        if (existingRole != TenantRole.Owner && targetRole != TenantRole.Owner)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(actorUserId))
        {
            return;
        }

        var canManageOwnership = await permissionService.HasPermissionAsync(
            actorUserId,
            Permissions.Tenants.ManageOwnership,
            ct);

        if (!canManageOwnership)
        {
            throw AppException.Forbidden("Managing company ownership requires the Platform.Tenants.ManageOwnership permission.");
        }
    }
}
