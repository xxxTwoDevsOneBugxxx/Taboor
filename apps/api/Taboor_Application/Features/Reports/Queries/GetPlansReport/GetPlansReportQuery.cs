using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Reports.DTOs;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Reports.Queries.GetPlansReport;

public sealed record GetPlansReportQuery(
    ReportPeriodPreset Preset = ReportPeriodPreset.Last30Days,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    bool Compare = true,
    int? PlanId = null,
    decimal ApproachingThresholdPercent = 80m
) : IRequest<PlansReportDto>;

public sealed class GetPlansReportQueryHandler(
    IApplicationDbContext context,
    IReportLocalizer localizer,
    IMemoryCache cache,
    IPlatformSettingsService? platformSettingsService = null) : IRequestHandler<GetPlansReportQuery, PlansReportDto>
{
    public async Task<PlansReportDto> Handle(GetPlansReportQuery request, CancellationToken ct)
    {
        var loc = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : LocalizationPlatformSettingsExtensions.CompatibilityFallback;
        var period = ReportDateRangeResolver.Resolve(request.Preset, request.StartDate, request.EndDate, timeZoneId: loc.DefaultTimeZone);
        var compareEnabled = request.Compare && period.CanCompare;
        var threshold = Math.Clamp(request.ApproachingThresholdPercent, 50m, 99m);
        var lang = localizer.IsRtl ? "ar" : "en";
        var cacheKey = $"rpt:plans:{lang}:{period.TimeZoneId}:{loc.SectionVersion}:{period.Preset}:{period.StartDateCairo}:{period.EndDateCairo}:{compareEnabled}:{request.PlanId}:{threshold}";

        if (cache.TryGetValue(cacheKey, out PlansReportDto? cached) && cached is not null)
        {
            return cached;
        }

        var utcNow = DateTime.UtcNow;
        var plans = await context.Plans
            .AsNoTracking()
            .Select(p => new { p.Id, p.Name, p.IsActive })
            .ToListAsync(ct);

        var activeSubs = await context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => !s.Tenant.IsDeleted &&
                (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trialing) &&
                s.EndDate > utcNow)
            .Select(s => new
            {
                s.TenantId,
                s.PlanId,
                PlanName = s.PlanNameSnapshot ?? s.Plan.Name,
                s.MaxBranches,
                s.MaxStaff,
                s.MaxServices,
                s.MaxServicesPerBranch,
                BranchCount = context.Branches.Count(b => b.TenantId == s.TenantId && b.IsActive),
                StaffCount = context.TenantMembers.Count(m => m.TenantId == s.TenantId && m.IsActive),
                ServiceCount = context.Services.Count(sv => sv.TenantId == s.TenantId && sv.IsActive)
            })
            .ToListAsync(ct);

        var subCountsByPlan = plans.Select(p => new
        {
            p.Id,
            p.Name,
            Count = activeSubs.Count(s => s.PlanId == p.Id)
        }).ToList();

        var orderedPlans = subCountsByPlan.OrderByDescending(x => x.Count).ThenBy(x => x.Name).ToList();
        var mostPopular = orderedPlans.FirstOrDefault();
        var leastPopular = orderedPlans.LastOrDefault();

        var planChangeEvents = await context.TenantSubscriptionTermHistories
            .AsNoTracking()
            .Where(h => !h.TenantSubscription.Tenant.IsDeleted &&
                h.SupersededAt < period.EndUtc &&
                (!period.StartUtc.HasValue || h.SupersededAt >= period.StartUtc.Value) &&
                (h.ChangeType == SubscriptionTermChangeTypes.PlanUpgraded ||
                 h.ChangeType == SubscriptionTermChangeTypes.PlanDowngraded ||
                 h.ChangeType == SubscriptionTermChangeTypes.PlanChanged))
            .Select(h => new { h.ChangeType, h.SupersededAt, h.PlanId, PlanName = h.PlanNameSnapshot ?? "" })
            .ToListAsync(ct);

        var upgrades = planChangeEvents.Count(e => e.ChangeType == SubscriptionTermChangeTypes.PlanUpgraded);
        var downgrades = planChangeEvents.Count(e => e.ChangeType == SubscriptionTermChangeTypes.PlanDowngraded);

        var kpis = new List<ReportKpiCardDto>
        {
            new("totalPlans", localizer.Get("Kpi.TotalPlans"), plans.Count, plans.Count.ToString("N0"), "number"),
            new("activePlans", localizer.Get("Kpi.ActivePlans"), plans.Count(p => p.IsActive), plans.Count(p => p.IsActive).ToString("N0"), "number"),
            new("mostPopularPlan", localizer.Get("Kpi.MostPopularPlan"), mostPopular?.Count,
                mostPopular is not null ? $"{mostPopular.Name} ({mostPopular.Count})" : localizer.Get("None"), "text"),
            new("leastPopularPlan", localizer.Get("Kpi.LeastPopularPlan"), leastPopular?.Count,
                leastPopular is not null ? $"{leastPopular.Name} ({leastPopular.Count})" : localizer.Get("None"), "text"),
            new("upgrades", localizer.Get("Kpi.Upgrades"), upgrades, upgrades.ToString("N0"), "number", IsPeriodMetric: true),
            new("downgrades", localizer.Get("Kpi.Downgrades"), downgrades, downgrades.ToString("N0"), "number", IsPeriodMetric: true)
        };

        var earliest = planChangeEvents.Count > 0 ? ReportDateRangeResolver.ToCairoDate(planChangeEvents.Min(e => e.SupersededAt)) : (DateOnly?)null;
        var buckets = ReportTimeSeriesHelper.BuildBuckets(period, earliest, localizer.IsRtl);
        var upCounts = new int[buckets.Count];
        var downCounts = new int[buckets.Count];
        foreach (var e in planChangeEvents)
        {
            var idx = ReportTimeSeriesHelper.FindBucketIndex(buckets, ReportDateRangeResolver.ToCairoDate(e.SupersededAt));
            if (idx < 0) continue;
            if (e.ChangeType == SubscriptionTermChangeTypes.PlanUpgraded) upCounts[idx]++;
            else if (e.ChangeType == SubscriptionTermChangeTypes.PlanDowngraded) downCounts[idx]++;
        }

        int branchesApproaching = 0, staffApproaching = 0, servicesApproaching = 0;
        foreach (var s in activeSubs.Where(s => !request.PlanId.HasValue || s.PlanId == request.PlanId.Value))
        {
            if (s.MaxBranches.HasValue && s.MaxBranches.Value > 0 && s.BranchCount * 100m / s.MaxBranches.Value >= threshold) branchesApproaching++;
            if (s.MaxStaff.HasValue && s.MaxStaff.Value > 0 && s.StaffCount * 100m / s.MaxStaff.Value >= threshold) staffApproaching++;
            if (s.MaxServices.HasValue && s.MaxServices.Value > 0 && s.ServiceCount * 100m / s.MaxServices.Value >= threshold) servicesApproaching++;
        }

        var charts = new List<ReportChartSeriesDto>
        {
            new("activeSubscribersPerPlan", localizer.Get("Chart.ActiveSubscribersPerPlan"), "bar",
                orderedPlans.Select(p => new ReportChartPointDto(p.Id.ToString(), p.Name, p.Count, FilterKey: "planId", FilterValue: p.Id.ToString())).ToList(),
                localizer.Get("Kpi.ActiveSubscriptions")),
            new("upgradesDowngradesOverTime", localizer.Get("Chart.UpgradesDowngradesOverTime"), "line",
                buckets.Select((b, i) => new ReportChartPointDto(b.Key, b.Label, upCounts[i], downCounts[i])).ToList(),
                localizer.Get("Kpi.Upgrades"),
                localizer.Get("Kpi.Downgrades")),
            new("quotaUtilizationSummary", localizer.Get("Chart.QuotaUtilizationSummary"), "bar",
                [
                    new ReportChartPointDto("MaxBranches", localizer.Get("Limit.MaxBranches"), branchesApproaching),
                    new ReportChartPointDto("MaxStaff", localizer.Get("Limit.MaxStaff"), staffApproaching),
                    new ReportChartPointDto("MaxServices", localizer.Get("Limit.MaxServices"), servicesApproaching)
                ],
                localizer.Get("Col.ApproachingCount"))
        };

        var result = new PlansReportDto(
            new ReportPeriodMetadataDto(
                period.Preset.ToString(),
                period.StartDateCairo,
                period.EndDateCairo,
                period.CanCompare,
                compareEnabled,
                period.Granularity.ToString(),
                period.TimeZoneId),
            kpis,
            charts);

        cache.Set(cacheKey, result, TimeSpan.FromSeconds(60));
        return result;
    }
}

