using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Exports.Common;
using Taboor_Application.Features.Features.Queries.GetFeatureOverrides;
using Taboor_Application.Features.Features.Queries.GetFeaturesRegistry;
using Taboor_Application.Features.History.DTOs;
using Taboor_Application.Features.History.Queries.GetHistory;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Plans.Queries.GetAllPlans;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Roles.Queries.GetPlatformRoles;
using Taboor_Application.Features.Subscriptions.Queries.GetSubscriptions;
using Taboor_Application.Features.Tenants.Queries.GetAllTenants;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Application.Features.Users.Queries.GetPlatformUsers;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Exports.Providers;

public sealed class RolesModuleExportProvider(ISender sender, IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "roles";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Roles.View, Permissions.Roles.Export];
    public bool SupportsCompleteReport => false;
    public bool SupportsCharts => false;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) =>
    [
        new("name", localizer.Get("Col.Name"), "string"),
        new("description", localizer.Get("Col.Description"), "string"),
        new("status", localizer.Get("Col.Status"), "string"),
        new("isSystemRole", localizer.Get("Col.IsSystemRole"), "boolean"),
        new("permissionsCount", localizer.Get("Col.PermissionsCount"), "number"),
        new("assignedUsersCount", localizer.Get("Col.AssignedUsersCount"), "number"),
        new("createdAt", localizer.Get("Col.CreatedAt"), "date")
    ];

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct) =>
        (await sender.Send(new GetPlatformRolesQuery(1, 1, context.Parameters.Search, ReportProviderParseHelper.ParseBool(context.Parameters.Filters, "isActive")), ct)).TotalCount;

    public async Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
    {
        var page = context.Scope == ExportScope.CurrentPage ? Math.Max(1, context.Parameters.PageNumber) : 1;
        var size = context.Scope == ExportScope.CurrentPage ? Math.Clamp(context.Parameters.PageSize, 1, 100) : 100;
        var res = await sender.Send(new GetPlatformRolesQuery(page, size, context.Parameters.Search, ReportProviderParseHelper.ParseBool(context.Parameters.Filters, "isActive"), null, context.Parameters.SortBy, context.Parameters.SortDescending), ct);

        var mapped = res.Items.Select(r => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["name"] = r.Name,
            ["description"] = r.Description ?? "—",
            ["status"] = r.IsActive ? localizer.Get("Status.Active") : localizer.Get("Status.Inactive"),
            ["isSystemRole"] = r.IsSystemRole,
            ["permissionsCount"] = r.PermissionsCount,
            ["assignedUsersCount"] = r.AssignedUsersCount,
            ["createdAt"] = r.CreatedAt
        }).ToList();

        onProgress?.Invoke(mapped.Count, res.TotalCount);
        return new ExportDatasetResult(localizer.Get("Col.Roles"), localizer.Get("BrandName"), localizer.Get("AllTime"), [], [], GetColumns(context), mapped, res.TotalCount);
    }
}

