using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Reports.DTOs;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Reports.Queries.GetSubscriptionsReport;

public sealed record GetSubscriptionsReportQuery(
    ReportPeriodPreset Preset = ReportPeriodPreset.Last30Days,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    bool Compare = true,
    SubscriptionStatus? Status = null,
    BillingCycle? BillingCycle = null,
    int? PlanId = null,
    bool? CancelAtPeriodEnd = null,
    int ExpiringSoonDays = 7
) : IRequest<SubscriptionsReportDto>;

public sealed class GetSubscriptionsReportQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IReportLocalizer localizer,
    IMemoryCache cache,
    IPlatformSettingsService? platformSettingsService = null) : IRequestHandler<GetSubscriptionsReportQuery, SubscriptionsReportDto>
{
    public async Task<SubscriptionsReportDto> Handle(GetSubscriptionsReportQuery request, CancellationToken ct)
    {
        var loc = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : LocalizationPlatformSettingsExtensions.CompatibilityFallback;
        var period = ReportDateRangeResolver.Resolve(request.Preset, request.StartDate, request.EndDate, timeZoneId: loc.DefaultTimeZone);
        var compareEnabled = request.Compare && period.CanCompare;
        var expiringDays = Math.Clamp(request.ExpiringSoonDays, 1, 90);
        var userId = currentUserService.UserId ?? string.Empty;
        var canViewSensitive = await permissionService.IsPlatformAdminAsync(userId, ct)
            || await permissionService.HasPermissionAsync(userId, Permissions.Tenants.ViewSensitiveData, ct);

        var lang = localizer.IsRtl ? "ar" : "en";
        var cacheKey = $"rpt:subs:{lang}:{period.TimeZoneId}:{loc.SectionVersion}:{canViewSensitive}:{period.Preset}:{period.StartDateCairo}:{period.EndDateCairo}:{compareEnabled}:{request.Status}:{request.BillingCycle}:{request.PlanId}:{request.CancelAtPeriodEnd}:{expiringDays}";

        if (cache.TryGetValue(cacheKey, out SubscriptionsReportDto? cached) && cached is not null)
        {
            return cached;
        }

        var utcNow = DateTime.UtcNow;
        var subsQuery = context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => !s.Tenant.IsDeleted);

        if (request.Status.HasValue) subsQuery = subsQuery.Where(s => s.Status == request.Status.Value);
        if (request.BillingCycle.HasValue) subsQuery = subsQuery.Where(s => s.BillingCycle == request.BillingCycle.Value);
        if (request.PlanId.HasValue) subsQuery = subsQuery.Where(s => s.PlanId == request.PlanId.Value);
        if (request.CancelAtPeriodEnd.HasValue) subsQuery = subsQuery.Where(s => s.CancelAtPeriodEnd == request.CancelAtPeriodEnd.Value);

        var subs = await subsQuery
            .Select(s => new
            {
                s.Id,
                s.TenantId,
                s.PlanId,
                PlanName = s.PlanNameSnapshot ?? s.Plan.Name,
                s.Status,
                s.BillingCycle,
                s.CancelAtPeriodEnd,
                s.StartDate,
                s.EndDate,
                s.TrialEndsAt,
                s.CreatedAt,
                s.CancellationReason
            })
            .ToListAsync(ct);

        // Evaluate effective status at utcNow without mutating DB
        static SubscriptionStatus EffectiveStatusOf(SubscriptionStatus status, DateTime endDate, DateTime? trialEndsAt, DateTime now)
        {
            if (status == SubscriptionStatus.Active && endDate <= now) return SubscriptionStatus.Expired;
            if (status == SubscriptionStatus.Trialing && (trialEndsAt ?? endDate) <= now) return SubscriptionStatus.Expired;
            return status;
        }

        var total = subs.Count;
        var active = subs.Count(s => EffectiveStatusOf(s.Status, s.EndDate, s.TrialEndsAt, utcNow) == SubscriptionStatus.Active);
        var trialing = subs.Count(s => EffectiveStatusOf(s.Status, s.EndDate, s.TrialEndsAt, utcNow) == SubscriptionStatus.Trialing);
        var expired = subs.Count(s => EffectiveStatusOf(s.Status, s.EndDate, s.TrialEndsAt, utcNow) == SubscriptionStatus.Expired);
        var canceled = subs.Count(s => EffectiveStatusOf(s.Status, s.EndDate, s.TrialEndsAt, utcNow) == SubscriptionStatus.Canceled);
        var scheduledCancels = subs.Count(s =>
            s.CancelAtPeriodEnd &&
            EffectiveStatusOf(s.Status, s.EndDate, s.TrialEndsAt, utcNow) is SubscriptionStatus.Active or SubscriptionStatus.Trialing);
        var expiringSoonCutoff = utcNow.AddDays(expiringDays);
        var expiringSoon = subs.Count(s =>
        {
            var eff = EffectiveStatusOf(s.Status, s.EndDate, s.TrialEndsAt, utcNow);
            if (eff is not (SubscriptionStatus.Active or SubscriptionStatus.Trialing)) return false;
            var expiry = eff == SubscriptionStatus.Trialing ? (s.TrialEndsAt ?? s.EndDate) : s.EndDate;
            return expiry > utcNow && expiry <= expiringSoonCutoff;
        });

        // Historical term events from TenantSubscriptionTermHistories
        var termHistoryQuery = context.TenantSubscriptionTermHistories
            .AsNoTracking()
            .Where(h => !h.TenantSubscription.Tenant.IsDeleted);

        if (request.PlanId.HasValue) termHistoryQuery = termHistoryQuery.Where(h => h.PlanId == request.PlanId.Value);
        if (request.BillingCycle.HasValue) termHistoryQuery = termHistoryQuery.Where(h => h.BillingCycle == request.BillingCycle.Value);

        var termEvents = await termHistoryQuery
            .Where(h => h.SupersededAt < period.EndUtc && (!period.StartUtc.HasValue || h.SupersededAt >= period.StartUtc.Value))
            .Select(h => new { h.ChangeType, h.SupersededAt })
            .ToListAsync(ct);

        var renewalsCount = termEvents.Count(e =>
            e.ChangeType is SubscriptionTermChangeTypes.RenewedKeepingTerms or SubscriptionTermChangeTypes.RenewedWithCurrentTerms);
        var expiredEventsCount = termEvents.Count(e => e.ChangeType == SubscriptionTermChangeTypes.Expired);
        var canceledEventsCount = termEvents.Count(e => e.ChangeType == SubscriptionTermChangeTypes.CancellationExecuted);
        var renewalRate = ReportDateRangeResolver.ComputeRatePercent(renewalsCount, renewalsCount + expiredEventsCount + canceledEventsCount);

        var trialsConverted = termEvents.Count(e => e.ChangeType == SubscriptionTermChangeTypes.TrialConverted);
        var trialsExpired = termEvents.Count(e => e.ChangeType == SubscriptionTermChangeTypes.TrialExpired);
        var trialConversionRate = ReportDateRangeResolver.ComputeRatePercent(trialsConverted, trialsConverted + trialsExpired);

        var kpis = new List<ReportKpiCardDto>
        {
            new("totalSubscriptions", localizer.Get("Kpi.TotalSubscriptions"), total, total.ToString("N0"), "number"),
            new("activeSubscriptions", localizer.Get("Kpi.ActiveSubscriptions"), active, active.ToString("N0"), "number"),
            new("trialingSubscriptions", localizer.Get("Kpi.TrialingSubscriptions"), trialing, trialing.ToString("N0"), "number"),
            new("expiredSubscriptions", localizer.Get("Kpi.ExpiredSubscriptions"), expired, expired.ToString("N0"), "number"),
            new("canceledSubscriptions", localizer.Get("Kpi.CanceledSubscriptions"), canceled, canceled.ToString("N0"), "number"),
            new("expiringSoon", localizer.Get("Kpi.ExpiringSoon"), expiringSoon, expiringSoon.ToString("N0"), "number"),
            new("renewalRate", localizer.Get("Kpi.RenewalRate"), renewalRate,
                renewalRate.HasValue ? $"{renewalRate.Value:0.##}%" : localizer.Get("Unavailable"),
                renewalRate.HasValue ? "percent" : "unavailable", IsPeriodMetric: true),
            new("trialConversionRate", localizer.Get("Kpi.TrialConversionRate"), trialConversionRate,
                trialConversionRate.HasValue ? $"{trialConversionRate.Value:0.##}%" : localizer.Get("Unavailable"),
                trialConversionRate.HasValue ? "percent" : "unavailable", IsPeriodMetric: true)
        };

        var earliest = subs.Count > 0 ? ReportDateRangeResolver.ToCairoDate(subs.Min(s => s.CreatedAt)) : (DateOnly?)null;
        var buckets = ReportTimeSeriesHelper.BuildBuckets(period, earliest, localizer.IsRtl);
        var newCounts = new int[buckets.Count];
        var renewalCounts = new int[buckets.Count];
        var cancelCounts = new int[buckets.Count];

        foreach (var s in subs)
        {
            if (period.StartUtc.HasValue && s.CreatedAt < period.StartUtc.Value) continue;
            if (s.CreatedAt >= period.EndUtc) continue;
            var idx = ReportTimeSeriesHelper.FindBucketIndex(buckets, ReportDateRangeResolver.ToCairoDate(s.CreatedAt));
            if (idx >= 0) newCounts[idx]++;
        }

        foreach (var e in termEvents)
        {
            var idx = ReportTimeSeriesHelper.FindBucketIndex(buckets, ReportDateRangeResolver.ToCairoDate(e.SupersededAt));
            if (idx < 0) continue;
            if (e.ChangeType is SubscriptionTermChangeTypes.RenewedKeepingTerms or SubscriptionTermChangeTypes.RenewedWithCurrentTerms)
                renewalCounts[idx]++;
            else if (e.ChangeType == SubscriptionTermChangeTypes.CancellationExecuted)
                cancelCounts[idx]++;
        }

        var billingCyclePoints = new List<ReportChartPointDto>
        {
            new("Monthly", localizer.Get("Cycle.Monthly"), subs.Count(s => s.BillingCycle == BillingCycle.Monthly), FilterKey: "billingCycle", FilterValue: "Monthly"),
            new("Yearly", localizer.Get("Cycle.Yearly"), subs.Count(s => s.BillingCycle == BillingCycle.Yearly), FilterKey: "billingCycle", FilterValue: "Yearly")
        };

        var planDistPoints = subs
            .GroupBy(s => new { s.PlanId, s.PlanName })
            .OrderByDescending(g => g.Count())
            .Select(g => new ReportChartPointDto(
                g.Key.PlanId.ToString(),
                g.Key.PlanName,
                g.Count(),
                FilterKey: "planId",
                FilterValue: g.Key.PlanId.ToString()))
            .ToList();

        var charts = new List<ReportChartSeriesDto>
        {
            new("newSubscriptions", localizer.Get("Chart.NewSubscriptions"), "line",
                buckets.Select((b, i) => new ReportChartPointDto(b.Key, b.Label, newCounts[i])).ToList(),
                localizer.Get("Kpi.TotalSubscriptions")),
            new("renewalsOverTime", localizer.Get("Chart.RenewalsOverTime"), "bar",
                buckets.Select((b, i) => new ReportChartPointDto(b.Key, b.Label, renewalCounts[i], cancelCounts[i])).ToList(),
                localizer.Get("Chart.RenewalsOverTime"),
                localizer.Get("Chart.CancellationsOverTime")),
            new("billingCycles", localizer.Get("Chart.BillingCycles"), "donut", billingCyclePoints),
            new("subscriptionsByPlan", localizer.Get("Chart.SubscriptionsByPlanStatus"), "bar", planDistPoints, localizer.Get("Kpi.TotalSubscriptions"))
        };

        if (canViewSensitive)
        {
            var reasonPoints = subs
                .Where(s => !string.IsNullOrWhiteSpace(s.CancellationReason))
                .GroupBy(s => s.CancellationReason!.Trim())
                .OrderByDescending(g => g.Count())
                .Take(10)
                .Select(g => new ReportChartPointDto(g.Key, g.Key, g.Count()))
                .ToList();

            charts.Add(new ReportChartSeriesDto(
                "cancellationReasons",
                localizer.Get("Chart.CancellationReasons"),
                "bar",
                reasonPoints,
                localizer.Get("Kpi.CanceledSubscriptions"),
                Note: $"{localizer.Get("Kpi.ScheduledCancellations")}: {scheduledCancels}"));
        }

        var result = new SubscriptionsReportDto(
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

public sealed record GetSubscriptionsReportTableQuery(
    ReportPeriodPreset Preset = ReportPeriodPreset.Last30Days,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    SubscriptionStatus? Status = null,
    BillingCycle? BillingCycle = null,
    int? PlanId = null,
    bool? CancelAtPeriodEnd = null,
    string? Search = null,
    string? SortBy = "createdAt",
    bool SortDescending = true,
    int PageNumber = 1,
    int PageSize = 10
) : IRequest<PagedResult<SubscriptionReportRowDto>>;

public sealed class GetSubscriptionsReportTableQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IReportLocalizer localizer) : IRequestHandler<GetSubscriptionsReportTableQuery, PagedResult<SubscriptionReportRowDto>>
{
    public async Task<PagedResult<SubscriptionReportRowDto>> Handle(GetSubscriptionsReportTableQuery request, CancellationToken ct)
    {
        var page = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var period = ReportDateRangeResolver.Resolve(request.Preset, request.StartDate, request.EndDate);
        var userId = currentUserService.UserId ?? string.Empty;
        var canViewSensitive = await permissionService.IsPlatformAdminAsync(userId, ct)
            || await permissionService.HasPermissionAsync(userId, Permissions.Tenants.ViewSensitiveData, ct);

        var query = context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => !s.Tenant.IsDeleted);

        if (period.StartUtc.HasValue && request.Preset != ReportPeriodPreset.AllTime)
        {
            query = query.Where(s => s.CreatedAt >= period.StartUtc.Value && s.CreatedAt < period.EndUtc);
        }

        if (request.Status.HasValue) query = query.Where(s => s.Status == request.Status.Value);
        if (request.BillingCycle.HasValue) query = query.Where(s => s.BillingCycle == request.BillingCycle.Value);
        if (request.PlanId.HasValue) query = query.Where(s => s.PlanId == request.PlanId.Value);
        if (request.CancelAtPeriodEnd.HasValue) query = query.Where(s => s.CancelAtPeriodEnd == request.CancelAtPeriodEnd.Value);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(s =>
                s.Tenant.Name.ToLower().Contains(term) ||
                (s.PlanNameSnapshot ?? s.Plan.Name).ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(ct);

        query = (request.SortBy?.Trim().ToLowerInvariant()) switch
        {
            "tenantname" => request.SortDescending ? query.OrderByDescending(s => s.Tenant.Name).ThenByDescending(s => s.Id) : query.OrderBy(s => s.Tenant.Name).ThenBy(s => s.Id),
            "agreedprice" => request.SortDescending ? query.OrderByDescending(s => s.AgreedPrice).ThenByDescending(s => s.Id) : query.OrderBy(s => s.AgreedPrice).ThenBy(s => s.Id),
            "enddate" => request.SortDescending ? query.OrderByDescending(s => s.EndDate).ThenByDescending(s => s.Id) : query.OrderBy(s => s.EndDate).ThenBy(s => s.Id),
            _ => request.SortDescending ? query.OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id) : query.OrderBy(s => s.CreatedAt).ThenBy(s => s.Id)
        };

        var rows = await query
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
                s.EndDate,
                s.CancellationReason
            })
            .ToListAsync(ct);

        var items = rows.Select(r => new SubscriptionReportRowDto(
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
            r.Currency,
            r.StartDate,
            r.EndDate,
            canViewSensitive ? r.CancellationReason : null)).ToList();

        return new PagedResult<SubscriptionReportRowDto>(items, page, pageSize, totalCount);
    }
}
