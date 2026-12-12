using MediatR;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Exports.Common;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Reports.DTOs;
using Taboor_Application.Features.Reports.Queries.GetCommercialReport;
using Taboor_Application.Features.Reports.Queries.GetFeaturesReport;
using Taboor_Application.Features.Reports.Queries.GetPlansReport;
using Taboor_Application.Features.Reports.Queries.GetSubscriptionsReport;
using Taboor_Application.Features.Reports.Queries.GetTenantsReport;
using Taboor_Application.Features.Reports.Queries.GetUsersReport;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Exports.Providers;

internal static class ReportProviderParseHelper
{
    public static ReportPeriodPreset ParsePreset(string? raw) =>
        Enum.TryParse<ReportPeriodPreset>(raw, true, out var p) ? p : ReportPeriodPreset.Last30Days;

    public static TEnum? ParseEnum<TEnum>(Dictionary<string, string?> filters, string key) where TEnum : struct, Enum =>
        filters.TryGetValue(key, out var val) && Enum.TryParse<TEnum>(val, true, out var parsed) ? parsed : null;

    public static int? ParseInt(Dictionary<string, string?> filters, string key) =>
        filters.TryGetValue(key, out var val) && int.TryParse(val, out var parsed) ? parsed : null;

    public static bool? ParseBool(Dictionary<string, string?> filters, string key) =>
        filters.TryGetValue(key, out var val) && bool.TryParse(val, out var parsed) ? parsed : null;

    public static string FormatDateRange(ReportPeriodMetadataDto p, IReportLocalizer localizer) =>
        p.StartDateCairo.HasValue ? $"{p.StartDateCairo:yyyy-MM-dd} → {p.EndDateCairo:yyyy-MM-dd}" : localizer.Get("AllTime");
}

