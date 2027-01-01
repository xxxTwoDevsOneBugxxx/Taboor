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

namespace Taboor_Application.Features.Reports.Queries.GetTenantsReport;

public sealed record GetTenantsReportQuery(
    ReportPeriodPreset Preset = ReportPeriodPreset.Last30Days,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    bool Compare = true,
    TenantStatus? Status = null,
    BusinessCategory? Category = null,
    int? PlanId = null,
    string? BranchSizeBucket = null
) : IRequest<TenantsReportDto>;

public sealed class GetTenantsReportQueryHandler(
    IApplicationDbContext context,
    IReportLocalizer localizer,
    IMemoryCache cache,
    IPlatformSettingsService? platformSettingsService = null) : IRequestHandler<GetTenantsReportQuery, TenantsReportDto>
{
    public async Task<TenantsReportDto> Handle(GetTenantsReportQuery request, CancellationToken ct)
    {
        var loc = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : LocalizationPlatformSettingsExtensions.CompatibilityFallback;
        var period = ReportDateRangeResolver.Resolve(request.Preset, request.StartDate, request.EndDate, timeZoneId: loc.DefaultTimeZone);
        var compareEnabled = request.Compare && period.CanCompare;
        var lang = localizer.IsRtl ? "ar" : "en";
        var cacheKey = $"rpt:tenants:{lang}:{period.TimeZoneId}:{loc.SectionVersion}:{period.Preset}:{period.StartDateCairo}:{period.EndDateCairo}:{compareEnabled}:{request.Status}:{request.Category}:{request.PlanId}:{request.BranchSizeBucket}";

        if (cache.TryGetValue(cacheKey, out TenantsReportDto? cached) && cached is not null)
        {
            return cached;
        }

        // Base non-deleted tenants projected minimally in SQL
        var baseQuery = context.Tenants
            .AsNoTracking()
            .Where(t => !t.IsDeleted);

        if (request.Status.HasValue)
            baseQuery = baseQuery.Where(t => t.Status == request.Status.Value);
        if (request.Category.HasValue)
            baseQuery = baseQuery.Where(t => t.Category == request.Category.Value);
        if (request.PlanId.HasValue)
        {
            var pid = request.PlanId.Value;
            baseQuery = baseQuery.Where(t => context.TenantSubscriptions
                .Where(s => s.TenantId == t.Id)
                .OrderByDescending(s => s.StartDate)
                .ThenByDescending(s => s.CreatedAt)
                .Select(s => s.PlanId)
                .FirstOrDefault() == pid);
        }

        var tenants = await baseQuery
            .Select(t => new
            {
                t.Id,
                t.Status,
                t.Category,
                t.CreatedAt,
                PlanId = context.TenantSubscriptions
                    .Where(s => s.TenantId == t.Id)
                    .OrderByDescending(s => s.StartDate)
                    .ThenByDescending(s => s.CreatedAt)
                    .Select(s => (int?)s.PlanId)
                    .FirstOrDefault(),
                PlanName = context.TenantSubscriptions
                    .Where(s => s.TenantId == t.Id)
                    .OrderByDescending(s => s.StartDate)
                    .ThenByDescending(s => s.CreatedAt)
                    .Select(s => s.PlanNameSnapshot ?? s.Plan.Name)
                    .FirstOrDefault(),
                BranchCount = context.Branches.Count(b => b.TenantId == t.Id && b.IsActive),
                MemberCount = context.TenantMembers.Count(m => m.TenantId == t.Id && m.IsActive)
            })
            .ToListAsync(ct);

        if (!string.IsNullOrWhiteSpace(request.BranchSizeBucket))
        {
            tenants = tenants.Where(t => GetBranchBucketKey(t.BranchCount) == request.BranchSizeBucket).ToList();
        }

        var total = tenants.Count;
        var active = tenants.Count(t => t.Status == TenantStatus.Active);
        var pending = tenants.Count(t => t.Status == TenantStatus.Pending);
        var suspended = tenants.Count(t => t.Status == TenantStatus.Suspended);

        var newInPeriod = period.StartUtc.HasValue
            ? tenants.Count(t => t.CreatedAt >= period.StartUtc.Value && t.CreatedAt < period.EndUtc)
            : tenants.Count(t => t.CreatedAt < period.EndUtc);

        int? prevNew = null;
        decimal? growthRate = null;
        if (compareEnabled && period.PreviousStartUtc.HasValue && period.PreviousEndUtc.HasValue)
        {
            var pCount = tenants.Count(t => t.CreatedAt >= period.PreviousStartUtc.Value && t.CreatedAt < period.PreviousEndUtc.Value);
            prevNew = pCount;
            growthRate = ReportDateRangeResolver.ComputeGrowthPercent(newInPeriod, pCount);
        }

        var kpis = new List<ReportKpiCardDto>
        {
            new("totalCompanies", localizer.Get("Kpi.TotalCompanies"), total, total.ToString("N0"), "number", IsPeriodMetric: false),
            new("activeCompanies", localizer.Get("Kpi.ActiveCompanies"), active, active.ToString("N0"), "number", IsPeriodMetric: false),
            new("pendingCompanies", localizer.Get("Kpi.PendingCompanies"), pending, pending.ToString("N0"), "number", IsPeriodMetric: false),
            new("suspendedCompanies", localizer.Get("Kpi.SuspendedCompanies"), suspended, suspended.ToString("N0"), "number", IsPeriodMetric: false),
            new("newCompanies", localizer.Get("Kpi.NewCompanies"), newInPeriod, newInPeriod.ToString("N0"), "number", prevNew, growthRate, IsPeriodMetric: true),
            new("companyGrowthRate", localizer.Get("Kpi.CompanyGrowthRate"), growthRate,
                growthRate.HasValue ? $"{growthRate.Value:+#0.##;-#0.##;0}%" : localizer.Get("Unavailable"),
                growthRate.HasValue ? "percent" : "unavailable", IsPeriodMetric: true,
                Note: !compareEnabled ? localizer.Get("AllTime") : null)
        };

        var earliest = tenants.Count > 0 ? ReportDateRangeResolver.ToCairoDate(tenants.Min(t => t.CreatedAt)) : (DateOnly?)null;
        var buckets = ReportTimeSeriesHelper.BuildBuckets(period, earliest, localizer.IsRtl);
        var growthCounts = new int[buckets.Count];
        foreach (var t in tenants)
        {
            if (period.StartUtc.HasValue && t.CreatedAt < period.StartUtc.Value) continue;
            if (t.CreatedAt >= period.EndUtc) continue;
            var idx = ReportTimeSeriesHelper.FindBucketIndex(buckets, ReportDateRangeResolver.ToCairoDate(t.CreatedAt));
            if (idx >= 0) growthCounts[idx]++;
        }

        var growthPoints = buckets.Select((b, i) => new ReportChartPointDto(b.Key, b.Label, growthCounts[i])).ToList();

        var categoryPoints = tenants
            .GroupBy(t => t.Category)
            .OrderByDescending(g => g.Count())
            .Select(g => new ReportChartPointDto(
                g.Key.ToString(),
                localizer.Get($"Category.{g.Key}"),
                g.Count(),
                FilterKey: "category",
                FilterValue: g.Key.ToString()))
            .ToList();

        var statusPoints = Enum.GetValues<TenantStatus>()
            .Select(st => new ReportChartPointDto(
                st.ToString(),
                localizer.Get($"Status.{st}"),
                tenants.Count(t => t.Status == st),
                FilterKey: "status",
                FilterValue: st.ToString()))
            .ToList();

        var planPoints = tenants
            .GroupBy(t => new { t.PlanId, Name = t.PlanName ?? localizer.Get("None") })
            .OrderByDescending(g => g.Count())
            .Select(g => new ReportChartPointDto(
                g.Key.PlanId?.ToString() ?? "none",
                g.Key.Name,
                g.Count(),
                FilterKey: g.Key.PlanId.HasValue ? "planId" : null,
                FilterValue: g.Key.PlanId?.ToString()))
            .ToList();

        var branchBuckets = new[] { "0", "1", "2-5", "6+" };
        var branchSizePoints = branchBuckets
            .Select(bk => new ReportChartPointDto(
                bk,
                LocalizeBucket(bk, localizer),
                tenants.Count(t => GetBranchBucketKey(t.BranchCount) == bk),
                FilterKey: "branchSizeBucket",
                FilterValue: bk))
            .ToList();

        var memberBuckets = new[] { "0", "1-5", "6-20", "21+" };
        var memberSizePoints = memberBuckets
            .Select(bk => new ReportChartPointDto(
                bk,
                LocalizeBucket(bk, localizer),
                tenants.Count(t => GetMemberBucketKey(t.MemberCount) == bk)))
            .ToList();

        var charts = new List<ReportChartSeriesDto>
        {
            new("tenantsGrowth", localizer.Get("Chart.TenantsGrowth"), "line", growthPoints, localizer.Get("Kpi.NewCompanies")),
            new("tenantsByCategory", localizer.Get("Chart.TenantsByCategory"), "bar", categoryPoints, localizer.Get("Kpi.TotalCompanies")),
            new("tenantsByStatus", localizer.Get("Chart.TenantsByStatus"), "donut", statusPoints),
            new("tenantsByPlan", localizer.Get("Chart.TenantsByPlan"), "bar", planPoints, localizer.Get("Kpi.TotalCompanies")),
            new("tenantsByBranchSize", localizer.Get("Chart.TenantsByBranchSize"), "bar", branchSizePoints, localizer.Get("Kpi.TotalCompanies")),
            new("tenantsByMemberSize", localizer.Get("Chart.TenantsByMemberSize"), "bar", memberSizePoints, localizer.Get("Kpi.TotalCompanies"))
        };

        var result = new TenantsReportDto(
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

    public static string GetBranchBucketKey(int count) => count switch
    {
        <= 0 => "0",
        1 => "1",
        <= 5 => "2-5",
        _ => "6+"
    };

    public static string GetMemberBucketKey(int count) => count switch
    {
        <= 0 => "0",
        <= 5 => "1-5",
        <= 20 => "6-20",
        _ => "21+"
    };

    private static string LocalizeBucket(string key, IReportLocalizer localizer) => key switch
    {
        "0" => localizer.Get("Bucket.Zero"),
        "1" => localizer.Get("Bucket.One"),
        "2-5" => localizer.Get("Bucket.TwoToFive"),
        "6+" => localizer.Get("Bucket.SixPlus"),
        "1-5" => localizer.Get("Bucket.OneToFive"),
        "6-20" => localizer.Get("Bucket.SixToTwenty"),
        "21+" => localizer.Get("Bucket.TwentyOnePlus"),
        _ => key
    };
}

public sealed record GetTenantsReportTableQuery(
    ReportPeriodPreset Preset = ReportPeriodPreset.Last30Days,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    TenantStatus? Status = null,
    BusinessCategory? Category = null,
    int? PlanId = null,
    string? BranchSizeBucket = null,
    string? Search = null,
    string? SortBy = "createdAt",
    bool SortDescending = true,
    int PageNumber = 1,
    int PageSize = 10
) : IRequest<PagedResult<TenantReportRowDto>>;

public sealed class GetTenantsReportTableQueryHandler(
    IApplicationDbContext context,
    IReportLocalizer localizer) : IRequestHandler<GetTenantsReportTableQuery, PagedResult<TenantReportRowDto>>
{
    public async Task<PagedResult<TenantReportRowDto>> Handle(GetTenantsReportTableQuery request, CancellationToken ct)
    {
        var page = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var period = ReportDateRangeResolver.Resolve(request.Preset, request.StartDate, request.EndDate);

        var query = context.Tenants.AsNoTracking().Where(t => !t.IsDeleted);

        if (period.StartUtc.HasValue && request.Preset != ReportPeriodPreset.AllTime)
        {
            // Table filters by companies created in period when a bounded period is selected, OR all?
            // Keep period consistent with report period if Preset != AllTime? Actually, report tables show companies matching filters
            // created within period if Preset != AllTime? Let's filter by CreatedAt < EndUtc and (if StartUtc != null) CreatedAt >= StartUtc
            // only when user didn't pick AllTime — wait: for Tenants report, KPIs show both Total and New in period;
            // filtering table by StartUtc..EndUtc matches "Apply date filters consistently to applicable charts, tables, metrics, and exports."
            query = query.Where(t => t.CreatedAt >= period.StartUtc.Value && t.CreatedAt < period.EndUtc);
        }

        if (request.Status.HasValue)
            query = query.Where(t => t.Status == request.Status.Value);
        if (request.Category.HasValue)
            query = query.Where(t => t.Category == request.Category.Value);
        if (request.PlanId.HasValue)
        {
            var pid = request.PlanId.Value;
            query = query.Where(t => context.TenantSubscriptions
                .Where(s => s.TenantId == t.Id)
                .OrderByDescending(s => s.StartDate)
                .ThenByDescending(s => s.CreatedAt)
                .Select(s => s.PlanId)
                .FirstOrDefault() == pid);
        }
        if (!string.IsNullOrWhiteSpace(request.BranchSizeBucket))
        {
            query = request.BranchSizeBucket switch
            {
                "0" => query.Where(t => context.Branches.Count(b => b.TenantId == t.Id && b.IsActive) == 0),
                "1" => query.Where(t => context.Branches.Count(b => b.TenantId == t.Id && b.IsActive) == 1),
                "2-5" => query.Where(t => context.Branches.Count(b => b.TenantId == t.Id && b.IsActive) >= 2 && context.Branches.Count(b => b.TenantId == t.Id && b.IsActive) <= 5),
                "6+" => query.Where(t => context.Branches.Count(b => b.TenantId == t.Id && b.IsActive) >= 6),
                _ => query
            };
        }
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var s = request.Search.Trim().ToLower();
            query = query.Where(t => t.Name.ToLower().Contains(s) || t.Slug.ToLower().Contains(s));
        }

        var totalCount = await query.CountAsync(ct);

        query = (request.SortBy?.Trim().ToLowerInvariant()) switch
        {
            "name" => request.SortDescending ? query.OrderByDescending(t => t.Name).ThenByDescending(t => t.Id) : query.OrderBy(t => t.Name).ThenBy(t => t.Id),
            "status" => request.SortDescending ? query.OrderByDescending(t => t.Status).ThenByDescending(t => t.Id) : query.OrderBy(t => t.Status).ThenBy(t => t.Id),
            "branchescount" => request.SortDescending
                ? query.OrderByDescending(t => context.Branches.Count(b => b.TenantId == t.Id && b.IsActive)).ThenByDescending(t => t.Id)
                : query.OrderBy(t => context.Branches.Count(b => b.TenantId == t.Id && b.IsActive)).ThenBy(t => t.Id),
            _ => request.SortDescending ? query.OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id) : query.OrderBy(t => t.CreatedAt).ThenBy(t => t.Id)
        };

        var rows = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new
            {
                t.Id,
                t.Name,
                t.LogoUrl,
                t.Category,
                t.Status,
                PlanName = context.TenantSubscriptions
                    .Where(s => s.TenantId == t.Id)
                    .OrderByDescending(s => s.StartDate)
                    .ThenByDescending(s => s.CreatedAt)
                    .Select(s => s.PlanNameSnapshot ?? s.Plan.Name)
                    .FirstOrDefault(),
                BranchesCount = context.Branches.Count(b => b.TenantId == t.Id && b.IsActive),
                MembersCount = context.TenantMembers.Count(m => m.TenantId == t.Id && m.IsActive),
                t.CreatedAt
            })
            .ToListAsync(ct);

        var items = rows.Select(r => new TenantReportRowDto(
            r.Id,
            r.Name,
            r.LogoUrl,
            r.Category.ToString(),
            localizer.Get($"Category.{r.Category}"),
            r.Status.ToString(),
            localizer.Get($"Status.{r.Status}"),
            r.PlanName,
            r.BranchesCount,
            r.MembersCount,
            r.CreatedAt)).ToList();

        return new PagedResult<TenantReportRowDto>(items, page, pageSize, totalCount);
    }
}