public sealed class UsersModuleExportProvider(ISender sender, IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "users";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Users.View, Permissions.Users.Export];
    public bool SupportsCompleteReport => false;
    public bool SupportsCharts => false;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) =>
    [
        new("fullName", localizer.Get("Col.Name"), "string"),
        new("email", localizer.Get("Col.Email"), "string"),
        new("phoneNumber", localizer.Get("Col.Phone"), "string"),
        new("status", localizer.Get("Col.Status"), "string"),
        new("roles", localizer.Get("Col.Roles"), "string"),
        new("tenantsCount", localizer.Get("Col.TenantsCount"), "number"),
        new("createdAt", localizer.Get("Col.CreatedAt"), "date"),
        new("lastLoginAt", localizer.Get("Col.LastLoginAt"), "date")
    ];

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct) =>
        context.Scope == ExportScope.CurrentPage ? Math.Clamp(context.Parameters.PageSize, 1, 100) : (await FetchAsync(context, 1, 1, ct)).TotalCount;

    public async Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
    {
        var page = context.Scope == ExportScope.CurrentPage ? Math.Max(1, context.Parameters.PageNumber) : 1;
        var size = context.Scope == ExportScope.CurrentPage ? Math.Clamp(context.Parameters.PageSize, 1, 100) : 100;
        var first = await FetchAsync(context, page, size, ct);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        Append(rows, first.Items);
        onProgress?.Invoke(rows.Count, context.Scope == ExportScope.CurrentPage ? first.Items.Count : first.TotalCount);

        if (context.Scope != ExportScope.CurrentPage && first.TotalPages > 1)
        {
            for (var pg = 2; pg <= Math.Min(first.TotalPages, 200); pg++)
            {
                ct.ThrowIfCancellationRequested();
                var next = await FetchAsync(context, pg, size, ct);
                Append(rows, next.Items);
                onProgress?.Invoke(rows.Count, first.TotalCount);
            }
        }

        return new ExportDatasetResult(localizer.Get("Reports.Users.Title"), localizer.Get("BrandName"), localizer.Get("AllTime"), [], [], GetColumns(context), rows, first.TotalCount);
    }

    private Task<Taboor_Application.Common.Models.PagedResult<UserListItemDto>> FetchAsync(ExportExecutionContext context, int page, int size, CancellationToken ct)
    {
        var p = context.Parameters;
        var status = ReportProviderParseHelper.ParseEnum<Taboor_Application.Features.Users.DTOs.UserAccountStatus>(p.Filters, "status");
        p.Filters.TryGetValue("role", out var role);
        var roleIds = string.IsNullOrWhiteSpace(role) ? null : new[] { role };
        var deletedOnly = ReportProviderParseHelper.ParseBool(p.Filters, "deletedOnly") ?? false;
        return sender.Send(new GetPlatformUsersQuery(page, size, p.Search, status, roleIds, null, deletedOnly, p.SortBy ?? "createdAt", p.SortDescending), ct);
    }

    private void Append(List<IReadOnlyDictionary<string, object?>> target, IReadOnlyList<UserListItemDto> items)
    {
        foreach (var u in items)
        {
            target.Add(new Dictionary<string, object?>
            {
                ["fullName"] = u.FullName,
                ["email"] = u.Email ?? "—",
                ["phoneNumber"] = u.PhoneNumber ?? "—",
                ["status"] = u.Status.ToString(),
                ["roles"] = string.Join(", ", u.Roles.Select(r => r.Name)),
                ["tenantsCount"] = u.MembershipsCount,
                ["createdAt"] = u.CreatedAt,
                ["lastLoginAt"] = u.LastLoginAt
            });
        }
    }
}