public sealed class TenantsReportExportProvider(ISender sender, IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "reports.tenants";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Reports.View, Permissions.Reports.ViewTenants, Permissions.Reports.Export];
    public bool SupportsCompleteReport => true;
    public bool SupportsCharts => true;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) =>
    [
        new("name", localizer.Get("Col.CompanyName"), "string"),
        new("category", localizer.Get("Col.Category"), "string"),
        new("status", localizer.Get("Col.Status"), "string"),
        new("planName", localizer.Get("Col.Plan"), "string"),
        new("branchesCount", localizer.Get("Col.BranchesCount"), "number"),
        new("membersCount", localizer.Get("Col.MembersCount"), "number"),
        new("createdAt", localizer.Get("Col.CreatedAt"), "date")
    ];

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct)
    {
        if (context.Scope == ExportScope.CurrentPage) return Math.Clamp(context.Parameters.PageSize, 1, 100);
        var res = await FetchTableAsync(context, 1, 1, ct);
        return res.TotalCount;
    }

    public async Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
    {
        var p = context.Parameters;
        var preset = ReportProviderParseHelper.ParsePreset(p.Preset);
        var status = ReportProviderParseHelper.ParseEnum<TenantStatus>(p.Filters, "status");
        var cat = ReportProviderParseHelper.ParseEnum<BusinessCategory>(p.Filters, "category");
        var planId = ReportProviderParseHelper.ParseInt(p.Filters, "planId");
        p.Filters.TryGetValue("branchSizeBucket", out var bucket);

        var kpis = new List<ExportKpiItem>();
        var charts = new List<ExportChartSeriesData>();
        var dateLabel = p.StartDate.HasValue && p.EndDate.HasValue ? $"{p.StartDate:yyyy-MM-dd} → {p.EndDate:yyyy-MM-dd}" : preset.ToString();

        if (context.Scope == ExportScope.CompleteReport)
        {
            var rpt = await sender.Send(new GetTenantsReportQuery(preset, p.StartDate, p.EndDate, p.Compare, status, cat, planId, bucket), ct);
            dateLabel = ReportProviderParseHelper.FormatDateRange(rpt.Period, localizer);
            kpis.AddRange(rpt.Kpis.Select(k => new ExportKpiItem(k.Label, k.DisplayValue ?? "—")));
            if (p.IncludeCharts)
            {
                charts.AddRange(rpt.Charts.Select(c => new ExportChartSeriesData(c.Title, c.ChartType, c.Points.Select(pt => (pt.Label, pt.Value, pt.SecondaryValue)).ToList(), c.PrimarySeriesLabel, c.SecondarySeriesLabel)));
            }
        }

        var page = context.Scope == ExportScope.CurrentPage ? Math.Max(1, p.PageNumber) : 1;
        var size = context.Scope == ExportScope.CurrentPage ? Math.Clamp(p.PageSize, 1, 100) : 100;
        var first = await FetchTableAsync(context, page, size, ct);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        AppendRows(rows, first.Items);
        onProgress?.Invoke(rows.Count, context.Scope == ExportScope.CurrentPage ? first.Items.Count : first.TotalCount);

        if (context.Scope != ExportScope.CurrentPage && first.TotalPages > 1)
        {
            for (var pg = 2; pg <= Math.Min(first.TotalPages, 200); pg++)
            {
                ct.ThrowIfCancellationRequested();
                var next = await FetchTableAsync(context, pg, size, ct);
                AppendRows(rows, next.Items);
                onProgress?.Invoke(rows.Count, first.TotalCount);
            }
        }

        return new ExportDatasetResult(
            localizer.Get("Reports.Tenants.Title"),
            localizer.Get("Reports.Tenants.Description"),
            dateLabel,
            kpis,
            charts,
            GetColumns(context),
            rows,
            first.TotalCount);
    }

    private Task<Taboor_Application.Common.Models.PagedResult<TenantReportRowDto>> FetchTableAsync(ExportExecutionContext context, int page, int size, CancellationToken ct)
    {
        var p = context.Parameters;
        p.Filters.TryGetValue("branchSizeBucket", out var bucket);
        return sender.Send(new GetTenantsReportTableQuery(
            ReportProviderParseHelper.ParsePreset(p.Preset),
            p.StartDate,
            p.EndDate,
            ReportProviderParseHelper.ParseEnum<TenantStatus>(p.Filters, "status"),
            ReportProviderParseHelper.ParseEnum<BusinessCategory>(p.Filters, "category"),
            ReportProviderParseHelper.ParseInt(p.Filters, "planId"),
            bucket,
            p.Search,
            p.SortBy,
            p.SortDescending,
            page,
            size), ct);
    }

    private static void AppendRows(List<IReadOnlyDictionary<string, object?>> target, IReadOnlyList<TenantReportRowDto> items)
    {
        foreach (var item in items)
        {
            target.Add(new Dictionary<string, object?>
            {
                ["name"] = item.Name,
                ["category"] = item.CategoryLabel,
                ["status"] = item.StatusLabel,
                ["planName"] = item.PlanName ?? "—",
                ["branchesCount"] = item.BranchesCount ?? 0,
                ["membersCount"] = item.MembersCount ?? 0,
                ["createdAt"] = item.CreatedAt
            });
        }
    }
}

