using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Plans.Common;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Plans.Queries.GetAllPlans;

public class GetAllPlansQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
    : IRequestHandler<GetAllPlansQuery, PagedResult<PlanDto>>
{
    public async Task<PagedResult<PlanDto>> Handle(GetAllPlansQuery request, CancellationToken ct)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var canViewSubscribers = !string.IsNullOrWhiteSpace(currentUserService.UserId)
            && await permissionService.HasPermissionAsync(currentUserService.UserId, Permissions.Plans.ViewSubscribers, ct);

        var query = context.Plans
            .AsNoTracking()
            .Include(p => p.Prices)
            .AsQueryable();

        // Status filter (supports both legacy OnlyActive and new Status param)
        var statusNormalized = request.Status?.Trim().ToLowerInvariant();
        if (request.OnlyActive || statusNormalized == "active")
        {
            query = query.Where(p => p.IsActive);
        }
        else if (statusNormalized == "inactive")
        {
            query = query.Where(p => !p.IsActive);
        }

        // Search filter (name + description)
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(p =>
                p.Name.ToLower().Contains(term) ||
                (p.Description != null && p.Description.ToLower().Contains(term)));
        }

        // Billing availability filter
        var billingNormalized = request.Billing?.Trim().ToLowerInvariant();
        if (billingNormalized == "monthly")
        {
            query = query.Where(p => p.Prices.Any(pp => pp.IsActive && pp.BillingCycle == BillingCycle.Monthly));
        }
        else if (billingNormalized == "yearly")
        {
            query = query.Where(p => p.Prices.Any(pp => pp.IsActive && pp.BillingCycle == BillingCycle.Yearly));
        }
        else if (billingNormalized == "both")
        {
            query = query.Where(p =>
                p.Prices.Any(pp => pp.IsActive && pp.BillingCycle == BillingCycle.Monthly) &&
                p.Prices.Any(pp => pp.IsActive && pp.BillingCycle == BillingCycle.Yearly));
        }

        var totalCount = await query.CountAsync(ct);

        var now = DateTime.UtcNow;
        var sortBy = request.SortBy?.Trim().ToLowerInvariant() ?? "createdat";
        if (sortBy == "subscribers" && !canViewSubscribers)
        {
            sortBy = "createdat";
        }

        IOrderedQueryable<Plan> ordered = sortBy switch
        {
            "name" => request.SortDescending
                ? query.OrderByDescending(p => p.Name).ThenBy(p => p.Id)
                : query.OrderBy(p => p.Name).ThenBy(p => p.Id),

            "monthlyprice" => request.SortDescending
                ? query
                    .OrderBy(p => !p.Prices.Any(pp => pp.IsActive && pp.BillingCycle == BillingCycle.Monthly))
                    .ThenByDescending(p => p.Prices.Where(pp => pp.IsActive && pp.BillingCycle == BillingCycle.Monthly).Select(pp => (decimal?)pp.Amount).Min())
                    .ThenBy(p => p.Id)
                : query
                    .OrderBy(p => !p.Prices.Any(pp => pp.IsActive && pp.BillingCycle == BillingCycle.Monthly))
                    .ThenBy(p => p.Prices.Where(pp => pp.IsActive && pp.BillingCycle == BillingCycle.Monthly).Select(pp => (decimal?)pp.Amount).Min())
                    .ThenBy(p => p.Id),

            "yearlyprice" => request.SortDescending
                ? query
                    .OrderBy(p => !p.Prices.Any(pp => pp.IsActive && pp.BillingCycle == BillingCycle.Yearly))
                    .ThenByDescending(p => p.Prices.Where(pp => pp.IsActive && pp.BillingCycle == BillingCycle.Yearly).Select(pp => (decimal?)pp.Amount).Min())
                    .ThenBy(p => p.Id)
                : query
                    .OrderBy(p => !p.Prices.Any(pp => pp.IsActive && pp.BillingCycle == BillingCycle.Yearly))
                    .ThenBy(p => p.Prices.Where(pp => pp.IsActive && pp.BillingCycle == BillingCycle.Yearly).Select(pp => (decimal?)pp.Amount).Min())
                    .ThenBy(p => p.Id),

            "subscribers" => request.SortDescending
                ? query
                    .OrderByDescending(p => context.TenantSubscriptions
                        .Where(s => s.PlanId == p.Id && s.Status == SubscriptionStatus.Active && s.EndDate >= now)
                        .Select(s => s.TenantId)
                        .Distinct()
                        .Count())
                    .ThenBy(p => p.Id)
                : query
                    .OrderBy(p => context.TenantSubscriptions
                        .Where(s => s.PlanId == p.Id && s.Status == SubscriptionStatus.Active && s.EndDate >= now)
                        .Select(s => s.TenantId)
                        .Distinct()
                        .Count())
                    .ThenBy(p => p.Id),

            _ => request.SortDescending
                ? query.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id)
                : query.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id)
        };

        var plans = await ordered
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        Dictionary<int, (int Active, int Trialing, int Total)> statsByPlan = [];
        if (canViewSubscribers && plans.Count > 0)
        {
            var planIds = plans.Select(p => p.Id).ToList();
            var grouped = await context.TenantSubscriptions
                .AsNoTracking()
                .Where(s => planIds.Contains(s.PlanId))
                .GroupBy(s => s.PlanId)
                .Select(g => new
                {
                    PlanId = g.Key,
                    Total = g.Count(),
                    Active = g.Where(s => s.Status == SubscriptionStatus.Active && s.EndDate >= now).Select(s => s.TenantId).Distinct().Count(),
                    Trialing = g.Where(s => s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now).Select(s => s.TenantId).Distinct().Count()
                })
                .ToListAsync(ct);

            statsByPlan = grouped.ToDictionary(x => x.PlanId, x => (x.Active, x.Trialing, x.Total));
        }

        var items = plans.Select(p =>
        {
            if (canViewSubscribers)
            {
                var st = statsByPlan.GetValueOrDefault(p.Id);
                return PlanMappingAndValidationHelper.ToDto(p, st.Active, st.Trialing, st.Total);
            }
            return PlanMappingAndValidationHelper.ToDto(p);
        }).ToList();

        return new PagedResult<PlanDto>(items, pageNumber, pageSize, totalCount);
    }
}
