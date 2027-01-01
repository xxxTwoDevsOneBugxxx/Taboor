using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Subscriptions.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Subscriptions.Queries.GetSubscriptions;

public record GetSubscriptionsQuery(
    string? Search = null,
    SubscriptionStatus? Status = null,
    int? PlanId = null,
    BillingCycle? BillingCycle = null,
    bool? AutoRenew = null,
    bool? CancelAtPeriodEnd = null,
    bool? ExpiringSoon = null,
    string? ExpirationPreset = null,
    DateTime? ExpirationFrom = null,
    DateTime? ExpirationTo = null,
    Guid? TenantId = null,
    string? SortBy = null,
    string? SortDirection = "desc",
    int PageNumber = 1,
    int PageSize = 20
) : IRequest<PagedResult<PlatformSubscriptionListItemDto>>;

public class GetSubscriptionsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetSubscriptionsQuery, PagedResult<PlatformSubscriptionListItemDto>>
{
    public async Task<PagedResult<PlatformSubscriptionListItemDto>> Handle(
        GetSubscriptionsQuery request,
        CancellationToken ct)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var now = DateTime.UtcNow;

        var query = context.TenantSubscriptions
            .AsNoTracking()
            .AsQueryable();

        if (request.TenantId.HasValue)
        {
            query = query.Where(s => s.TenantId == request.TenantId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            if (Guid.TryParse(term, out var parsedId))
            {
                query = query.Where(s => s.Id == parsedId || s.TenantId == parsedId);
            }
            else
            {
                var pattern = $"%{term}%";
                query = query.Where(s =>
                    EF.Functions.Like(s.Tenant.Name, pattern) ||
                    EF.Functions.Like(s.Tenant.Slug, pattern) ||
                    EF.Functions.Like(s.PlanNameSnapshot, pattern) ||
                    EF.Functions.Like(s.Plan.Name, pattern));
            }
        }

        if (request.Status.HasValue)
        {
            query = request.Status.Value switch
            {
                SubscriptionStatus.Active => query.Where(s =>
                    s.Status == SubscriptionStatus.Active && s.EndDate >= now),
                SubscriptionStatus.Trialing => query.Where(s =>
                    s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now),
                SubscriptionStatus.Expired => query.Where(s =>
                    s.Status == SubscriptionStatus.Expired ||
                    (s.Status == SubscriptionStatus.Active && s.EndDate < now) ||
                    (s.Status == SubscriptionStatus.Trialing && (!s.TrialEndsAt.HasValue || s.TrialEndsAt.Value < now))),
                _ => query.Where(s => s.Status == request.Status.Value)
            };
        }

        if (request.PlanId.HasValue)
        {
            query = query.Where(s => s.PlanId == request.PlanId.Value);
        }

        if (request.BillingCycle.HasValue)
        {
            query = query.Where(s => s.BillingCycle == request.BillingCycle.Value);
        }

        if (request.AutoRenew.HasValue)
        {
            query = query.Where(s => s.AutoRenew == request.AutoRenew.Value);
        }

        if (request.CancelAtPeriodEnd.HasValue)
        {
            query = query.Where(s => s.CancelAtPeriodEnd == request.CancelAtPeriodEnd.Value);
        }

        if (request.ExpiringSoon == true)
        {
            var sevenDays = now.AddDays(7);
            query = query.Where(s =>
                (s.Status == SubscriptionStatus.Active && s.EndDate >= now && s.EndDate <= sevenDays) ||
                (s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now && s.TrialEndsAt.Value <= sevenDays));
        }
        else if (!string.IsNullOrWhiteSpace(request.ExpirationPreset))
        {
            var days = request.ExpirationPreset.Trim().ToLowerInvariant() switch
            {
                "today" => 1,
                "within7days" => 7,
                "within14days" => 14,
                "within30days" => 30,
                _ => 0
            };

            if (days > 0)
            {
                var upperBound = request.ExpirationPreset.Trim().Equals("today", StringComparison.OrdinalIgnoreCase)
                    ? now.Date.AddDays(1)
                    : now.AddDays(days);

                query = query.Where(s =>
                    (s.Status == SubscriptionStatus.Active && s.EndDate >= now && s.EndDate <= upperBound) ||
                    (s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now && s.TrialEndsAt.Value <= upperBound));
            }
        }

        if (request.ExpirationFrom.HasValue)
        {
            var fromUtc = DateTime.SpecifyKind(request.ExpirationFrom.Value, DateTimeKind.Utc);
            query = query.Where(s =>
                (s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue ? s.TrialEndsAt.Value : s.EndDate) >= fromUtc);
        }

        if (request.ExpirationTo.HasValue)
        {
            var toUtc = DateTime.SpecifyKind(request.ExpirationTo.Value, DateTimeKind.Utc);
            query = query.Where(s =>
                (s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue ? s.TrialEndsAt.Value : s.EndDate) <= toUtc);
        }

        var totalCount = await query.CountAsync(ct);

        var isAsc = string.Equals(request.SortDirection, "asc", StringComparison.OrdinalIgnoreCase);
        var sortKey = request.SortBy?.Trim().ToLowerInvariant() ?? "createdat";

        query = (sortKey, isAsc) switch
        {
            ("companyname", true) => query.OrderBy(s => s.Tenant.Name).ThenBy(s => s.Id),
            ("companyname", false) => query.OrderByDescending(s => s.Tenant.Name).ThenByDescending(s => s.Id),
            ("agreedprice", true) => query.OrderBy(s => s.AgreedPrice).ThenBy(s => s.Id),
            ("agreedprice", false) => query.OrderByDescending(s => s.AgreedPrice).ThenByDescending(s => s.Id),
            ("startdate", true) => query.OrderBy(s => s.StartDate).ThenBy(s => s.Id),
            ("startdate", false) => query.OrderByDescending(s => s.StartDate).ThenByDescending(s => s.Id),
            ("enddate", true) => query.OrderBy(s => s.EndDate).ThenBy(s => s.Id),
            ("enddate", false) => query.OrderByDescending(s => s.EndDate).ThenByDescending(s => s.Id),
            (_, true) => query.OrderBy(s => s.CreatedAt).ThenBy(s => s.Id),
            _ => query.OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id)
        };