public sealed class SubscriptionsReportExportProvider(ISender sender, IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "reports.subscriptions";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Reports.View, Permissions.Reports.ViewSubscriptions, Permissions.Reports.Export];
    public bool SupportsCompleteReport => true;
    public bool SupportsCharts => true;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) =>
    [
        new("tenantName", localizer.Get("Col.CompanyName"), "string"),
        new("planName", localizer.Get("Col.Plan"), "string"),
        new("billingCycle", localizer.Get("Col.BillingCycle"), "string"),
        new("status", localizer.Get("Col.Status"), "string"),
        new("cancelAtPeriodEnd", localizer.Get("Col.CancelAtPeriodEnd"), "boolean"),
        new("agreedPrice", localizer.Get("Col.AgreedPrice"), "currency"),
        new("startDate", localizer.Get("Col.StartDate"), "date"),
        new("endDate", localizer.Get("Col.EndDate"), "date"),
        new("cancellationReason", localizer.Get("Col.Reason"), "string", IsDefault: false, RequiredSensitivePermission: Permissions.Tenants.ViewSensitiveData)
    ];

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct)
    {
        if (context.Scope == ExportScope.CurrentPage) return Math.Clamp(context.Parameters.PageSize, 1, 100);
        return (await FetchTableAsync(context, 1, 1, ct)).TotalCount;
    }

    public async Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
    {
        var p = context.Parameters;
        var preset = ReportProviderParseHelper.ParsePreset(p.Preset);
        var status = ReportProviderParseHelper.ParseEnum<SubscriptionStatus>(p.Filters, "status");
        var cycle = ReportProviderParseHelper.ParseEnum<BillingCycle>(p.Filters, "billingCycle");
        var planId = ReportProviderParseHelper.ParseInt(p.Filters, "planId");
        var cancelAtEnd = ReportProviderParseHelper.ParseBool(p.Filters, "cancelAtPeriodEnd");

        var kpis = new List<ExportKpiItem>();
        var charts = new List<ExportChartSeriesData>();
        var dateLabel = preset.ToString();

        if (context.Scope == ExportScope.CompleteReport)
        {
            var rpt = await sender.Send(new GetSubscriptionsReportQuery(preset, p.StartDate, p.EndDate, p.Compare, status, cycle, planId, cancelAtEnd), ct);
            dateLabel = ReportProviderParseHelper.FormatDateRange(rpt.Period, localizer);
            kpis.AddRange(rpt.Kpis.Select(k => new ExportKpiItem(k.Label, k.DisplayValue ?? "—")));
            if (p.IncludeCharts)
            {
                charts.AddRange(rpt.Charts.Select(c => new ExportChartSeriesData(c.Title, c.ChartType, c.Points.Select(pt => (pt.Label, pt.Value, pt.SecondaryValue)).ToList(), c.PrimarySeriesLabel, c.SecondarySeriesLabel)));
            }
        }

        var page = context.Scope == ExportScope.CurrentPage ? Math.Max(1, p.PageNumber) : 1;
        var size = context.Scope == ExportScope.CurrentPage ? Math.Clamp(p.PageSize, 1, 100) : 100;
        var first = await FetchTableAsync(context, page, size, ct);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        AppendRows(rows, first.Items);
        onProgress?.Invoke(rows.Count, context.Scope == ExportScope.CurrentPage ? first.Items.Count : first.TotalCount);

        if (context.Scope != ExportScope.CurrentPage && first.TotalPages > 1)
        {
            for (var pg = 2; pg <= Math.Min(first.TotalPages, 200); pg++)
            {
                ct.ThrowIfCancellationRequested();
                var next = await FetchTableAsync(context, pg, size, ct);
                AppendRows(rows, next.Items);
                onProgress?.Invoke(rows.Count, first.TotalCount);
            }
        }

        return new ExportDatasetResult(localizer.Get("Reports.Subscriptions.Title"), localizer.Get("Reports.Subscriptions.Description"), dateLabel, kpis, charts, GetColumns(context), rows, first.TotalCount);
    }

    private Task<Taboor_Application.Common.Models.PagedResult<SubscriptionReportRowDto>> FetchTableAsync(ExportExecutionContext context, int page, int size, CancellationToken ct)
    {
        var p = context.Parameters;
        return sender.Send(new GetSubscriptionsReportTableQuery(
            ReportProviderParseHelper.ParsePreset(p.Preset),
            p.StartDate,
            p.EndDate,
            ReportProviderParseHelper.ParseEnum<SubscriptionStatus>(p.Filters, "status"),
            ReportProviderParseHelper.ParseEnum<BillingCycle>(p.Filters, "billingCycle"),
            ReportProviderParseHelper.ParseInt(p.Filters, "planId"),
            ReportProviderParseHelper.ParseBool(p.Filters, "cancelAtPeriodEnd"),
            p.Search,
            p.SortBy,
            p.SortDescending,
            page,
            size), ct);
    }

    private static void AppendRows(List<IReadOnlyDictionary<string, object?>> target, IReadOnlyList<SubscriptionReportRowDto> items)
    {
        foreach (var item in items)
        {
            target.Add(new Dictionary<string, object?>
            {
                ["tenantName"] = item.TenantName,
                ["planName"] = item.PlanName,
                ["billingCycle"] = item.BillingCycleLabel,
                ["status"] = item.StatusLabel,
                ["cancelAtPeriodEnd"] = item.CancelAtPeriodEnd,
                ["agreedPrice"] = item.AgreedPrice,
                ["startDate"] = item.StartDate,
                ["endDate"] = item.EndDate,
                ["cancellationReason"] = item.CancellationReason ?? "—"
            });
        }
    }
}

