using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Services;

/// <summary>
/// Resolves the current authenticated business user's active tenant workspace and enforces
/// membership, tenant status, active subscription, and optional role requirements.
/// </summary>
public class TenantContext(
    ICurrentUserService currentUser,
    IApplicationDbContext context) : ITenantContext
{
    public async Task<ReadOnlyTenantContext> GetRequiredTenantForReadAsync(CancellationToken ct = default)
    {
        var member = await ResolveActiveMembershipAsync(asNoTracking: true, ct);

        return new ReadOnlyTenantContext(
            member.TenantId,
            member.Role,
            member.JobTitle);
    }

    public Task<ResolvedTenantContext> GetRequiredActiveTenantAsync(
        TenantRole? requiredRole = null,
        CancellationToken ct = default)
    {
        IReadOnlyCollection<TenantRole> allowedRoles = requiredRole.HasValue
            ? [requiredRole.Value]
            : [];

        return GetRequiredActiveTenantAsync(allowedRoles, ct);
    }

    public async Task<ResolvedTenantContext> GetRequiredActiveTenantAsync(
        IReadOnlyCollection<TenantRole> allowedRoles,
        CancellationToken ct = default)
    {
        // Load tracked entities so command handlers can mutate Tenant and persist changes directly.
        var member = await ResolveActiveMembershipAsync(asNoTracking: false, ct);

        if (member.Tenant.IsDeleted)
        {
            throw AppException.Forbidden("This business account has been deleted.");
        }

        if (member.Tenant.Status == TenantStatus.Pending)
        {
            throw AppException.Forbidden("This business account is pending onboarding completion.");
        }

        if (member.Tenant.Status != TenantStatus.Active)
        {
            throw AppException.Forbidden("This business account is currently suspended.");
        }

        var subscription = await context.TenantSubscriptions
            .Include(s => s.Plan)
            .Where(s => s.TenantId == member.TenantId)
            .OrderByDescending(s => s.StartDate)
            .ThenByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (subscription is null || !subscription.IsActiveOrInTrial())
        {
            throw AppException.Forbidden("An active subscription is required to perform this action.");
        }

        if (allowedRoles.Count > 0 && !allowedRoles.Contains(member.Role))
        {
            throw AppException.Forbidden("You do not have sufficient permissions within this business.");
        }

        return new ResolvedTenantContext(
            member.TenantId,
            member.Role,
            member.JobTitle,
            member.Tenant,
            subscription);
    }

    private async Task<TenantMember> ResolveActiveMembershipAsync(bool asNoTracking, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(currentUser.UserId))
        {
            throw AppException.Unauthorized("User is not authenticated.");
        }

        Guid? requestedTenantId = null;
        if (!string.IsNullOrWhiteSpace(currentUser.RequestedTenantIdRaw))
        {
            if (!Guid.TryParse(currentUser.RequestedTenantIdRaw, out var parsedTenantId))
            {
                throw AppException.Validation("X-Tenant-Id", "Invalid X-Tenant-Id header format.");
            }

            requestedTenantId = parsedTenantId;
        }

        IQueryable<TenantMember> baseQuery = context.TenantMembers;
        baseQuery = asNoTracking
            ? baseQuery.AsNoTracking()
            : baseQuery.Include(m => m.Tenant);

        baseQuery = baseQuery.Where(m =>
            m.UserId == currentUser.UserId &&
            m.IsActive &&
            !m.Tenant.IsDeleted &&
            !m.User.IsDeleted &&
            (!m.User.IsBlocked || (m.User.BlockedUntil.HasValue && m.User.BlockedUntil <= DateTime.UtcNow)));

        var member = requestedTenantId.HasValue
            ? await baseQuery.FirstOrDefaultAsync(m => m.TenantId == requestedTenantId.Value, ct)
            : await baseQuery.OrderBy(m => m.JoinedAt).FirstOrDefaultAsync(ct);

        if (member is null)
        {
            throw AppException.Forbidden(requestedTenantId.HasValue
                ? "You do not have access to the requested tenant."
                : "No active tenant membership found for this account.");
        }

        return member;
    }
}