        var items = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(s => new PlatformSubscriptionListItemDto(
                s.Id,
                s.TenantId,
                s.Tenant.Name,
                s.Tenant.Slug,
                s.Tenant.LogoUrl,
                s.Tenant.Status,
                s.Tenant.IsDeleted,
                s.PlanId,
                !string.IsNullOrEmpty(s.PlanNameSnapshot) ? s.PlanNameSnapshot : s.Plan.Name,
                s.Plan.IsActive,
                s.PlanPriceId,
                s.AgreedPrice,
                s.Currency,
                s.BillingCycle,
                s.Status == SubscriptionStatus.Active && s.EndDate < now
                    ? SubscriptionStatus.Expired
                    : s.Status == SubscriptionStatus.Trialing && (!s.TrialEndsAt.HasValue || s.TrialEndsAt.Value < now)
                        ? SubscriptionStatus.Expired
                        : s.Status,
                s.StartDate,
                s.EndDate,
                s.TrialEndsAt,
                s.WasTrial,
                s.AutoRenew,
                s.CancelAtPeriodEnd,
                s.ScheduledCancellationEffectiveAt,
                s.CanceledAt,
                s.CancellationReason,
                !(s.Status == SubscriptionStatus.Active && s.EndDate >= now) &&
                !(s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now),
                (s.Tenant.IsDeleted || s.Tenant.Status != TenantStatus.Active)
                    ? SubscriptionAccessMode.Denied
                    : (s.Status == SubscriptionStatus.Active && s.EndDate >= now) ||
                      (s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now)
                        ? SubscriptionAccessMode.Normal
                        : SubscriptionAccessMode.Restricted,
                s.ConcurrencyStamp,
                s.CreatedAt,
                s.UpdatedAt))
            .ToListAsync(ct);

        return new PagedResult<PlatformSubscriptionListItemDto>(items, pageNumber, pageSize, totalCount);
    }
}