public sealed class PlansReportExportProvider(ISender sender, IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "reports.plans";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Reports.View, Permissions.Reports.ViewPlans, Permissions.Reports.Export];
    public bool SupportsCompleteReport => true;
    public bool SupportsCharts => true;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) =>
    [
        new("tenantName", localizer.Get("Col.CompanyName"), "string"),
        new("planName", localizer.Get("Col.Plan"), "string"),
        new("subscriptionStatus", localizer.Get("Col.Status"), "string"),
        new("approachingCount", localizer.Get("Col.ApproachingCount"), "number"),
        new("exceededCount", localizer.Get("Col.ExceededCount"), "number")
    ];

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct)
    {
        if (context.Scope == ExportScope.CurrentPage) return Math.Clamp(context.Parameters.PageSize, 1, 100);
        return (await sender.Send(new GetPlansReportUtilizationQuery(ReportProviderParseHelper.ParseInt(context.Parameters.Filters, "planId"), context.Parameters.Search, 80m, 1, 1), ct)).TotalCount;
    }

    public async Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
    {
        var p = context.Parameters;
        var preset = ReportProviderParseHelper.ParsePreset(p.Preset);
        var planId = ReportProviderParseHelper.ParseInt(p.Filters, "planId");
        var kpis = new List<ExportKpiItem>();
        var charts = new List<ExportChartSeriesData>();
        var dateLabel = preset.ToString();

        if (context.Scope == ExportScope.CompleteReport)
        {
            var rpt = await sender.Send(new GetPlansReportQuery(preset, p.StartDate, p.EndDate, p.Compare, planId), ct);
            dateLabel = ReportProviderParseHelper.FormatDateRange(rpt.Period, localizer);
            kpis.AddRange(rpt.Kpis.Select(k => new ExportKpiItem(k.Label, k.DisplayValue ?? "—")));
            if (p.IncludeCharts)
            {
                charts.AddRange(rpt.Charts.Select(c => new ExportChartSeriesData(c.Title, c.ChartType, c.Points.Select(pt => (pt.Label, pt.Value, pt.SecondaryValue)).ToList(), c.PrimarySeriesLabel, c.SecondarySeriesLabel)));
            }
        }

        var page = context.Scope == ExportScope.CurrentPage ? Math.Max(1, p.PageNumber) : 1;
        var size = context.Scope == ExportScope.CurrentPage ? Math.Clamp(p.PageSize, 1, 100) : 100;
        var first = await sender.Send(new GetPlansReportUtilizationQuery(planId, p.Search, 80m, page, size), ct);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        AppendRows(rows, first.Items);
        onProgress?.Invoke(rows.Count, context.Scope == ExportScope.CurrentPage ? first.Items.Count : first.TotalCount);

        if (context.Scope != ExportScope.CurrentPage && first.TotalPages > 1)
        {
            for (var pg = 2; pg <= Math.Min(first.TotalPages, 200); pg++)
            {
                ct.ThrowIfCancellationRequested();
                var next = await sender.Send(new GetPlansReportUtilizationQuery(planId, p.Search, 80m, pg, size), ct);
                AppendRows(rows, next.Items);
                onProgress?.Invoke(rows.Count, first.TotalCount);
            }
        }

        return new ExportDatasetResult(localizer.Get("Reports.Plans.Title"), localizer.Get("Reports.Plans.Description"), dateLabel, kpis, charts, GetColumns(context), rows, first.TotalCount);
    }

    private static void AppendRows(List<IReadOnlyDictionary<string, object?>> target, IReadOnlyList<TenantQuotaUtilizationRowDto> items)
    {
        foreach (var item in items)
        {
            target.Add(new Dictionary<string, object?>
            {
                ["tenantName"] = item.TenantName,
                ["planName"] = item.PlanName,
                ["subscriptionStatus"] = item.SubscriptionStatus,
                ["approachingCount"] = item.ApproachingCount,
                ["exceededCount"] = item.ExceededCount
            });
        }
    }
}