public sealed class PlansModuleExportProvider(ISender sender, IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "plans";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Plans.View, Permissions.Plans.Export];
    public bool SupportsCompleteReport => false;
    public bool SupportsCharts => false;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) =>
    [
        new("name", localizer.Get("Col.Name"), "string"),
        new("description", localizer.Get("Col.Description"), "string"),
        new("status", localizer.Get("Col.Status"), "string"),
        new("monthlyPrice", localizer.Get("Col.MonthlyPrice"), "currency"),
        new("yearlyPrice", localizer.Get("Col.YearlyPrice"), "currency"),
        new("subscribersCount", localizer.Get("Col.SubscribersCount"), "number", RequiredSensitivePermission: Permissions.Plans.ViewSubscribers),
        new("createdAt", localizer.Get("Col.CreatedAt"), "date")
    ];

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct) =>
        (await sender.Send(new GetAllPlansQuery(
            OnlyActive: ReportProviderParseHelper.ParseBool(context.Parameters.Filters, "onlyActivated") ?? false,
            PageNumber: 1,
            PageSize: 1,
            Search: context.Parameters.Search), ct)).TotalCount;

    public async Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
    {
        var page = context.Scope == ExportScope.CurrentPage ? Math.Max(1, context.Parameters.PageNumber) : 1;
        var size = context.Scope == ExportScope.CurrentPage ? Math.Clamp(context.Parameters.PageSize, 1, 100) : 100;
        var res = await sender.Send(new GetAllPlansQuery(
            OnlyActive: ReportProviderParseHelper.ParseBool(context.Parameters.Filters, "onlyActivated") ?? false,
            PageNumber: page,
            PageSize: size,
            Search: context.Parameters.Search,
            SortBy: context.Parameters.SortBy ?? "createdAt",
            SortDescending: context.Parameters.SortDescending), ct);

        var mapped = res.Items.Select(p =>
        {
            var monthly = p.Prices.FirstOrDefault(pr => pr.BillingCycle == BillingCycle.Monthly)?.Amount;
            var yearly = p.Prices.FirstOrDefault(pr => pr.BillingCycle == BillingCycle.Yearly)?.Amount;
            return (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
            {
                ["name"] = p.Name,
                ["description"] = p.Description ?? "—",
                ["status"] = p.IsActive ? localizer.Get("Status.Active") : localizer.Get("Status.Inactive"),
                ["monthlyPrice"] = monthly,
                ["yearlyPrice"] = yearly,
                ["subscribersCount"] = p.ActiveSubscribersCount,
                ["createdAt"] = p.CreatedAt
            };
        }).ToList();

        onProgress?.Invoke(mapped.Count, res.TotalCount);
        return new ExportDatasetResult(localizer.Get("Reports.Plans.Title"), localizer.Get("BrandName"), localizer.Get("AllTime"), [], [], GetColumns(context), mapped, res.TotalCount);
    }
}

public sealed class TenantsModuleExportProvider(ISender sender, IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "tenants";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Tenants.View, Permissions.Tenants.Export];
    public bool SupportsCompleteReport => false;
    public bool SupportsCharts => false;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) =>
    [
        new("name", localizer.Get("Col.CompanyName"), "string"),
        new("category", localizer.Get("Col.Category"), "string"),
        new("status", localizer.Get("Col.Status"), "string"),
        new("email", localizer.Get("Col.Email"), "string", RequiredSensitivePermission: Permissions.Tenants.ViewSensitiveData),
        new("phone", localizer.Get("Col.Phone"), "string", RequiredSensitivePermission: Permissions.Tenants.ViewSensitiveData),
        new("planName", localizer.Get("Col.Plan"), "string"),
        new("branchesCount", localizer.Get("Col.BranchesCount"), "number", RequiredSensitivePermission: Permissions.Tenants.ViewUsage),
        new("membersCount", localizer.Get("Col.MembersCount"), "number", RequiredSensitivePermission: Permissions.Tenants.ViewUsage),
        new("createdAt", localizer.Get("Col.CreatedAt"), "date")
    ];

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct) =>
        context.Scope == ExportScope.CurrentPage ? Math.Clamp(context.Parameters.PageSize, 1, 100) : (await FetchAsync(context, 1, 1, ct)).TotalCount;

    public async Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
    {
        var page = context.Scope == ExportScope.CurrentPage ? Math.Max(1, context.Parameters.PageNumber) : 1;
        var size = context.Scope == ExportScope.CurrentPage ? Math.Clamp(context.Parameters.PageSize, 1, 100) : 100;
        var first = await FetchAsync(context, page, size, ct);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        Append(rows, first.Items);
        onProgress?.Invoke(rows.Count, context.Scope == ExportScope.CurrentPage ? first.Items.Count : first.TotalCount);

        if (context.Scope != ExportScope.CurrentPage && first.TotalPages > 1)
        {
            for (var pg = 2; pg <= Math.Min(first.TotalPages, 200); pg++)
            {
                ct.ThrowIfCancellationRequested();
                var next = await FetchAsync(context, pg, size, ct);
                Append(rows, next.Items);
                onProgress?.Invoke(rows.Count, first.TotalCount);
            }
        }

        return new ExportDatasetResult(localizer.Get("Reports.Tenants.Title"), localizer.Get("BrandName"), localizer.Get("AllTime"), [], [], GetColumns(context), rows, first.TotalCount);
    }

    private Task<Taboor_Application.Common.Models.PagedResult<Taboor_Application.Features.Tenants.DTOs.TenantListItemDto>> FetchAsync(ExportExecutionContext context, int page, int size, CancellationToken ct)
    {
        var p = context.Parameters;
        return sender.Send(new GetAllTenantsQuery(
            page, size, p.Search,
            ReportProviderParseHelper.ParseEnum<TenantStatus>(p.Filters, "status"),
            ReportProviderParseHelper.ParseEnum<SubscriptionStatus>(p.Filters, "subStatus"),
            ReportProviderParseHelper.ParseBool(p.Filters, "noSubscription") ?? false,
            ReportProviderParseHelper.ParseInt(p.Filters, "planId"),
            ReportProviderParseHelper.ParseEnum<BusinessCategory>(p.Filters, "category"),
            ReportProviderParseHelper.ParseEnum<TenantCreationSource>(p.Filters, "creationSource"),
            ReportProviderParseHelper.ParseBool(p.Filters, "deletedOnly") ?? false,
            p.SortBy, p.SortDescending), ct);
    }

    private void Append(List<IReadOnlyDictionary<string, object?>> target, IReadOnlyList<Taboor_Application.Features.Tenants.DTOs.TenantListItemDto> items)
    {
        foreach (var t in items)
        {
            target.Add(new Dictionary<string, object?>
            {
                ["name"] = t.Name,
                ["category"] = localizer.Get($"Category.{t.Category}"),
                ["status"] = localizer.Get($"Status.{t.Status}"),
                ["email"] = t.ContactEmail ?? "—",
                ["phone"] = t.ContactPhone ?? "—",
                ["planName"] = t.PlanName ?? "—",
                ["branchesCount"] = t.BranchesCount,
                ["membersCount"] = t.MembersCount,
                ["createdAt"] = t.CreatedAt
            });
        }
    }
}

