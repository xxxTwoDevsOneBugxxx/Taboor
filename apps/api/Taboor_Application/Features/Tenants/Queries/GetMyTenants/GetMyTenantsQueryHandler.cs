using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Queries.GetMyTenants;

/// <summary>
/// Query handler returning all active tenant memberships for the current user,
/// including plan limits and usage counts so the dashboard can render workspace context
/// and read-only status banners when suspended or expired.
/// </summary>
public class GetMyTenantsQueryHandler(
    ICurrentUserService currentUser,
    IApplicationDbContext context) : IRequestHandler<GetMyTenantsQuery, IReadOnlyList<MyTenantDto>>
{
    public async Task<IReadOnlyList<MyTenantDto>> Handle(GetMyTenantsQuery request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(currentUser.UserId))
        {
            throw AppException.Unauthorized("User is not authenticated.");
        }

        var memberships = await context.TenantMembers
            .AsNoTracking()
            .Where(m => m.UserId == currentUser.UserId && m.IsActive && !m.Tenant.IsDeleted)
            .OrderBy(m => m.JoinedAt)
            .Select(m => new
            {
                m.Tenant.Id,
                m.Tenant.Name,
                m.Tenant.Slug,
                m.Tenant.LogoUrl,
                m.Tenant.ContactEmail,
                m.Tenant.ContactPhone,
                m.Tenant.Status,
                m.Role,
                m.JobTitle,
                m.Tenant.CreatedAt,
                m.Tenant.UpdatedAt
            })
            .ToListAsync(ct);

        if (memberships.Count == 0)
        {
            return [];
        }

        var tenantIds = memberships.Select(m => m.Id).Distinct().ToList();

        var latestSubscriptions = await context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => tenantIds.Contains(s.TenantId))
            .OrderByDescending(s => s.StartDate)
            .ThenByDescending(s => s.CreatedAt)
            .Select(s => new
            {
                s.TenantId,
                s.Id,
                s.PlanId,
                PlanName = s.Plan.Name,
                Price = s.AgreedPrice,
                s.Currency,
                s.BillingCycle,
                s.Status,
                s.StartDate,
                s.EndDate,
                s.TrialEndsAt,
                s.AutoRenew,
                s.MaxBranches,
                s.MaxServices,
                s.MaxServicesPerBranch,
                s.MaxStaff
            })
            .ToListAsync(ct);

        var now = DateTime.UtcNow;
        var subscriptionByTenant = latestSubscriptions
            .GroupBy(s => s.TenantId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var s = g.First();
                    var isOperational = (s.Status == SubscriptionStatus.Active && s.EndDate >= now)
                        || (s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now);

                    return new MyTenantSubscriptionDto(
                        s.Id,
                        s.PlanId,
                        s.PlanName,
                        s.Price,
                        s.BillingCycle,
                        s.Status,
                        s.StartDate,
                        s.EndDate,
                        s.TrialEndsAt,
                        s.AutoRenew,
                        isOperational,
                        s.MaxBranches,
                        s.MaxServices,
                        s.MaxServicesPerBranch,
                        s.Currency,
                        s.MaxStaff);
                });

        var memberCounts = await context.TenantMembers
            .AsNoTracking()
            .Where(m => tenantIds.Contains(m.TenantId) && m.IsActive)
            .GroupBy(m => m.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        var activeBranchCounts = await context.Branches
            .AsNoTracking()
            .Where(b => tenantIds.Contains(b.TenantId) && b.IsActive)
            .GroupBy(b => b.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        var activeServiceCounts = await context.Services
            .AsNoTracking()
            .Where(s => tenantIds.Contains(s.TenantId) && s.IsActive)
            .GroupBy(s => s.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        return memberships
            .Select(m => new MyTenantDto(
                m.Id,
                m.Name,
                m.Slug,
                m.LogoUrl,
                m.ContactEmail,
                m.ContactPhone,
                m.Status,
                m.Role,
                m.JobTitle,
                m.CreatedAt,
                m.UpdatedAt,
                subscriptionByTenant.GetValueOrDefault(m.Id),
                new MyTenantUsageDto(
                    BranchesCount: activeBranchCounts.GetValueOrDefault(m.Id),
                    ServicesCount: activeServiceCounts.GetValueOrDefault(m.Id),
                    MembersCount: memberCounts.GetValueOrDefault(m.Id))))
            .ToList();
    }
}