public sealed class UsersReportExportProvider(ISender sender, IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "reports.users";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Reports.View, Permissions.Reports.ViewUsers, Permissions.Reports.Export];
    public bool SupportsCompleteReport => true;
    public bool SupportsCharts => true;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) =>
    [
        new("fullName", localizer.Get("Col.Name"), "string"),
        new("email", localizer.Get("Col.Email"), "string", RequiredSensitivePermission: Permissions.Users.View),
        new("phone", localizer.Get("Col.Phone"), "string", IsDefault: false, RequiredSensitivePermission: Permissions.Users.View),
        new("status", localizer.Get("Col.Status"), "string"),
        new("roles", localizer.Get("Col.Roles"), "string"),
        new("tenantsCount", localizer.Get("Col.TenantsCount"), "number"),
        new("createdAt", localizer.Get("Col.CreatedAt"), "date"),
        new("lastLoginAt", localizer.Get("Col.LastLoginAt"), "date")
    ];

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct)
    {
        if (context.Scope == ExportScope.CurrentPage) return Math.Clamp(context.Parameters.PageSize, 1, 100);
        return (await FetchTableAsync(context, 1, 1, ct)).TotalCount;
    }

    public async Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
    {
        var p = context.Parameters;
        var preset = ReportProviderParseHelper.ParsePreset(p.Preset);
        p.Filters.TryGetValue("accountStatus", out var status);
        p.Filters.TryGetValue("roleName", out var role);

        var kpis = new List<ExportKpiItem>();
        var charts = new List<ExportChartSeriesData>();
        var dateLabel = preset.ToString();

        if (context.Scope == ExportScope.CompleteReport)
        {
            var rpt = await sender.Send(new GetUsersReportQuery(preset, p.StartDate, p.EndDate, p.Compare, status, role), ct);
            dateLabel = ReportProviderParseHelper.FormatDateRange(rpt.Period, localizer);
            kpis.AddRange(rpt.Kpis.Concat(rpt.EngagementKpis).Select(k => new ExportKpiItem(k.Label, k.DisplayValue ?? "—")));
            if (p.IncludeCharts)
            {
                charts.AddRange(rpt.Charts.Select(c => new ExportChartSeriesData(c.Title, c.ChartType, c.Points.Select(pt => (pt.Label, pt.Value, pt.SecondaryValue)).ToList(), c.PrimarySeriesLabel, c.SecondarySeriesLabel)));
            }
        }

        var page = context.Scope == ExportScope.CurrentPage ? Math.Max(1, p.PageNumber) : 1;
        var size = context.Scope == ExportScope.CurrentPage ? Math.Clamp(p.PageSize, 1, 100) : 100;
        var first = await FetchTableAsync(context, page, size, ct);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        AppendRows(rows, first.Items);
        onProgress?.Invoke(rows.Count, context.Scope == ExportScope.CurrentPage ? first.Items.Count : first.TotalCount);

        if (context.Scope != ExportScope.CurrentPage && first.TotalPages > 1)
        {
            for (var pg = 2; pg <= Math.Min(first.TotalPages, 200); pg++)
            {
                ct.ThrowIfCancellationRequested();
                var next = await FetchTableAsync(context, pg, size, ct);
                AppendRows(rows, next.Items);
                onProgress?.Invoke(rows.Count, first.TotalCount);
            }
        }

        return new ExportDatasetResult(localizer.Get("Reports.Users.Title"), localizer.Get("Reports.Users.Description"), dateLabel, kpis, charts, GetColumns(context), rows, first.TotalCount);
    }

    private Task<Taboor_Application.Common.Models.PagedResult<UserReportRowDto>> FetchTableAsync(ExportExecutionContext context, int page, int size, CancellationToken ct)
    {
        var p = context.Parameters;
        p.Filters.TryGetValue("accountStatus", out var status);
        p.Filters.TryGetValue("roleName", out var role);
        return sender.Send(new GetUsersReportTableQuery(ReportProviderParseHelper.ParsePreset(p.Preset), p.StartDate, p.EndDate, status, role, p.Search, page, size), ct);
    }

    private static void AppendRows(List<IReadOnlyDictionary<string, object?>> target, IReadOnlyList<UserReportRowDto> items)
    {
        foreach (var item in items)
        {
            target.Add(new Dictionary<string, object?>
            {
                ["fullName"] = item.FullName,
                ["email"] = item.Email ?? "—",
                ["phone"] = item.PhoneNumber ?? "—",
                ["status"] = item.AccountStatusLabel,
                ["roles"] = string.Join(", ", item.Roles),
                ["tenantsCount"] = item.TenantsCount,
                ["createdAt"] = item.CreatedAt,
                ["lastLoginAt"] = item.LastLoginAt
            });
        }
    }
}

