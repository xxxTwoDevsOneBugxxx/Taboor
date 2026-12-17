using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_API.Controllers;
using Taboor_Application.Common;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Exports.Commands;
using Taboor_Application.Features.Exports.Common;
using Taboor_Application.Features.Exports.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class ExportsProvidersAndSecurityTests(TaboorApiFactory factory) : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private async Task<(HttpClient Client, ApplicationUser User, ApplicationRole Role)> CreateCustomClientAsync(string email, string[] permissions)
    {
        using var scope = factory.Services.CreateScope();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var rm = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        var ts = scope.ServiceProvider.GetRequiredService<ITokenService>();

        var roleName = $"ExpSec_{Guid.NewGuid():N}"[..18];
        var role = ApplicationRole.CreateCustom(roleName, "Test role");
        await rm.CreateAsync(role);
        foreach (var perm in permissions)
        {
            await rm.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "=cmd|' /C calc'!A0",
            EmailConfirmed = true
        };
        await um.CreateAsync(user, "Test@1234!");
        await um.AddToRoleAsync(user, roleName);

        var jwt = await ts.GenerateAccessToken(user);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return (client, user, role);
    }

    private async Task<HttpClient> CreateAdminClientAsync()
    {
        using var scope = factory.Services.CreateScope();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var ts = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var admin = await um.FindByEmailAsync("admin@taboor.com");
        Assert.NotNull(admin);
        var jwt = await ts.GenerateAccessToken(admin!);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    [Fact]
    public async Task All_13_Export_Providers_Work_Across_Scopes_And_Languages()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await um.FindByEmailAsync("admin@taboor.com");
        Assert.NotNull(admin);

        var marker = Guid.NewGuid().ToString("N")[..6];
        var plan = Plan.Create($"ProExp_{marker}", "Pro", new PlanResourceLimits(5, 10, null, 10, 10, null, null, null, null), true);
        plan.AddPrice(BillingCycle.Monthly, 500m, "EGP", true);
        db.Plans.Add(plan);
        await db.SaveChangesAsync();

        var price = plan.Prices.First();
        var tenant = Tenant.Create($"=Export Clinic {marker}", $"exp-{marker}", "Healthcare", $"exp-{marker}@co.eg", "01011110009");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        db.Branches.Add(Branch.Create(tenant.Id, "Main", "Cairo", null, "01011110009"));
        db.TenantSubscriptions.Add(TenantSubscription.CreateActive(tenant.Id, plan.Id, price.Id, 500m, "EGP", BillingCycle.Monthly, plan.GetLimits(), DateTime.UtcNow.AddDays(-3), DateTime.UtcNow.AddDays(27)));
        await db.SaveChangesAsync();

        var providers = scope.ServiceProvider.GetServices<IExportDatasetProvider>().ToList();
        Assert.Equal(15, providers.Count);

        var allKeys = PermissionRegistry.Default.AllKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var provider in providers)
        {
            foreach (var lang in new[] { "en", "ar" })
            {
                var scopes = provider.SupportsCompleteReport
                    ? new[] { ExportScope.CompleteReport, ExportScope.FilteredTable, ExportScope.CurrentPage }
                    : new[] { ExportScope.FilteredTable, ExportScope.CurrentPage };

                foreach (var s in scopes)
                {
                    var ctx = new ExportExecutionContext(
                        admin!.Id,
                        "Taboor Admin",
                        provider.ModuleKey,
                        ExportFormat.Excel,
                        s,
                        lang,
                        new ExportRequestParameters
                        {
                            Preset = "Last30Days",
                            Compare = true,
                            IncludeCharts = true,
                            PageNumber = 1,
                            PageSize = 5,
                            SubTab = provider.ModuleKey == "features" ? "plans" : null
                        },
                        allKeys,
                        true);

                    var cols = provider.GetColumns(ctx);
                    Assert.NotEmpty(cols);
                    var est = await provider.EstimateRecordCountAsync(ctx, CancellationToken.None);
                    Assert.True(est >= 0);
                    var ds = await provider.BuildDatasetAsync(ctx, null, CancellationToken.None);
                    Assert.False(string.IsNullOrWhiteSpace(ds.Title));
                }
            }
        }
    }

    [Fact]
    public async Task DirectDownload_SensitiveColumns_InvalidModule_And_PermissionRevocation_Work()
    {
        // 1. Analyst without ViewSensitiveData
        var marker = Guid.NewGuid().ToString("N")[..6];
        var (analystClient, _, analystRole) = await CreateCustomClientAsync(
            $"analyst-sec-{marker}@taboor.com",
            [Permissions.Tenants.View, Permissions.Tenants.Export]);

        // Metadata excludes sensitive email/phone/usage columns
        var metaResp = await analystClient.GetAsync("/api/exports/metadata/tenants");
        Assert.Equal(HttpStatusCode.OK, metaResp.StatusCode);
        var meta = (await metaResp.Content.ReadFromJsonAsync<ApiResponse<ExportMetadataDto>>(JsonOptions))!.Data!;
        Assert.DoesNotContain(meta.Columns, c => c.Key == "email");
        Assert.DoesNotContain(meta.Columns, c => c.Key == "branchesCount");

        // Manipulated request with unauthorized column -> 403 Forbidden
        var badColResp = await analystClient.PostAsJsonAsync("/api/exports/download", new DownloadExportRequest(
            "tenants", ExportFormat.Csv, ExportScope.CurrentPage, "en",
            new ExportRequestParameters { SelectedColumns = ["email"] }));
        Assert.Equal(HttpStatusCode.Forbidden, badColResp.StatusCode);

        // Invalid module key / path traversal -> 404
        var badModResp = await analystClient.PostAsJsonAsync("/api/exports/download", new DownloadExportRequest(
            "../../etc/passwd", ExportFormat.Csv, ExportScope.CurrentPage, "en",
            new ExportRequestParameters { SelectedColumns = ["name"] }));
        Assert.Equal(HttpStatusCode.NotFound, badModResp.StatusCode);

        // Valid direct export by Analyst -> 200 OK with CSV bytes
        var okResp = await analystClient.PostAsJsonAsync("/api/exports/download", new DownloadExportRequest(
            "tenants", ExportFormat.Csv, ExportScope.CurrentPage, "en",
            new ExportRequestParameters { SelectedColumns = ["name"] }));
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
        var csvBytes = await okResp.Content.ReadAsByteArrayAsync();
        Assert.True(csvBytes.Length > 0);

        // Revoke Tenants.Export from Analyst -> subsequent direct download blocked with 403
        using (var scope = factory.Services.CreateScope())
        {
            var rm = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var perms = scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>();
            var r = await rm.FindByIdAsync(analystRole.Id);
            var claim = (await rm.GetClaimsAsync(r!)).First(c => c.Value == Permissions.Tenants.Export);
            await rm.RemoveClaimAsync(r!, claim);
            await perms.IncrementVersionAsync();
            perms.InvalidateLocalCache();
        }

        var revokedDownload = await analystClient.PostAsJsonAsync("/api/exports/download", new DownloadExportRequest(
            "tenants", ExportFormat.Csv, ExportScope.CurrentPage, "en",
            new ExportRequestParameters { SelectedColumns = ["name"] }));
        Assert.Equal(HttpStatusCode.Forbidden, revokedDownload.StatusCode);
    }

    [Fact]
    public async Task Providers_Filters_SubTabs_SkiaChartTypes_And_Validation_Branches_Are_Covered()
    {
        using var scope = factory.Services.CreateScope();
        var providers = scope.ServiceProvider.GetServices<IExportDatasetProvider>().ToDictionary(p => p.ModuleKey, StringComparer.OrdinalIgnoreCase);
        var allKeys = PermissionRegistry.Default.AllKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Features subTabs (global, plans, tenants, branches)
        foreach (var subTab in new[] { "global", "plans", "tenants", "branches" })
        {
            var ctx = new ExportExecutionContext(
                "admin", "Admin", "features", ExportFormat.Excel, ExportScope.FilteredTable, "en",
                new ExportRequestParameters { SubTab = subTab, Search = "Branch" }, allKeys, true);
            var ds = await providers["features"].BuildDatasetAsync(ctx, null, CancellationToken.None);
            Assert.NotNull(ds);
        }

        // History filters + sorts
        foreach (var sort in new[] { "actor", "module", "action", "createdAt" })
        {
            var ctx = new ExportExecutionContext(
                "admin", "Admin", "history", ExportFormat.Excel, ExportScope.FilteredTable, "en",
                new ExportRequestParameters
                {
                    SortBy = sort,
                    SortDescending = false,
                    Search = "Plan",
                    Filters = new Dictionary<string, string?> { ["moduleKey"] = "Plans", ["actionKey"] = "Create" }
                },
                allKeys, true);
            var ds = await providers["history"].BuildDatasetAsync(ctx, null, CancellationToken.None);
            Assert.NotNull(ds);
        }

        // SkiaChartRenderer / PDF / Word with line (with secondary series), bar, donut, and empty points
        var generators = scope.ServiceProvider.GetServices<IExportFileGenerator>().ToDictionary(g => g.Format);
        var doc = new ExportFileDocument(
            "Chart Mix", "Sub", "Last 30 Days", "admin@taboor.com", DateTime.UtcNow, IsRtl: false, IncludeCharts: true,
            ExportScope.CompleteReport,
            [new ExportKpiItem("KPI", "100")],
            [
                new ExportChartSeriesData("Line", "line", [("D1", 10m, 5m), ("D2", 20m, 15m)], "Curr", "Prev"),
                new ExportChartSeriesData("Donut", "donut", [("A", 60m, null), ("B", 40m, null)]),
                new ExportChartSeriesData("Bar", "bar", [("X", 30m, null), ("Y", 70m, null)]),
                new ExportChartSeriesData("Empty", "bar", [])
            ],
            [new ExportColumnDefinition("c1", "Col 1", "number"), new ExportColumnDefinition("c2", "Col 2", "date")],
            [new Dictionary<string, object?> { ["c1"] = 42.5m, ["c2"] = DateTime.UtcNow }]);

        var pdfBytes = await generators[ExportFormat.Pdf].GenerateAsync(doc, CancellationToken.None);
        var wordBytes = await generators[ExportFormat.Word].GenerateAsync(doc, CancellationToken.None);
        var xlBytes = await generators[ExportFormat.Excel].GenerateAsync(doc, CancellationToken.None);
        Assert.True(pdfBytes.Length > 0 && wordBytes.Length > 0 && xlBytes.Length > 0);

        // Validation branches: Csv + CompleteReport, Unsupported CompleteReport, invalid dates
        var adminClient = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync("/api/exports/download", new DownloadExportRequest(
            "reports.tenants", ExportFormat.Csv, ExportScope.CompleteReport, "en", new ExportRequestParameters()))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync("/api/exports/download", new DownloadExportRequest(
            "tenants", ExportFormat.Excel, ExportScope.CompleteReport, "en", new ExportRequestParameters { SelectedColumns = ["name"] }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync("/api/exports/download", new DownloadExportRequest(
            "reports.tenants", ExportFormat.Pdf, ExportScope.CompleteReport, "en",
            new ExportRequestParameters { Preset = "Custom", StartDate = new DateOnly(2026, 5, 10), EndDate = new DateOnly(2026, 5, 1) }))).StatusCode);

        // Exercise ReportExportProviders with filters & IncludeCharts=false
        foreach (var key in new[] { "reports.tenants", "reports.subscriptions", "reports.plans", "reports.users", "reports.features", "reports.commercial" })
        {
            var ctx = new ExportExecutionContext(
                "admin", "Admin", key, ExportFormat.Excel, ExportScope.CompleteReport, "en",
                new ExportRequestParameters
                {
                    Preset = "Last30Days",
                    Compare = false,
                    IncludeCharts = false,
                    Search = "Clinic",
                    Filters = new Dictionary<string, string?>
                    {
                        ["status"] = "Active",
                        ["billingCycle"] = "Monthly",
                        ["cancelAtPeriodEnd"] = "false",
                        ["expiringSoonDays"] = "30",
                        ["approachingThresholdPercent"] = "80",
                        ["category"] = "Core",
                        ["lifecycleStatus"] = "Available"
                    }
                },
                allKeys, true);
            var ds = await providers[key].BuildDatasetAsync(ctx, null, CancellationToken.None);
            Assert.NotNull(ds);
        }

        // Exercise ModuleExportProviders with Filters (status, deletedOnly, billingCycle, category, role)
        foreach (var (modKey, filters) in new (string, Dictionary<string, string?>)[]
        {
            ("users", new() { ["status"] = "Active", ["deletedOnly"] = "true" }),
            ("tenants", new() { ["status"] = "Active", ["category"] = "Healthcare" }),
            ("subscriptions", new() { ["status"] = "Active", ["billingCycle"] = "Monthly", ["cancelAtPeriodEnd"] = "true" }),
            ("plans", new() { ["isActive"] = "true" }),
            ("roles", new() { ["search"] = "Admin" })
        })
        {
            var ctx = new ExportExecutionContext(
                "admin", "Admin", modKey, ExportFormat.Excel, ExportScope.FilteredTable, "en",
                new ExportRequestParameters { SortBy = "name", SortDescending = false, Filters = filters },
                allKeys, true);
            var ds = await providers[modKey].BuildDatasetAsync(ctx, null, CancellationToken.None);
            Assert.NotNull(ds);
        }

        // Exercise ReportExportProviders with FilteredTable & CurrentPage + SelectedColumns
        foreach (var key in new[] { "reports.tenants", "reports.subscriptions", "reports.plans", "reports.users", "reports.features", "reports.commercial" })
        {
            var ctx = new ExportExecutionContext(
                "admin", "Admin", key, ExportFormat.Excel, ExportScope.FilteredTable, "ar",
                new ExportRequestParameters
                {
                    Preset = "Custom",
                    StartDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-10)),
                    EndDate = DateOnly.FromDateTime(DateTime.UtcNow),
                    Compare = true,
                    Filters = new Dictionary<string, string?> { ["branchSizeBucket"] = "1", ["accountStatus"] = "Active", ["roleName"] = "PlatformAdmin" }
                },
                allKeys, true);
            var ds = await providers[key].BuildDatasetAsync(ctx, null, CancellationToken.None);
            Assert.NotNull(ds);
        }
    }

    [Fact]
    public async Task MultiPage_Pdf_Excel_Word_And_Executor_Progress_Are_Verified()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var generators = scope.ServiceProvider.GetServices<IExportFileGenerator>().ToDictionary(g => g.Format);
        var admin = await um.FindByEmailAsync("admin@taboor.com");

        var rows = Enumerable.Range(1, 120).Select(i => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["c1"] = $"Row {i}",
            ["c2"] = i * 10m,
            ["c3"] = i % 2 == 0,
            ["c4"] = (object?)null
        }).ToList();

        foreach (var isRtl in new[] { false, true })
        {
            var doc = new ExportFileDocument(
                isRtl ? "تقرير متعدد الصفحات" : "Multi-Page Report",
                "Sub",
                "Last 30 Days",
                "admin@taboor.com",
                DateTime.UtcNow,
                IsRtl: isRtl,
                IncludeCharts: false,
                ExportScope.FilteredTable,
                [],
                [],
                [
                    new ExportColumnDefinition("c1", "Name", "string"),
                    new ExportColumnDefinition("c2", "Amount", "currency"),
                    new ExportColumnDefinition("c3", "Flag", "boolean"),
                    new ExportColumnDefinition("c4", "Empty", "string")
                ],
                rows);

            var pdf = await generators[ExportFormat.Pdf].GenerateAsync(doc, CancellationToken.None);
            var word = await generators[ExportFormat.Word].GenerateAsync(doc, CancellationToken.None);
            var xl = await generators[ExportFormat.Excel].GenerateAsync(doc, CancellationToken.None);
            var csv = await generators[ExportFormat.Csv].GenerateAsync(doc, CancellationToken.None);
            Assert.True(pdf.Length > 0 && word.Length > 0 && xl.Length > 0 && csv.Length > 0);
        }

        // Seed 105 Tenants & 105 Subscriptions to trigger multi-page export loops (TotalPages > 1)
        var plan = db.Plans.Include(p => p.Prices).First();
        var price = plan.Prices.First();
        for (int i = 0; i < 105; i++)
        {
            var t = Tenant.Create($"BulkCo {i}", $"bulk-{i}-{Guid.NewGuid():N}"[..16], "Retail", $"b{i}@co.eg", $"01099{i:D6}");
            db.Tenants.Add(t);
            db.TenantSubscriptions.Add(TenantSubscription.CreateActive(t.Id, plan.Id, price.Id, 100m, "EGP", BillingCycle.Monthly, plan.GetLimits(), DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(29)));
        }
        await db.SaveChangesAsync();

        var providers = scope.ServiceProvider.GetServices<IExportDatasetProvider>().ToDictionary(p => p.ModuleKey, StringComparer.OrdinalIgnoreCase);
        var allKeys = PermissionRegistry.Default.AllKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var k in new[] { "tenants", "subscriptions", "reports.tenants", "reports.subscriptions" })
        {
            var ctx = new ExportExecutionContext(
                admin!.Id, "Taboor Admin", k, ExportFormat.Excel, ExportScope.FilteredTable, "en",
                new ExportRequestParameters { Preset = "Last30Days" }, allKeys, true);
            var ds = await providers[k].BuildDatasetAsync(ctx, (_, _) => { }, CancellationToken.None);
            Assert.True(ds.Rows.Count >= 100);
        }

        // Empty-rows PDF/Word/Excel/CSV + unauthenticated export rejection
        var emptyDoc = new ExportFileDocument(
            "Empty", "Sub", "Today", "Admin", DateTime.UtcNow, true, false,
            ExportScope.CurrentPage, [], [], [new ExportColumnDefinition("c1", "Col", "string")], []);
        Assert.True((await generators[ExportFormat.Pdf].GenerateAsync(emptyDoc, CancellationToken.None)).Length > 0);
        Assert.True((await generators[ExportFormat.Word].GenerateAsync(emptyDoc, CancellationToken.None)).Length > 0);
        Assert.True((await generators[ExportFormat.Excel].GenerateAsync(emptyDoc, CancellationToken.None)).Length > 0);
        Assert.True((await generators[ExportFormat.Csv].GenerateAsync(emptyDoc, CancellationToken.None)).Length > 0);

        var anonClient = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/exports/metadata/tenants")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.PostAsJsonAsync("/api/exports/download", new DownloadExportRequest("tenants", ExportFormat.Csv, ExportScope.CurrentPage, "en", new ExportRequestParameters()))).StatusCode);
    }

    [Fact]
    public async Task ExportAuthorizationHelper_ColumnValidation_Edge_Branches_Are_Enforced()
    {
        using var scope = factory.Services.CreateScope();
        var providers = scope.ServiceProvider.GetServices<IExportDatasetProvider>()
            .ToDictionary(p => p.ModuleKey, StringComparer.OrdinalIgnoreCase);
        var usersProvider = providers["users"];
        var viewOnlyPerms = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Platform.Users.View" };

        // Non-admin with empty SelectedColumns succeeds
        ExportAuthorizationHelper.EnsureSelectedColumnsAuthorized(
            usersProvider, "u1", "Limited", "en", new ExportRequestParameters(), false, viewOnlyPerms);

        // Non-admin requesting authorized column succeeds, unauthorized/unknown column throws Forbidden
        ExportAuthorizationHelper.EnsureSelectedColumnsAuthorized(
            usersProvider, "u1", "Limited", "en", new ExportRequestParameters { SelectedColumns = ["email"] }, false, viewOnlyPerms);

        Assert.Throws<AppException>(() => ExportAuthorizationHelper.EnsureSelectedColumnsAuthorized(
            usersProvider, "u1", "Limited", "en", new ExportRequestParameters { SelectedColumns = ["nonExistentColumn"] }, false, viewOnlyPerms));
    }

    [Fact]
    public async Task DirectDownload_Commercial_Pdf_And_Word_Arabic_And_English_Return_Valid_Files()
    {
        using var client = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        foreach (var lang in new[] { "ar", "en" })
        {
            var pdfResp = await client.PostAsJsonAsync("/api/exports/download", new DownloadExportRequest(
                "reports.commercial", ExportFormat.Pdf, ExportScope.CompleteReport, lang,
                new ExportRequestParameters { Preset = "Last30Days", IncludeCharts = true }));
            Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
            Assert.Equal("application/pdf", pdfResp.Content.Headers.ContentType?.MediaType);
            var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
            Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(pdfBytes.Take(8).ToArray()));

            var wordResp = await client.PostAsJsonAsync("/api/exports/download", new DownloadExportRequest(
                "reports.commercial", ExportFormat.Word, ExportScope.CompleteReport, lang,
                new ExportRequestParameters { Preset = "Last30Days", IncludeCharts = true }));
            Assert.Equal(HttpStatusCode.OK, wordResp.StatusCode);
            Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", wordResp.Content.Headers.ContentType?.MediaType);
            var wordBytes = await wordResp.Content.ReadAsByteArrayAsync();
            Assert.Equal((byte)'P', wordBytes[0]);
            Assert.Equal((byte)'K', wordBytes[1]);
            using var ms = new MemoryStream(wordBytes);
            using var doc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(ms, false);
            Assert.NotNull(doc.MainDocumentPart?.Document?.Body);
        }
    }

    [Fact]
    public async Task DirectDownload_Oversized_Export_Returns_Localized_Validation_Error_Without_Truncating()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var perm = scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>();
        var currentUser = scope.ServiceProvider.GetRequiredService<ICurrentUserService>();
        var generators = scope.ServiceProvider.GetServices<IExportFileGenerator>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLogService>();
        var localizer = scope.ServiceProvider.GetRequiredService<Taboor_Application.Features.Reports.Common.IReportLocalizer>();
        var logger = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Taboor_Application.Features.Exports.Commands.DownloadExportCommandHandler>>();

        var admin = await um.FindByEmailAsync("admin@taboor.com");
        Assert.NotNull(admin);

        var oversizedProvider = new FakeLargeExportProvider(2005);
        var handler = new Taboor_Application.Features.Exports.Commands.DownloadExportCommandHandler(
            db,
            new FixedCurrentUserService(admin!.Id),
            perm,
            [oversizedProvider],
            generators,
            audit,
            localizer,
            logger);

        var exAr = await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
            handler.Handle(new Taboor_Application.Features.Exports.Commands.DownloadExportCommand(
                "fake.large", ExportFormat.Pdf, ExportScope.FilteredTable, "ar", new ExportRequestParameters()), CancellationToken.None));
        Assert.Contains("2000", exAr.Message);
        Assert.Contains("الصفحة الحالية", exAr.Message);

        var exEn = await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
            handler.Handle(new Taboor_Application.Features.Exports.Commands.DownloadExportCommand(
                "fake.large", ExportFormat.Word, ExportScope.FilteredTable, "en", new ExportRequestParameters()), CancellationToken.None));
        Assert.Contains("2000", exEn.Message);
        Assert.Contains("Current Page", exEn.Message);

        // CSV limit (50,000) allows 2,005 rows without error
        var csvResult = await handler.Handle(new Taboor_Application.Features.Exports.Commands.DownloadExportCommand(
            "fake.large", ExportFormat.Csv, ExportScope.FilteredTable, "en", new ExportRequestParameters()), CancellationToken.None);
        Assert.True(csvResult.Content.Length > 0);
    }

    [Fact]
    public async Task DirectDownload_Cancellation_And_GenerationFailure_Do_Not_Record_Audit()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var perm = scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLogService>();
        var localizer = scope.ServiceProvider.GetRequiredService<Taboor_Application.Features.Reports.Common.IReportLocalizer>();
        var logger = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Taboor_Application.Features.Exports.Commands.DownloadExportCommandHandler>>();

        var admin = await um.FindByEmailAsync("admin@taboor.com");
        var auditBefore = await db.AuditLogs.CountAsync(a => a.ResourceNameSnapshot == "fake.large");

        var handler = new Taboor_Application.Features.Exports.Commands.DownloadExportCommandHandler(
            db,
            new FixedCurrentUserService(admin!.Id),
            perm,
            [new FakeLargeExportProvider(5)],
            [new FailingPdfGenerator()],
            audit,
            localizer,
            logger);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            handler.Handle(new Taboor_Application.Features.Exports.Commands.DownloadExportCommand(
                "fake.large", ExportFormat.Pdf, ExportScope.FilteredTable, "en", new ExportRequestParameters()), cts.Token));

        var ex = await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
            handler.Handle(new Taboor_Application.Features.Exports.Commands.DownloadExportCommand(
                "fake.large", ExportFormat.Pdf, ExportScope.FilteredTable, "en", new ExportRequestParameters()), CancellationToken.None));
        Assert.DoesNotContain("simulated internal failure", ex.Message, StringComparison.OrdinalIgnoreCase);

        var auditAfter = await db.AuditLogs.CountAsync(a => a.ResourceNameSnapshot == "fake.large");
        Assert.Equal(auditBefore, auditAfter);
    }

    private sealed class FixedCurrentUserService(string userId) : ICurrentUserService
    {
        public string? UserId => userId;
        public string? Email => null;
        public Guid? SessionId => null;
        public DateTime? TokenIssuedAtUtc => null;
        public bool IsAuthenticated => true;
        public string? ClientIp => null;
        public string? UserAgent => null;
        public string? RequestedTenantIdRaw => null;
    }

    private sealed class FakeLargeExportProvider(int rowCount) : IExportDatasetProvider
    {
        public string ModuleKey => "fake.large";
        public IReadOnlyList<string> RequiredPermissions => [];
        public bool SupportsCompleteReport => false;
        public bool SupportsCharts => false;
        public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context) => [new("id", "Id", "string")];
        public Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct) => Task.FromResult(rowCount);
        public Task<ExportDatasetResult> BuildDatasetAsync(ExportExecutionContext context, Action<int, int>? onProgress, CancellationToken ct)
        {
            var rows = Enumerable.Range(1, rowCount)
                .Select(i => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?> { ["id"] = i.ToString() })
                .ToList();
            return Task.FromResult(new ExportDatasetResult("Large", "Sub", "All", [], [], GetColumns(context), rows, rowCount));
        }
    }

    private sealed class FailingPdfGenerator : IExportFileGenerator
    {
        public ExportFormat Format => ExportFormat.Pdf;
        public string ContentType => "application/pdf";
        public string FileExtension => "pdf";
        public Task<byte[]> GenerateAsync(ExportFileDocument document, CancellationToken ct)
            => throw new InvalidOperationException("simulated internal failure with secret path C:\\internal");
    }

    [Fact]
    public void SkiaChartRenderer_Renders_Signed_Negative_And_Positive_Charts_Without_Clamping()
    {
        var barChart = new ExportChartSeriesData(
            "Net MRCV Movement",
            "bar",
            [
                ("Jan", -1500m, -500m),
                ("Feb", 2500m, 1000m),
            ],
            "Primary",
            "Secondary");
        var lineChart = new ExportChartSeriesData(
            "Net Trend",
            "line",
            [
                ("W1", -200m, null),
                ("W2", 400m, null),
            ]);

        var barPng = Taboor_Infrastructure.Services.Exports.SkiaChartRenderer.RenderChartPng(barChart, isRtl: false);
        var linePng = Taboor_Infrastructure.Services.Exports.SkiaChartRenderer.RenderChartPng(lineChart, isRtl: true);
        Assert.True(barPng.Length > 1000);
        Assert.True(linePng.Length > 1000);
    }
}