public sealed class SubscriptionsModuleExportProvider(ISender sender, IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "subscriptions";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Subscriptions.View, Permissions.Subscriptions.Export];
    public bool SupportsCompleteReport => false;
    public bool SupportsCharts => false;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) =>
    [
        new("tenantName", localizer.Get("Col.CompanyName"), "string"),
        new("planName", localizer.Get("Col.Plan"), "string"),
        new("billingCycle", localizer.Get("Col.BillingCycle"), "string"),
        new("status", localizer.Get("Col.Status"), "string"),
        new("agreedPrice", localizer.Get("Col.AgreedPrice"), "currency"),
        new("startDate", localizer.Get("Col.StartDate"), "date"),
        new("endDate", localizer.Get("Col.EndDate"), "date")
    ];

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct) =>
        context.Scope == ExportScope.CurrentPage ? Math.Clamp(context.Parameters.PageSize, 1, 100) : (await FetchAsync(context, 1, 1, ct)).TotalCount;

    public async Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
    {
        var page = context.Scope == ExportScope.CurrentPage ? Math.Max(1, context.Parameters.PageNumber) : 1;
        var size = context.Scope == ExportScope.CurrentPage ? Math.Clamp(context.Parameters.PageSize, 1, 100) : 100;
        var first = await FetchAsync(context, page, size, ct);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        Append(rows, first.Items);
        onProgress?.Invoke(rows.Count, context.Scope == ExportScope.CurrentPage ? first.Items.Count : first.TotalCount);

        if (context.Scope != ExportScope.CurrentPage && first.TotalPages > 1)
        {
            for (var pg = 2; pg <= Math.Min(first.TotalPages, 200); pg++)
            {
                ct.ThrowIfCancellationRequested();
                var next = await FetchAsync(context, pg, size, ct);
                Append(rows, next.Items);
                onProgress?.Invoke(rows.Count, first.TotalCount);
            }
        }

        return new ExportDatasetResult(localizer.Get("Reports.Subscriptions.Title"), localizer.Get("BrandName"), localizer.Get("AllTime"), [], [], GetColumns(context), rows, first.TotalCount);
    }

    private Task<Taboor_Application.Common.Models.PagedResult<Taboor_Application.Features.Subscriptions.DTOs.PlatformSubscriptionListItemDto>> FetchAsync(ExportExecutionContext context, int page, int size, CancellationToken ct)
    {
        var p = context.Parameters;
        return sender.Send(new GetSubscriptionsQuery(
            p.Search,
            ReportProviderParseHelper.ParseEnum<SubscriptionStatus>(p.Filters, "status"),
            ReportProviderParseHelper.ParseInt(p.Filters, "planId"),
            ReportProviderParseHelper.ParseEnum<BillingCycle>(p.Filters, "billingCycle"),
            null,
            ReportProviderParseHelper.ParseBool(p.Filters, "scheduledCancellation"),
            ReportProviderParseHelper.ParseBool(p.Filters, "expiringSoon"),
            null, null, null, null,
            p.SortBy, p.SortDescending ? "desc" : "asc",
            page, size), ct);
    }

    private void Append(List<IReadOnlyDictionary<string, object?>> target, IReadOnlyList<Taboor_Application.Features.Subscriptions.DTOs.PlatformSubscriptionListItemDto> items)
    {
        foreach (var s in items)
        {
            target.Add(new Dictionary<string, object?>
            {
                ["tenantName"] = s.TenantName,
                ["planName"] = s.PlanName,
                ["billingCycle"] = localizer.Get($"Cycle.{s.BillingCycle}"),
                ["status"] = localizer.Get($"Status.{s.Status}"),
                ["agreedPrice"] = s.AgreedPrice,
                ["startDate"] = s.StartDate,
                ["endDate"] = s.EndDate
            });
        }
    }
}