public sealed class FeaturesReportExportProvider(ISender sender, IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "reports.features";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Reports.View, Permissions.Reports.ViewFeatures, Permissions.Reports.Export];
    public bool SupportsCompleteReport => true;
    public bool SupportsCharts => true;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) =>
    [
        new("featureKey", localizer.Get("Col.FeatureKey"), "string"),
        new("featureName", localizer.Get("Col.FeatureName"), "string"),
        new("category", localizer.Get("Col.Category"), "string"),
        new("lifecycle", localizer.Get("Col.Lifecycle"), "string"),
        new("globalStatus", localizer.Get("Col.GlobalStatus"), "string"),
        new("entitled", localizer.Get("Col.EntitledCompanies"), "number"),
        new("permitted", localizer.Get("Col.PermittedCompanies"), "number"),
        new("using", localizer.Get("Col.UsingCompanies"), "number"),
        new("entitledPercent", localizer.Get("Col.EntitledPercent"), "number"),
        new("tenantOverrides", localizer.Get("Col.TenantOverrides"), "number"),
        new("branchOverrides", localizer.Get("Col.BranchOverrides"), "number")
    ];

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct) =>
        (await sender.Send(new GetFeaturesReportTableQuery(ReportProviderParseHelper.ParsePreset(context.Parameters.Preset), context.Parameters.StartDate, context.Parameters.EndDate), ct)).TotalCount;

    public async Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
    {
        var p = context.Parameters;
        var preset = ReportProviderParseHelper.ParsePreset(p.Preset);
        p.Filters.TryGetValue("category", out var cat);
        var lifecycle = ReportProviderParseHelper.ParseEnum<FeatureLifecycleStatus>(p.Filters, "lifecycleStatus");
        var kpis = new List<ExportKpiItem>();
        var charts = new List<ExportChartSeriesData>();
        var dateLabel = preset.ToString();

        if (context.Scope == ExportScope.CompleteReport)
        {
            var rpt = await sender.Send(new GetFeaturesReportQuery(preset, p.StartDate, p.EndDate, p.Compare, cat, lifecycle), ct);
            dateLabel = ReportProviderParseHelper.FormatDateRange(rpt.Period, localizer);
            kpis.AddRange(rpt.Kpis.Select(k => new ExportKpiItem(k.Label, k.DisplayValue ?? "—")));
            if (p.IncludeCharts)
            {
                charts.AddRange(rpt.Charts.Select(c => new ExportChartSeriesData(c.Title, c.ChartType, c.Points.Select(pt => (pt.Label, pt.Value, pt.SecondaryValue)).ToList(), c.PrimarySeriesLabel, c.SecondarySeriesLabel)));
            }
        }

        var page = context.Scope == ExportScope.CurrentPage ? Math.Max(1, p.PageNumber) : 1;
        var size = context.Scope == ExportScope.CurrentPage ? Math.Clamp(p.PageSize, 1, 100) : 100;
        var table = await sender.Send(new GetFeaturesReportTableQuery(preset, p.StartDate, p.EndDate, cat, lifecycle, p.Search, page, size), ct);
        var rows = table.Items.Select(item => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["featureKey"] = item.FeatureKey,
            ["featureName"] = item.FeatureName,
            ["category"] = item.CategoryLabel,
            ["lifecycle"] = item.LifecycleLabel,
            ["globalStatus"] = item.GlobalStatusLabel,
            ["entitled"] = item.EntitledCompaniesCount,
            ["permitted"] = item.PermittedCompaniesCount,
            ["using"] = item.UsingCompaniesCount,
            ["entitledPercent"] = item.EntitledPercent ?? 0m,
            ["tenantOverrides"] = item.TenantOverridesCount,
            ["branchOverrides"] = item.BranchOverridesCount
        }).ToList();

        onProgress?.Invoke(rows.Count, table.TotalCount);
        return new ExportDatasetResult(localizer.Get("Reports.Features.Title"), localizer.Get("Reports.Features.Description"), dateLabel, kpis, charts, GetColumns(context), rows, table.TotalCount);
    }
}