public sealed record GetPlansReportUtilizationQuery(
    int? PlanId = null,
    string? Search = null,
    decimal ApproachingThresholdPercent = 80m,
    int PageNumber = 1,
    int PageSize = 10
) : IRequest<PagedResult<TenantQuotaUtilizationRowDto>>;

public sealed class GetPlansReportUtilizationQueryHandler(
    IApplicationDbContext context,
    IReportLocalizer localizer) : IRequestHandler<GetPlansReportUtilizationQuery, PagedResult<TenantQuotaUtilizationRowDto>>
{
    public async Task<PagedResult<TenantQuotaUtilizationRowDto>> Handle(GetPlansReportUtilizationQuery request, CancellationToken ct)
    {
        var page = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var threshold = Math.Clamp(request.ApproachingThresholdPercent, 50m, 99m);
        var utcNow = DateTime.UtcNow;

        var query = context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => !s.Tenant.IsDeleted &&
                (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trialing) &&
                s.EndDate > utcNow);

        if (request.PlanId.HasValue) query = query.Where(s => s.PlanId == request.PlanId.Value);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(s => s.Tenant.Name.ToLower().Contains(term) || (s.PlanNameSnapshot ?? s.Plan.Name).ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(s => s.StartDate)
            .ThenBy(s => s.Tenant.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(s => new
            {
                s.TenantId,
                TenantName = s.Tenant.Name,
                PlanName = s.PlanNameSnapshot ?? s.Plan.Name,
                s.Status,
                s.MaxBranches,
                s.MaxStaff,
                s.MaxStaffPerBranch,
                s.MaxServices,
                s.MaxServicesPerBranch,
                s.MaxCounters,
                s.MaxCountersPerBranch,
                s.MaxMonthlyTickets,
                s.MaxMonthlyAppointments,
                BranchesUsed = context.Branches.Count(b => b.TenantId == s.TenantId && b.IsActive),
                StaffUsed = context.TenantMembers.Count(m => m.TenantId == s.TenantId && m.IsActive),
                ServicesUsed = context.Services.Count(sv => sv.TenantId == s.TenantId && sv.IsActive),
                MaxServicesInBranch = context.BranchServices
                    .Where(bs => bs.Service.TenantId == s.TenantId && bs.Service.IsActive && bs.Branch.IsActive)
                    .GroupBy(bs => bs.BranchId)
                    .Select(g => (int?)g.Count())
                    .Max() ?? 0
            })
            .ToListAsync(ct);

        var items = rows.Select(r =>
        {
            var limits = new List<PlanQuotaUtilizationItemDto>
            {
                BuildLimit("MaxBranches", r.BranchesUsed, r.MaxBranches, threshold),
                BuildLimit("MaxStaff", r.StaffUsed, r.MaxStaff, threshold),
                BuildUnavailableLimit("MaxStaffPerBranch", r.MaxStaffPerBranch),
                BuildLimit("MaxServices", r.ServicesUsed, r.MaxServices, threshold),
                BuildLimit("MaxServicesPerBranch", r.MaxServicesInBranch, r.MaxServicesPerBranch, threshold),
                BuildUnavailableLimit("MaxCounters", r.MaxCounters),
                BuildUnavailableLimit("MaxCountersPerBranch", r.MaxCountersPerBranch),
                BuildUnavailableLimit("MaxMonthlyTickets", r.MaxMonthlyTickets),
                BuildUnavailableLimit("MaxMonthlyAppointments", r.MaxMonthlyAppointments)
            };

            return new TenantQuotaUtilizationRowDto(
                r.TenantId,
                r.TenantName,
                r.PlanName,
                localizer.Get($"Status.{r.Status}"),
                limits,
                limits.Count(l => l.State == "Approaching"),
                limits.Count(l => l.State == "Exceeded"));
        }).ToList();

        return new PagedResult<TenantQuotaUtilizationRowDto>(items, page, pageSize, totalCount);
    }

    private PlanQuotaUtilizationItemDto BuildLimit(string key, int used, int? limit, decimal threshold)
    {
        var label = localizer.Get($"Limit.{key}");
        if (!limit.HasValue)
        {
            return new PlanQuotaUtilizationItemDto(key, label, used, null, null, "Unlimited");
        }
        if (limit.Value == 0)
        {
            return new PlanQuotaUtilizationItemDto(key, label, used, 0, used > 0 ? 100m : 0m, used > 0 ? "Exceeded" : "Normal");
        }
        var pct = Math.Round(used * 100m / limit.Value, 1, MidpointRounding.AwayFromZero);
        var state = used > limit.Value ? "Exceeded" : pct >= threshold ? "Approaching" : "Normal";
        return new PlanQuotaUtilizationItemDto(key, label, used, limit.Value, pct, state);
    }

    private PlanQuotaUtilizationItemDto BuildUnavailableLimit(string key, int? limit)
    {
        return new PlanQuotaUtilizationItemDto(key, localizer.Get($"Limit.{key}"), null, limit, null, "Unavailable");
    }
}