public sealed class HistoryModuleExportProvider(
    IApplicationDbContext db,
    IHistoryLocalizer historyLocalizer,
    IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "history";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.History.View, Permissions.History.Export];
    public bool SupportsCompleteReport => false;
    public bool SupportsCharts => false;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) =>
    [
        new("eventTitle", localizer.Get("Col.EventTitle"), "string"),
        new("moduleLabel", localizer.Get("Col.Module"), "string"),
        new("actionLabel", localizer.Get("Col.Action"), "string"),
        new("actor", localizer.Get("Col.Actor"), "string"),
        new("resource", localizer.Get("Col.Resource"), "string"),
        new("scope", localizer.Get("Col.Scope"), "string"),
        new("createdAt", localizer.Get("Col.CreatedAt"), "date")
    ];

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct)
    {
        var query = BuildQuery(context);
        return context.Scope == ExportScope.CurrentPage
            ? Math.Clamp(context.Parameters.PageSize, 1, 100)
            : await query.CountAsync(ct);
    }

    public async Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
    {
        var query = BuildQuery(context);
        var totalCount = await query.CountAsync(ct);
        var page = context.Scope == ExportScope.CurrentPage ? Math.Max(1, context.Parameters.PageNumber) : 1;
        var size = context.Scope == ExportScope.CurrentPage ? Math.Clamp(context.Parameters.PageSize, 1, 100) : Math.Min(20000, Math.Max(1, totalCount));

        var ordered = (context.Parameters.SortBy?.ToLowerInvariant(), context.Parameters.SortDescending) switch
        {
            ("actor", false) => query.OrderBy(a => a.ActorNameSnapshot).ThenByDescending(a => a.CreatedAt),
            ("actor", true) => query.OrderByDescending(a => a.ActorNameSnapshot).ThenByDescending(a => a.CreatedAt),
            ("module", false) => query.OrderBy(a => a.ModuleKey).ThenByDescending(a => a.CreatedAt),
            ("module", true) => query.OrderByDescending(a => a.ModuleKey).ThenByDescending(a => a.CreatedAt),
            ("action", false) => query.OrderBy(a => a.ActionKey).ThenByDescending(a => a.CreatedAt),
            ("action", true) => query.OrderByDescending(a => a.ActionKey).ThenByDescending(a => a.CreatedAt),
            (_, false) => query.OrderBy(a => a.CreatedAt),
            _ => query.OrderByDescending(a => a.CreatedAt)
        };

        var items = await ordered
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(ct);

        var rows = new List<IReadOnlyDictionary<string, object?>>(items.Count);
        foreach (var h in items)
        {
            rows.Add(new Dictionary<string, object?>
            {
                ["eventTitle"] = historyLocalizer.GetEventTitle(h.EventKey),
                ["moduleLabel"] = historyLocalizer.GetModuleLabel(h.ModuleKey),
                ["actionLabel"] = historyLocalizer.GetActionLabel(h.ActionKey),
                ["actor"] = h.ActorNameSnapshot ?? historyLocalizer.GetSystemActorLabel(),
                ["resource"] = h.ResourceNameSnapshot ?? h.EntityId,
                ["scope"] = h.Scope.ToString(),
                ["createdAt"] = h.CreatedAt
            });
        }

        onProgress?.Invoke(rows.Count, totalCount);
        return new ExportDatasetResult(localizer.Get("Col.EventTitle"), localizer.Get("BrandName"), localizer.Get("AllTime"), [], [], GetColumns(context), rows, totalCount);
    }

    private IQueryable<AuditLog> BuildQuery(ExportExecutionContext context)
    {
        var p = context.Parameters;
        p.Filters.TryGetValue("moduleKey", out var mod);
        p.Filters.TryGetValue("actionKey", out var act);
        p.Filters.TryGetValue("actorUserId", out var actor);

        var allowed = context.IsPlatformAdmin
            ? Taboor_Application.Features.History.Registry.HistoryModuleKeys.PlatformModules
            : context.EffectivePermissions
                .Where(k => k.EndsWith(".View", StringComparison.OrdinalIgnoreCase))
                .ToArray();

        var query = db.AuditLogs.AsNoTracking().Where(a => a.Scope == HistoryScope.Platform);
        if (!context.IsPlatformAdmin)
        {
            var allowedModules = Taboor_Application.Features.History.Common.HistoryAuthorizationHelper
                .GetAllowedModules(context.EffectivePermissions);
            query = query.Where(a => allowedModules.Contains(a.ModuleKey));
        }

        if (!string.IsNullOrWhiteSpace(mod)) query = query.Where(a => a.ModuleKey == mod);
        if (!string.IsNullOrWhiteSpace(act)) query = query.Where(a => a.ActionKey == act);
        if (!string.IsNullOrWhiteSpace(actor)) query = query.Where(a => a.ActorUserId == actor);
        if (!string.IsNullOrWhiteSpace(p.Search))
        {
            var s = p.Search.Trim();
            query = query.Where(a =>
                (a.ActorNameSnapshot != null && a.ActorNameSnapshot.Contains(s)) ||
                (a.ResourceNameSnapshot != null && a.ResourceNameSnapshot.Contains(s)) ||
                a.EventKey.Contains(s));
        }

        return query;
    }
}

