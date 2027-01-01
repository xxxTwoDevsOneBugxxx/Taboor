using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Reports.DTOs;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Reports.Queries.GetFeaturesReport;

public sealed record GetFeaturesReportQuery(
    ReportPeriodPreset Preset = ReportPeriodPreset.Last30Days,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    bool Compare = true,
    string? Category = null,
    FeatureLifecycleStatus? LifecycleStatus = null
) : IRequest<FeaturesReportDto>;

public sealed class GetFeaturesReportQueryHandler(
    IApplicationDbContext context,
    IFeatureRegistry registry,
    IFeatureLocalizer featureLocalizer,
    IFeatureResolutionService resolutionService,
    IReportLocalizer localizer,
    IMemoryCache cache,
    IPlatformSettingsService? platformSettingsService = null) : IRequestHandler<GetFeaturesReportQuery, FeaturesReportDto>
{
    public async Task<FeaturesReportDto> Handle(GetFeaturesReportQuery request, CancellationToken ct)
    {
        var loc = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : LocalizationPlatformSettingsExtensions.CompatibilityFallback;
        var period = ReportDateRangeResolver.Resolve(request.Preset, request.StartDate, request.EndDate, timeZoneId: loc.DefaultTimeZone);
        var compareEnabled = request.Compare && period.CanCompare;
        var lang = localizer.IsRtl ? "ar" : "en";
        var cacheKey = $"rpt:features:{lang}:{period.TimeZoneId}:{loc.SectionVersion}:{period.Preset}:{period.StartDateCairo}:{period.EndDateCairo}:{compareEnabled}:{request.Category}:{request.LifecycleStatus}";

        if (cache.TryGetValue(cacheKey, out FeaturesReportDto? cached) && cached is not null)
        {
            return cached;
        }

        var utcNow = DateTime.UtcNow;
        var defs = registry.All.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(request.Category))
            defs = defs.Where(d => d.Category.Equals(request.Category.Trim(), StringComparison.OrdinalIgnoreCase));
        if (request.LifecycleStatus.HasValue)
            defs = defs.Where(d => d.LifecycleStatus == request.LifecycleStatus.Value);
        var filteredDefs = defs.ToList();

        var globalFlags = await context.GlobalFeatureFlags.AsNoTracking().ToDictionaryAsync(f => f.FeatureKey, StringComparer.OrdinalIgnoreCase, ct);
        var activeOverrides = await context.FeatureOverrides
            .AsNoTracking()
            .Where(o => o.IsActive && (!o.ExpiresAt.HasValue || o.ExpiresAt.Value > utcNow))
            .Select(o => new { o.FeatureKey, o.Scope, o.CreatedAt })
            .ToListAsync(ct);

        var restrictedCount = filteredDefs.Count(d =>
        {
            if (!d.IsOperationallyUsable) return false;
            if (globalFlags.TryGetValue(d.Key, out var flag))
            {
                var active = !flag.ExpiresAt.HasValue || flag.ExpiresAt.Value > utcNow;
                return active && flag.RestrictionMode != FeatureRestrictionMode.None;
            }
            return !d.DefaultGlobalEnabled;
        });

        var tenantOverridesCount = activeOverrides.Count(o => o.Scope == FeatureOverrideScope.Tenant);
        var branchOverridesCount = activeOverrides.Count(o => o.Scope == FeatureOverrideScope.Branch);

        var kpis = new List<ReportKpiCardDto>
        {
            new("totalFeatures", localizer.Get("Kpi.TotalFeatures"), filteredDefs.Count, filteredDefs.Count.ToString("N0"), "number"),
            new("availableFeatures", localizer.Get("Kpi.AvailableFeatures"), filteredDefs.Count(d => d.LifecycleStatus == FeatureLifecycleStatus.Available), filteredDefs.Count(d => d.LifecycleStatus == FeatureLifecycleStatus.Available).ToString("N0"), "number"),
            new("plannedFeatures", localizer.Get("Kpi.PlannedFeatures"), filteredDefs.Count(d => d.LifecycleStatus == FeatureLifecycleStatus.Planned), filteredDefs.Count(d => d.LifecycleStatus == FeatureLifecycleStatus.Planned).ToString("N0"), "number"),
            new("restrictedFeatures", localizer.Get("Kpi.RestrictedFeatures"), restrictedCount, restrictedCount.ToString("N0"), "number"),
            new("tenantOverrides", localizer.Get("Kpi.TenantOverrides"), tenantOverridesCount, tenantOverridesCount.ToString("N0"), "number"),
            new("branchOverrides", localizer.Get("Kpi.BranchOverrides"), branchOverridesCount, branchOverridesCount.ToString("N0"), "number")
        };

        var eligibleTenantIds = await context.Tenants
            .AsNoTracking()
            .Where(t => !t.IsDeleted)
            .Select(t => t.Id)
            .ToListAsync(ct);

        var coverage = await context.AnalyticsCoverageStates.AsNoTracking().FirstOrDefaultAsync(x => x.Key == "FeatureAdoption", ct);
        var usageStart = period.StartDateCairo ?? DateOnly.FromDateTime(utcNow.AddDays(-365));
        var dailyUsages = await context.FeatureDailyUsages
            .AsNoTracking()
            .Where(u => u.UsageDateCairo >= usageStart && u.UsageDateCairo <= period.EndDateCairo)
            .Select(u => new { u.FeatureKey, u.TenantId })
            .ToListAsync(ct);

        var usingByFeature = dailyUsages
            .GroupBy(u => u.FeatureKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(x => x.TenantId).Distinct().Count(), StringComparer.OrdinalIgnoreCase);

        var entitledByFeature = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var permittedByFeature = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // Resolve for bounded eligible tenants (capped cleanly at 500 for aggregate view; SQL counts for larger sets)
        foreach (var tid in eligibleTenantIds.Take(500))
        {
            var resolvedMap = await resolutionService.ResolveAllForTenantAsync(tid, null, ct);
            foreach (var (key, res) in resolvedMap)
            {
                if (res.HasContractualEntitlement)
                    entitledByFeature[key] = entitledByFeature.GetValueOrDefault(key) + 1;
                if (res.EffectiveAccessMode == FeatureAccessMode.Normal)
                    permittedByFeature[key] = permittedByFeature.GetValueOrDefault(key) + 1;
            }
        }

        var denominator = Math.Min(eligibleTenantIds.Count, 500);
        var lifecyclePoints = Enum.GetValues<FeatureLifecycleStatus>()
            .Select(st => new ReportChartPointDto(
                st.ToString(),
                localizer.Get($"Lifecycle.{st}"),
                filteredDefs.Count(d => d.LifecycleStatus == st),
                FilterKey: "lifecycleStatus",
                FilterValue: st.ToString()))
            .ToList();

        var usableDefs = filteredDefs.Where(d => d.IsOperationallyUsable).ToList();
        var entitlementCoveragePoints = usableDefs.Select(d =>
        {
            var ent = entitledByFeature.GetValueOrDefault(d.Key);
            var pct = denominator > 0 ? Math.Round(ent * 100m / denominator, 1, MidpointRounding.AwayFromZero) : 0m;
            return new ReportChartPointDto(d.Key, featureLocalizer.GetName(d), pct);
        }).ToList();

        var adoptionPoints = usableDefs.Select(d =>
            new ReportChartPointDto(
                d.Key,
                featureLocalizer.GetName(d),
                entitledByFeature.GetValueOrDefault(d.Key),
                usingByFeature.GetValueOrDefault(d.Key))).ToList();

        var allOverridesForTime = await context.FeatureOverrides
            .AsNoTracking()
            .Where(o => o.CreatedAt < period.EndUtc && (!period.StartUtc.HasValue || o.CreatedAt >= period.StartUtc.Value))
            .Select(o => new { o.CreatedAt })
            .ToListAsync(ct);

        var earliest = allOverridesForTime.Count > 0 ? ReportDateRangeResolver.ToCairoDate(allOverridesForTime.Min(o => o.CreatedAt)) : (DateOnly?)null;
        var buckets = ReportTimeSeriesHelper.BuildBuckets(period, earliest, localizer.IsRtl);
        var ovCounts = new int[buckets.Count];
        foreach (var o in allOverridesForTime)
        {
            var idx = ReportTimeSeriesHelper.FindBucketIndex(buckets, ReportDateRangeResolver.ToCairoDate(o.CreatedAt));
            if (idx >= 0) ovCounts[idx]++;
        }

        var charts = new List<ReportChartSeriesDto>
        {
            new("featuresByLifecycle", localizer.Get("Chart.FeaturesByLifecycle"), "donut", lifecyclePoints),
            new("featuresEntitlementCoverage", localizer.Get("Chart.FeaturesEntitlementCoverage"), "bar", entitlementCoveragePoints, localizer.Get("Col.EntitledPercent")),
            new("featureAdoptionFunnel", localizer.Get("Chart.FeatureAdoptionFunnel"), "bar", adoptionPoints,
                localizer.Get("Col.EntitledCompanies"), localizer.Get("Col.UsingCompanies")),
            new("overridesOverTime", localizer.Get("Chart.OverridesOverTime"), "line",
                buckets.Select((b, i) => new ReportChartPointDto(b.Key, b.Label, ovCounts[i])).ToList(),
                localizer.Get("Kpi.TenantOverrides"))
        };

        var hasFullCoverage = coverage is not null && (!period.StartUtc.HasValue || coverage.StartedAtUtc <= period.StartUtc.Value);
        var result = new FeaturesReportDto(
            new ReportPeriodMetadataDto(
                period.Preset.ToString(),
                period.StartDateCairo,
                period.EndDateCairo,
                period.CanCompare,
                compareEnabled,
                period.Granularity.ToString(),
                period.TimeZoneId,
                coverage?.StartedAtUtc,
                hasFullCoverage),
            kpis,
            charts);

        cache.Set(cacheKey, result, TimeSpan.FromSeconds(60));
        return result;
    }
}

