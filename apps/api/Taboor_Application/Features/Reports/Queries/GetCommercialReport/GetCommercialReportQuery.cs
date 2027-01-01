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

namespace Taboor_Application.Features.Reports.Queries.GetCommercialReport;

public sealed record GetCommercialReportQuery(
    ReportPeriodPreset Preset = ReportPeriodPreset.Last30Days,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    bool Compare = true,
    int? PlanId = null,
    BillingCycle? BillingCycle = null
) : IRequest<CommercialReportDto>;

public sealed class GetCommercialReportQueryHandler(
    IApplicationDbContext context,
    IReportLocalizer localizer,
    IMemoryCache cache,
    IPlatformSettingsService? platformSettingsService = null) : IRequestHandler<GetCommercialReportQuery, CommercialReportDto>
{
    public static decimal ComputeMonthlyEquivalent(decimal agreedPrice, BillingCycle cycle, SubscriptionStatus status)
    {
        if (status == SubscriptionStatus.Trialing || agreedPrice <= 0m) return 0m;
        return cycle == BillingCycle.Yearly
            ? Math.Round(agreedPrice / 12m, 2, MidpointRounding.AwayFromZero)
            : Math.Round(agreedPrice, 2, MidpointRounding.AwayFromZero);
    }

    public async Task<CommercialReportDto> Handle(GetCommercialReportQuery request, CancellationToken ct)
    {
        var loc = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : LocalizationPlatformSettingsExtensions.CompatibilityFallback;
        var period = ReportDateRangeResolver.Resolve(request.Preset, request.StartDate, request.EndDate, timeZoneId: loc.DefaultTimeZone);
        var compareEnabled = request.Compare && period.CanCompare;
        var lang = localizer.IsRtl ? "ar" : "en";
        var cacheKey = $"rpt:commercial:{lang}:{period.TimeZoneId}:{loc.SectionVersion}:{period.Preset}:{period.StartDateCairo}:{period.EndDateCairo}:{compareEnabled}:{request.PlanId}:{request.BillingCycle}";

        if (cache.TryGetValue(cacheKey, out CommercialReportDto? cached) && cached is not null)
        {
            return cached;
        }

        var utcNow = DateTime.UtcNow;

        var subsQuery = context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => !s.Tenant.IsDeleted);
        if (request.PlanId.HasValue) subsQuery = subsQuery.Where(s => s.PlanId == request.PlanId.Value);
        if (request.BillingCycle.HasValue) subsQuery = subsQuery.Where(s => s.BillingCycle == request.BillingCycle.Value);

        var subs = await subsQuery
            .Select(s => new
            {
                s.Id,
                s.TenantId,
                s.PlanId,
                PlanName = s.PlanNameSnapshot ?? s.Plan.Name,
                s.BillingCycle,
                s.Status,
                s.AgreedPrice,
                s.StartDate,
                s.EndDate,
                s.CreatedAt
            })
            .ToListAsync(ct);

        // Only one latest active paid subscription per tenant contributes to current MRCV
        var activePaidByTenant = subs
            .Where(s => s.Status == SubscriptionStatus.Active && s.EndDate > utcNow)
            .GroupBy(s => s.TenantId)
            .Select(g => g.OrderByDescending(x => x.StartDate).ThenByDescending(x => x.CreatedAt).First())
            .ToList();

        var mrcv = Math.Round(activePaidByTenant.Sum(s => ComputeMonthlyEquivalent(s.AgreedPrice, s.BillingCycle, s.Status)), 2, MidpointRounding.AwayFromZero);
        var arcv = Math.Round(mrcv * 12m, 2, MidpointRounding.AwayFromZero);
        var paidTenantCount = activePaidByTenant.Count;
        var acvPerTenant = paidTenantCount > 0 ? Math.Round(mrcv / paidTenantCount, 2, MidpointRounding.AwayFromZero) : 0m;

        var newContracted = subs
            .Where(s => s.Status != SubscriptionStatus.Trialing && s.AgreedPrice > 0m &&
                s.CreatedAt < period.EndUtc && (!period.StartUtc.HasValue || s.CreatedAt >= period.StartUtc.Value))
            .Sum(s => ComputeMonthlyEquivalent(s.AgreedPrice, s.BillingCycle, s.Status));

        var termHistory = await context.TenantSubscriptionTermHistories
            .AsNoTracking()
            .Where(h => !h.TenantSubscription.Tenant.IsDeleted &&
                h.SupersededAt < period.EndUtc &&
                (!period.StartUtc.HasValue || h.SupersededAt >= period.StartUtc.Value))
            .Select(h => new { h.TenantSubscriptionId, h.ChangeType, h.AgreedPrice, h.BillingCycle, h.SupersededAt })
            .ToListAsync(ct);

        var currentBySub = subs.ToDictionary(s => s.Id);
        decimal expansion = 0m, contraction = 0m, lost = 0m;

        foreach (var h in termHistory)
        {
            var prevMonthly = ComputeMonthlyEquivalent(h.AgreedPrice, h.BillingCycle, SubscriptionStatus.Active);
            if (h.ChangeType is SubscriptionTermChangeTypes.Expired or SubscriptionTermChangeTypes.CancellationExecuted)
            {
                lost += prevMonthly;
            }
            else if (h.ChangeType is SubscriptionTermChangeTypes.PlanUpgraded or SubscriptionTermChangeTypes.PlanDowngraded or SubscriptionTermChangeTypes.PlanChanged)
            {
                if (currentBySub.TryGetValue(h.TenantSubscriptionId, out var curr))
                {
                    var currMonthly = ComputeMonthlyEquivalent(curr.AgreedPrice, curr.BillingCycle, curr.Status);
                    var delta = currMonthly - prevMonthly;
                    if (delta > 0m) expansion += delta;
                    else if (delta < 0m) contraction += Math.Abs(delta);
                }
            }
        }

        expansion = Math.Round(expansion, 2, MidpointRounding.AwayFromZero);
        contraction = Math.Round(contraction, 2, MidpointRounding.AwayFromZero);
        lost = Math.Round(lost, 2, MidpointRounding.AwayFromZero);

        var kpis = new List<ReportKpiCardDto>
        {
            new("mrcv", localizer.Get("Kpi.Mrcv"), mrcv, $"{mrcv:N2} EGP", "currency"),
            new("arcv", localizer.Get("Kpi.Arcv"), arcv, $"{arcv:N2} EGP", "currency"),
            new("acvPerTenant", localizer.Get("Kpi.AcvPerTenant"), acvPerTenant, $"{acvPerTenant:N2} EGP", "currency"),
            new("newContractedValue", localizer.Get("Kpi.NewContractedValue"), newContracted, $"{newContracted:N2} EGP", "currency", IsPeriodMetric: true),
            new("expansionValue", localizer.Get("Kpi.ExpansionValue"), expansion, $"{expansion:N2} EGP", "currency", IsPeriodMetric: true),
            new("lostContractedValue", localizer.Get("Kpi.LostContractedValue"), lost, $"{lost:N2} EGP", "currency", IsPeriodMetric: true)
        };

        var earliest = subs.Count > 0 ? ReportDateRangeResolver.ToCairoDate(subs.Min(s => s.StartDate)) : (DateOnly?)null;
        var buckets = ReportTimeSeriesHelper.BuildBuckets(period, earliest, localizer.IsRtl);

        var mrcvPoints = new List<ReportChartPointDto>(buckets.Count);
        var arcvPoints = new List<ReportChartPointDto>(buckets.Count);
        var tz = ReportDateRangeResolver.GetCairoTimeZone();

        foreach (var b in buckets)
        {
            var asOfUtc = ReportDateRangeResolver.CairoStartOfDayToUtc(b.EndCairo.AddDays(1), tz);
            var activeAsOf = subs
                .Where(s => s.Status != SubscriptionStatus.Trialing && s.StartDate < asOfUtc && s.EndDate >= asOfUtc)
                .GroupBy(s => s.TenantId)
                .Select(g => g.OrderByDescending(x => x.StartDate).ThenByDescending(x => x.CreatedAt).First())
                .Sum(s => ComputeMonthlyEquivalent(s.AgreedPrice, s.BillingCycle, SubscriptionStatus.Active));

            var m = Math.Round(activeAsOf, 2, MidpointRounding.AwayFromZero);
            mrcvPoints.Add(new ReportChartPointDto(b.Key, b.Label, m));
            arcvPoints.Add(new ReportChartPointDto(b.Key, b.Label, Math.Round(m * 12m, 2, MidpointRounding.AwayFromZero)));
        }

        var byPlanPoints = activePaidByTenant
            .GroupBy(s => new { s.PlanId, s.PlanName })
            .OrderByDescending(g => g.Sum(x => ComputeMonthlyEquivalent(x.AgreedPrice, x.BillingCycle, x.Status)))
            .Select(g => new ReportChartPointDto(
                g.Key.PlanId.ToString(),
                g.Key.PlanName,
                Math.Round(g.Sum(x => ComputeMonthlyEquivalent(x.AgreedPrice, x.BillingCycle, x.Status)), 2, MidpointRounding.AwayFromZero),
                FilterKey: "planId",
                FilterValue: g.Key.PlanId.ToString()))
            .ToList();

        var cycleSplitPoints = new List<ReportChartPointDto>
        {
            new("Monthly", localizer.Get("Cycle.Monthly"),
                Math.Round(activePaidByTenant.Where(s => s.BillingCycle == BillingCycle.Monthly).Sum(s => ComputeMonthlyEquivalent(s.AgreedPrice, s.BillingCycle, s.Status)), 2),
                FilterKey: "billingCycle", FilterValue: "Monthly"),
            new("Yearly", localizer.Get("Cycle.Yearly"),
                Math.Round(activePaidByTenant.Where(s => s.BillingCycle == BillingCycle.Yearly).Sum(s => ComputeMonthlyEquivalent(s.AgreedPrice, s.BillingCycle, s.Status)), 2),
                FilterKey: "billingCycle", FilterValue: "Yearly")
        };

        var movementsPoints = new List<ReportChartPointDto>
        {
            new("new", localizer.Get("Kpi.NewContractedValue"), newContracted),
            new("expansion", localizer.Get("Kpi.ExpansionValue"), expansion),
            new("contraction", localizer.Get("Chart.CommercialMovements"), contraction),
            new("lost", localizer.Get("Kpi.LostContractedValue"), lost)
        };

        var charts = new List<ReportChartSeriesDto>
        {
            new("mrcvOverTime", localizer.Get("Chart.MrcvOverTime"), "line", mrcvPoints, localizer.Get("Kpi.Mrcv")),
            new("arcvOverTime", localizer.Get("Chart.ArcvOverTime"), "line", arcvPoints, localizer.Get("Kpi.Arcv")),
            new("contractedValueByPlan", localizer.Get("Chart.ContractedValueByPlan"), "bar", byPlanPoints, localizer.Get("Kpi.Mrcv")),
            new("commercialMovements", localizer.Get("Chart.CommercialMovements"), "bar", movementsPoints, localizer.Get("Kpi.Mrcv")),
            new("billingCycleValueSplit", localizer.Get("Chart.BillingCycleValueSplit"), "donut", cycleSplitPoints)
        };

        var result = new CommercialReportDto(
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

public sealed record GetCommercialReportTableQuery(
    ReportPeriodPreset Preset = ReportPeriodPreset.Last30Days,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    int? PlanId = null,
    BillingCycle? BillingCycle = null,
    string? Search = null,
    int PageNumber = 1,
    int PageSize = 10
) : IRequest<PagedResult<CommercialReportRowDto>>;

public sealed class GetCommercialReportTableQueryHandler(
    IApplicationDbContext context,
    IReportLocalizer localizer) : IRequestHandler<GetCommercialReportTableQuery, PagedResult<CommercialReportRowDto>>
{
    public async Task<PagedResult<CommercialReportRowDto>> Handle(GetCommercialReportTableQuery request, CancellationToken ct)
    {
        var page = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var period = ReportDateRangeResolver.Resolve(request.Preset, request.StartDate, request.EndDate);

        var query = context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => !s.Tenant.IsDeleted && s.Status != SubscriptionStatus.Trialing);

        if (period.StartUtc.HasValue && request.Preset != ReportPeriodPreset.AllTime)
        {
            query = query.Where(s => s.StartDate < period.EndUtc && s.EndDate >= period.StartUtc.Value);
        }

        if (request.PlanId.HasValue) query = query.Where(s => s.PlanId == request.PlanId.Value);
        if (request.BillingCycle.HasValue) query = query.Where(s => s.BillingCycle == request.BillingCycle.Value);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(s =>
                s.Tenant.Name.ToLower().Contains(term) ||
                (s.PlanNameSnapshot ?? s.Plan.Name).ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(s => s.AgreedPrice)
            .ThenByDescending(s => s.StartDate)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(s => new
            {
                s.Id,
                s.TenantId,
                TenantName = s.Tenant.Name,
                PlanName = s.PlanNameSnapshot ?? s.Plan.Name,
                s.BillingCycle,
                s.Status,
                s.CancelAtPeriodEnd,
                s.AgreedPrice,
                s.Currency,
                s.StartDate,
                s.EndDate
            })
            .ToListAsync(ct);

        var items = rows.Select(r =>
        {
            var monthly = GetCommercialReportQueryHandler.ComputeMonthlyEquivalent(r.AgreedPrice, r.BillingCycle, r.Status);
            return new CommercialReportRowDto(
                r.Id,
                r.TenantId,
                r.TenantName,
                r.PlanName,
                r.BillingCycle.ToString(),
                localizer.Get($"Cycle.{r.BillingCycle}"),
                r.Status.ToString(),
                localizer.Get($"Status.{r.Status}"),
                r.CancelAtPeriodEnd,
                r.AgreedPrice,
                monthly,
                Math.Round(monthly * 12m, 2, MidpointRounding.AwayFromZero),
                r.Currency,
                r.StartDate,
                r.EndDate);
        }).ToList();

        return new PagedResult<CommercialReportRowDto>(items, page, pageSize, totalCount);
    }
}