public sealed class FeaturesModuleExportProvider(ISender sender, IReportLocalizer localizer) : IExportDatasetProvider
{
    public string ModuleKey => "features";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Features.View, Permissions.Features.Export];
    public bool SupportsCompleteReport => false;
    public bool SupportsCharts => false;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context)
    {
        var tab = context.Parameters.SubTab?.ToLowerInvariant();
        if (tab is "tenants" or "branches")
        {
            var cols = new List<ExportColumnDefinition>
            {
                new("tenantName", localizer.Get("Col.CompanyName"), "string")
            };
            if (tab == "branches") cols.Add(new("branchName", localizer.Get("Col.BranchName"), "string"));
            cols.AddRange([
                new("featureName", localizer.Get("Col.FeatureName"), "string"),
                new("state", localizer.Get("Col.OverrideState"), "string"),
                new("effectiveAccess", localizer.Get("Col.EffectiveAccess"), "string"),
                new("expiresAt", localizer.Get("Col.ExpiresAt"), "date"),
                new("reason", localizer.Get("Col.Reason"), "string")
            ]);
            return cols;
        }

        return
        [
            new("key", localizer.Get("Col.FeatureKey"), "string"),
            new("name", localizer.Get("Col.FeatureName"), "string"),
            new("category", localizer.Get("Col.Category"), "string"),
            new("lifecycle", localizer.Get("Col.Lifecycle"), "string"),
            new("globalStatus", localizer.Get("Col.GlobalStatus"), "string")
        ];
    }

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct)
    {
        var tab = context.Parameters.SubTab?.ToLowerInvariant();
        if (tab is "tenants" or "branches")
        {
            var scope = tab == "branches" ? FeatureOverrideScope.Branch : FeatureOverrideScope.Tenant;
            var res = await sender.Send(new GetFeatureOverridesQuery(scope, null, null, null, null, true, context.Parameters.Search, 1, 1), ct);
            return res.TotalCount;
        }
        return (await sender.Send(new GetFeaturesRegistryQuery(context.Parameters.Search, null, null, null), ct)).Count;
    }

    public async Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
    {
        var tab = context.Parameters.SubTab?.ToLowerInvariant();
        if (tab is "tenants" or "branches")
        {
            var scope = tab == "branches" ? FeatureOverrideScope.Branch : FeatureOverrideScope.Tenant;
            var page = context.Scope == ExportScope.CurrentPage ? Math.Max(1, context.Parameters.PageNumber) : 1;
            var size = context.Scope == ExportScope.CurrentPage ? Math.Clamp(context.Parameters.PageSize, 1, 100) : 100;
            var activeOnly = ReportProviderParseHelper.ParseBool(context.Parameters.Filters, "activeOnly") ?? true;
            var stateFilter = ReportProviderParseHelper.ParseEnum<FeatureOverrideState>(context.Parameters.Filters, "state");
            var first = await sender.Send(new GetFeatureOverridesQuery(scope, null, null, null, stateFilter, activeOnly, context.Parameters.Search, page, size), ct);
            var rows = first.Items.Select(o => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
            {
                ["tenantName"] = o.TenantName,
                ["branchName"] = o.BranchName ?? "—",
                ["featureName"] = o.FeatureName,
                ["state"] = o.State.ToString(),
                ["effectiveAccess"] = o.EffectiveReasonMessage,
                ["expiresAt"] = o.ExpiresAt,
                ["reason"] = o.Reason
            }).ToList();
            onProgress?.Invoke(rows.Count, first.TotalCount);
            return new ExportDatasetResult(localizer.Get("Reports.Features.Title"), localizer.Get("BrandName"), localizer.Get("AllTime"), [], [], GetColumns(context), rows, first.TotalCount);
        }

        var all = await sender.Send(new GetFeaturesRegistryQuery(context.Parameters.Search, null, null, null), ct);
        var paged = context.Scope == ExportScope.CurrentPage
            ? all.Skip((Math.Max(1, context.Parameters.PageNumber) - 1) * Math.Clamp(context.Parameters.PageSize, 1, 100)).Take(Math.Clamp(context.Parameters.PageSize, 1, 100)).ToList()
            : all.ToList();

        var mapped = paged.Select(f => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["key"] = f.Key,
            ["name"] = f.Name,
            ["category"] = f.CategoryLabel,
            ["lifecycle"] = localizer.Get($"Lifecycle.{f.LifecycleStatus}"),
            ["globalStatus"] = f.GlobalRestrictionMode.ToString()
        }).ToList();
        onProgress?.Invoke(mapped.Count, all.Count);
        return new ExportDatasetResult(localizer.Get("Reports.Features.Title"), localizer.Get("BrandName"), localizer.Get("AllTime"), [], [], GetColumns(context), mapped, all.Count);
    }
}