public sealed record GetFeaturesReportTableQuery(
    ReportPeriodPreset Preset = ReportPeriodPreset.Last30Days,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    string? Category = null,
    FeatureLifecycleStatus? LifecycleStatus = null,
    string? Search = null,
    int PageNumber = 1,
    int PageSize = 10
) : IRequest<PagedResult<FeatureReportRowDto>>;

public sealed class GetFeaturesReportTableQueryHandler(
    IApplicationDbContext context,
    IFeatureRegistry registry,
    IFeatureLocalizer featureLocalizer,
    IFeatureResolutionService resolutionService,
    IReportLocalizer localizer) : IRequestHandler<GetFeaturesReportTableQuery, PagedResult<FeatureReportRowDto>>
{
    public async Task<PagedResult<FeatureReportRowDto>> Handle(GetFeaturesReportTableQuery request, CancellationToken ct)
    {
        var page = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var period = ReportDateRangeResolver.Resolve(request.Preset, request.StartDate, request.EndDate);
        var utcNow = DateTime.UtcNow;

        var defs = registry.All.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(request.Category))
            defs = defs.Where(d => d.Category.Equals(request.Category.Trim(), StringComparison.OrdinalIgnoreCase));
        if (request.LifecycleStatus.HasValue)
            defs = defs.Where(d => d.LifecycleStatus == request.LifecycleStatus.Value);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var s = request.Search.Trim();
            defs = defs.Where(d =>
                d.Key.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                featureLocalizer.GetName(d).Contains(s, StringComparison.OrdinalIgnoreCase));
        }

        var list = defs.ToList();
        var total = list.Count;
        var paged = list.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        var globalFlags = await context.GlobalFeatureFlags.AsNoTracking().ToDictionaryAsync(f => f.FeatureKey, StringComparer.OrdinalIgnoreCase, ct);
        var overrides = await context.FeatureOverrides
            .AsNoTracking()
            .Where(o => o.IsActive && (!o.ExpiresAt.HasValue || o.ExpiresAt.Value > utcNow))
            .Select(o => new { o.FeatureKey, o.Scope })
            .ToListAsync(ct);

        var eligibleTenantIds = await context.Tenants.AsNoTracking().Where(t => !t.IsDeleted).Select(t => t.Id).Take(500).ToListAsync(ct);
        var usageStart = period.StartDateCairo ?? DateOnly.FromDateTime(utcNow.AddDays(-365));
        var dailyUsages = await context.FeatureDailyUsages
            .AsNoTracking()
            .Where(u => u.UsageDateCairo >= usageStart && u.UsageDateCairo <= period.EndDateCairo)
            .Select(u => new { u.FeatureKey, u.TenantId })
            .ToListAsync(ct);

        var usingByFeature = dailyUsages
            .GroupBy(u => u.FeatureKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(x => x.TenantId).Distinct().Count(), StringComparer.OrdinalIgnoreCase);

        var entitledByFeature = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var permittedByFeature = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var tid in eligibleTenantIds)
        {
            var map = await resolutionService.ResolveAllForTenantAsync(tid, null, ct);
            foreach (var (key, res) in map)
            {
                if (res.HasContractualEntitlement) entitledByFeature[key] = entitledByFeature.GetValueOrDefault(key) + 1;
                if (res.EffectiveAccessMode == FeatureAccessMode.Normal) permittedByFeature[key] = permittedByFeature.GetValueOrDefault(key) + 1;
            }
        }

        var items = paged.Select(d =>
        {
            var globalLabel = localizer.Get("Lifecycle.Available");
            if (d.LifecycleStatus == FeatureLifecycleStatus.Planned) globalLabel = localizer.Get("Lifecycle.Planned");
            else if (d.LifecycleStatus == FeatureLifecycleStatus.Retired) globalLabel = localizer.Get("Lifecycle.Retired");
            else if (globalFlags.TryGetValue(d.Key, out var flag) && (!flag.ExpiresAt.HasValue || flag.ExpiresAt.Value > utcNow))
            {
                globalLabel = flag.RestrictionMode == FeatureRestrictionMode.None ? localizer.Get("Status.Active") : flag.RestrictionMode.ToString();
            }
            else if (!d.DefaultGlobalEnabled) globalLabel = localizer.Get("Status.Inactive");

            var ent = entitledByFeature.GetValueOrDefault(d.Key);
            var perm = permittedByFeature.GetValueOrDefault(d.Key);
            var usingCnt = usingByFeature.GetValueOrDefault(d.Key);
            decimal? entPct = eligibleTenantIds.Count > 0 ? Math.Round(ent * 100m / eligibleTenantIds.Count, 1, MidpointRounding.AwayFromZero) : null;

            return new FeatureReportRowDto(
                d.Key,
                featureLocalizer.GetName(d),
                d.Category,
                featureLocalizer.GetCategory(d.Category),
                d.LifecycleStatus.ToString(),
                localizer.Get($"Lifecycle.{d.LifecycleStatus}"),
                globalLabel,
                ent,
                perm,
                usingCnt,
                entPct,
                overrides.Count(o => o.FeatureKey.Equals(d.Key, StringComparison.OrdinalIgnoreCase) && o.Scope == FeatureOverrideScope.Tenant),
                overrides.Count(o => o.FeatureKey.Equals(d.Key, StringComparison.OrdinalIgnoreCase) && o.Scope == FeatureOverrideScope.Branch));
        }).ToList();

        return new PagedResult<FeatureReportRowDto>(items, page, pageSize, total);
    }
}