public sealed class CommercialReportExportProvider(ISender sender, IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "reports.commercial";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Reports.View, Permissions.Reports.ViewCommercial, Permissions.Reports.Export];
    public bool SupportsCompleteReport => true;
    public bool SupportsCharts => true;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) =>
    [
        new("tenantName", localizer.Get("Col.CompanyName"), "string"),
        new("planName", localizer.Get("Col.Plan"), "string"),
        new("billingCycle", localizer.Get("Col.BillingCycle"), "string"),
        new("status", localizer.Get("Col.Status"), "string"),
        new("agreedPrice", localizer.Get("Col.AgreedPrice"), "currency"),
        new("monthlyEquivalent", localizer.Get("Col.MonthlyEquivalent"), "currency"),
        new("annualizedValue", localizer.Get("Col.AnnualizedValue"), "currency"),
        new("startDate", localizer.Get("Col.StartDate"), "date"),
        new("endDate", localizer.Get("Col.EndDate"), "date")
    ];

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct)
    {
        if (context.Scope == ExportScope.CurrentPage) return Math.Clamp(context.Parameters.PageSize, 1, 100);
        return (await FetchTableAsync(context, 1, 1, ct)).TotalCount;
    }

    public async Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
    {
        var p = context.Parameters;
        var preset = ReportProviderParseHelper.ParsePreset(p.Preset);
        var planId = ReportProviderParseHelper.ParseInt(p.Filters, "planId");
        var cycle = ReportProviderParseHelper.ParseEnum<BillingCycle>(p.Filters, "billingCycle");
        var kpis = new List<ExportKpiItem>();
        var charts = new List<ExportChartSeriesData>();
        var dateLabel = preset.ToString();

        if (context.Scope == ExportScope.CompleteReport)
        {
            var rpt = await sender.Send(new GetCommercialReportQuery(preset, p.StartDate, p.EndDate, p.Compare, planId, cycle), ct);
            dateLabel = ReportProviderParseHelper.FormatDateRange(rpt.Period, localizer);
            kpis.AddRange(rpt.Kpis.Select(k => new ExportKpiItem(k.Label, k.DisplayValue ?? "—")));
            if (p.IncludeCharts)
            {
                charts.AddRange(rpt.Charts.Select(c => new ExportChartSeriesData(c.Title, c.ChartType, c.Points.Select(pt => (pt.Label, pt.Value, pt.SecondaryValue)).ToList(), c.PrimarySeriesLabel, c.SecondarySeriesLabel)));
            }
        }

        var page = context.Scope == ExportScope.CurrentPage ? Math.Max(1, p.PageNumber) : 1;
        var size = context.Scope == ExportScope.CurrentPage ? Math.Clamp(p.PageSize, 1, 100) : 100;
        var first = await FetchTableAsync(context, page, size, ct);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        AppendRows(rows, first.Items);
        onProgress?.Invoke(rows.Count, context.Scope == ExportScope.CurrentPage ? first.Items.Count : first.TotalCount);

        if (context.Scope != ExportScope.CurrentPage && first.TotalPages > 1)
        {
            for (var pg = 2; pg <= Math.Min(first.TotalPages, 200); pg++)
            {
                ct.ThrowIfCancellationRequested();
                var next = await FetchTableAsync(context, pg, size, ct);
                AppendRows(rows, next.Items);
                onProgress?.Invoke(rows.Count, first.TotalCount);
            }
        }

        return new ExportDatasetResult(localizer.Get("Reports.Commercial.Title"), localizer.Get("Reports.Commercial.Description"), dateLabel, kpis, charts, GetColumns(context), rows, first.TotalCount);
    }

    private Task<Taboor_Application.Common.Models.PagedResult<CommercialReportRowDto>> FetchTableAsync(ExportExecutionContext context, int page, int size, CancellationToken ct)
    {
        var p = context.Parameters;
        return sender.Send(new GetCommercialReportTableQuery(
            ReportProviderParseHelper.ParsePreset(p.Preset),
            p.StartDate,
            p.EndDate,
            ReportProviderParseHelper.ParseInt(p.Filters, "planId"),
            ReportProviderParseHelper.ParseEnum<BillingCycle>(p.Filters, "billingCycle"),
            p.Search,
            page,
            size), ct);
    }

    private static void AppendRows(List<IReadOnlyDictionary<string, object?>> target, IReadOnlyList<CommercialReportRowDto> items)
    {
        foreach (var item in items)
        {
            target.Add(new Dictionary<string, object?>
            {
                ["tenantName"] = item.TenantName,
                ["planName"] = item.PlanName,
                ["billingCycle"] = item.BillingCycleLabel,
                ["status"] = item.StatusLabel,
                ["agreedPrice"] = item.AgreedPrice,
                ["monthlyEquivalent"] = item.MonthlyEquivalentEgp,
                ["annualizedValue"] = item.AnnualizedValueEgp,
                ["startDate"] = item.StartDate,
                ["endDate"] = item.EndDate
            });
        }
    }
}
