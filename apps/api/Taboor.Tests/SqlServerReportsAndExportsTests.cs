using System.Diagnostics;
using System.Net.Http.Json;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Exports.Commands;
using Taboor_Application.Features.Exports.Common;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Reports.Queries.GetTenantsReport;
using Taboor_Application.Features.Reports.Queries.GetUsersReport;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services.Exports;
using Xunit;
using Xunit.Abstractions;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class SqlServerReportsAndExportsTests(ITestOutputHelper output) : IAsyncLifetime
{
    private const string LocalDbConnectionBase =
        @"Server=(localdb)\mssqllocaldb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

    private readonly SqlServerLocalDbFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Fresh_SqlServer_Migration_Includes_Phase8_Tables_With_Zero_Pending_Changes()
    {
        var dbName = $"Taboor_Phase8_Mig_{Guid.NewGuid():N}";
        var connStr = $"{LocalDbConnectionBase};Database={dbName}";
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connStr)
            .Options;

        await using var db = new ApplicationDbContext(options);
        try
        {
            await db.Database.MigrateAsync();
            var pending = await db.Database.GetPendingMigrationsAsync();
            Assert.Empty(pending);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task DirectDownload_SqlServer_All_Four_Formats_Persist_AuditLog_And_Exclude_ExportJobs()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var admin = await userManager.FindByEmailAsync("admin@taboor.com");
        Assert.NotNull(admin);

        // Confirm ExportJobs table does not exist in the schema
        var tableExists = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name = 'ExportJobs'")
            .FirstAsync();
        Assert.Equal(0, tableExists);

        using var client = await _factory.CreateClientForEmailAsync("admin@taboor.com");
        var beforeCount = await db.AuditLogs.CountAsync(a => a.Action == "Reports.Exported");

        foreach (var format in new[] { ExportFormat.Csv, ExportFormat.Excel, ExportFormat.Pdf, ExportFormat.Word })
        {
            var resp = await client.PostAsJsonAsync("/api/exports/download", new
            {
                moduleKey = "reports.tenants",
                format = format.ToString(),
                scope = format == ExportFormat.Csv ? "FilteredTable" : "CompleteReport",
                language = "ar",
                parameters = new ExportRequestParameters { Preset = "Last30Days", IncludeCharts = format != ExportFormat.Csv }
            });
            Assert.Equal(System.Net.HttpStatusCode.OK, resp.StatusCode);
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            Assert.True(bytes.Length > 0);
        }

        var afterCount = await db.AuditLogs.CountAsync(a => a.Action == "Reports.Exported");
        Assert.Equal(beforeCount + 4, afterCount);
    }

    [Fact]
    public async Task AnalyticsInstrumentation_Deduplicates_Concurrent_Touches_In_SqlServer()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var analytics = scope.ServiceProvider.GetRequiredService<IAnalyticsInstrumentationService>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var admin = await userManager.FindByEmailAsync("admin@taboor.com");
        Assert.NotNull(admin);

        await Task.WhenAll(
            Task.Run(async () =>
            {
                using var s1 = _factory.Services.CreateScope();
                await s1.ServiceProvider.GetRequiredService<IAnalyticsInstrumentationService>()
                    .RecordUserActivityAsync(admin!.Id);
            }),
            Task.Run(async () =>
            {
                using var s2 = _factory.Services.CreateScope();
                await s2.ServiceProvider.GetRequiredService<IAnalyticsInstrumentationService>()
                    .RecordUserActivityAsync(admin!.Id);
            }),
            Task.Run(async () =>
            {
                using var s3 = _factory.Services.CreateScope();
                await s3.ServiceProvider.GetRequiredService<IAnalyticsInstrumentationService>()
                    .RecordUserActivityAsync(admin!.Id);
            }));

        var count = await db.UserDailyActivities.AsNoTracking().CountAsync(a => a.UserId == admin.Id);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Benchmark_100k_Analytics_And_All_Export_Formats_In_SqlServer()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var mediator = scope.ServiceProvider.GetRequiredService<ISender>();

        var admin = await userManager.FindByEmailAsync("admin@taboor.com");
        Assert.NotNull(admin);

        // Insert 100,000 UserDailyActivity rows across distinct dates using a fast SQL tally query
        db.Database.SetCommandTimeout(120);
        await db.Database.ExecuteSqlRawAsync(@"
            ;WITH N100k AS (
                SELECT TOP (100000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
                FROM sys.all_objects a CROSS JOIN sys.all_objects b
            )
            INSERT INTO UserDailyActivities (Id, UserId, ActivityDateCairo, TouchCount, FirstSeenAtUtc, LastSeenAtUtc)
            SELECT
                NEWID(),
                {0},
                DATEADD(DAY, -n, CAST(GETUTCDATE() AS date)),
                1,
                GETUTCDATE(),
                GETUTCDATE()
            FROM N100k;", admin!.Id);

        var sw = Stopwatch.StartNew();
        var usersCold = await mediator.Send(new GetUsersReportQuery(ReportPeriodPreset.Last30Days, null, null, true));
        sw.Stop();
        var usersQueryColdMs = sw.Elapsed.TotalMilliseconds;
        Assert.NotEmpty(usersCold.Kpis);

        sw.Restart();
        var usersWarm = await mediator.Send(new GetUsersReportQuery(ReportPeriodPreset.Last30Days, null, null, true));
        sw.Stop();
        var usersQueryWarmMs = sw.Elapsed.TotalMilliseconds;

        sw.Restart();
        var tenantsReport = await mediator.Send(new GetTenantsReportQuery(ReportPeriodPreset.Last30Days, null, null, true));
        sw.Stop();
        var tenantsQueryMs = sw.Elapsed.TotalMilliseconds;
        Assert.NotEmpty(tenantsReport.Kpis);

        // Benchmark and generate EN & AR export files across 500 rows (all 4 formats) + 10k & 25k rows (CSV & Excel)
        var generators = scope.ServiceProvider.GetServices<IExportFileGenerator>().ToDictionary(g => g.Format);
        var sampleDir = @"C:\Users\ait\.gemini\antigravity\brain\158d92a0-df20-4e32-803d-6bed0ed07833\scratch\phase8_samples";
        Directory.CreateDirectory(sampleDir);

        foreach (var rowCount in new[] { 500, 10000, 25000 })
        {
            var formats = rowCount == 500
                ? new[] { ExportFormat.Csv, ExportFormat.Excel, ExportFormat.Pdf, ExportFormat.Word }
                : new[] { ExportFormat.Csv, ExportFormat.Excel };

            var langs = rowCount == 500 ? new[] { "en", "ar" } : new[] { "en" };

            foreach (var lang in langs)
            {
                var isAr = lang == "ar";
                var document = new ExportFileDocument(
                    Title: isAr ? "تقرير الشركات التجريبي" : "Tenants Analytics Report",
                    Subtitle: isAr ? "فترة آخر 30 يوماً — توقيت القاهرة" : "Last 30 Days — Africa/Cairo",
                    DateRangeLabel: isAr ? "آخر 30 يوماً" : "Last 30 Days",
                    GeneratedBy: "admin@taboor.com",
                    GeneratedAtUtc: DateTime.UtcNow,
                    IsRtl: isAr,
                    IncludeCharts: rowCount == 500,
                    Scope: rowCount == 500 ? ExportScope.CompleteReport : ExportScope.FilteredTable,
                    Kpis:
                    [
                        new ExportKpiItem(isAr ? "إجمالي الشركات" : "Total Companies", "1,250"),
                        new ExportKpiItem(isAr ? "الشركات النشطة" : "Active Companies", "1,120"),
                        new ExportKpiItem(isAr ? "معدل النمو" : "Growth Rate", "+14.5%")
                    ],
                    Charts: rowCount == 500
                        ? [
                            new ExportChartSeriesData(
                                isAr ? "توزيع الحالات" : "Status Distribution",
                                "bar",
                                [
                                    (isAr ? "نشطة" : "Active", 1120m, null),
                                    (isAr ? "معلقة" : "Pending", 95m, null),
                                    (isAr ? "موقوفة" : "Suspended", 35m, null)
                                ])
                          ]
                        : [],
                    Columns:
                    [
                        new ExportColumnDefinition("name", isAr ? "الشركة" : "Company", "string"),
                        new ExportColumnDefinition("status", isAr ? "الحالة" : "Status", "string"),
                        new ExportColumnDefinition("plan", isAr ? "الباقة" : "Plan", "string")
                    ],
                    Rows: Enumerable.Range(1, rowCount).Select(i => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
                    {
                        ["name"] = isAr ? $"عيادة النيل {i}" : $"Nile Clinic {i}",
                        ["status"] = isAr ? "نشطة" : "Active",
                        ["plan"] = isAr ? "الباقة الاحترافية" : "Pro Plan"
                    }).ToList());

                foreach (var format in formats)
                {
                    var gen = generators[format];
                    var memBefore = GC.GetTotalMemory(false);
                    sw.Restart();
                    var bytes = await gen.GenerateAsync(document, CancellationToken.None);
                    sw.Stop();
                    var memAfter = GC.GetTotalMemory(false);
                    var wsMb = Process.GetCurrentProcess().WorkingSet64 / (1024.0 * 1024.0);

                    Assert.True(bytes.Length > 0);
                    if (rowCount == 500)
                    {
                        var filePath = Path.Combine(sampleDir, $"sample_{lang}.{gen.FileExtension}");
                        await File.WriteAllBytesAsync(filePath, bytes);
                    }
                    output.WriteLine($"FORMAT={format} LANG={lang} ROWS={rowCount} TIME_MS={sw.Elapsed.TotalMilliseconds:F2} BYTES={bytes.Length} DELTA_MB={(memAfter - memBefore) / (1024.0 * 1024.0):F2} WS_MB={wsMb:F1}");
                }
            }
        }

        output.WriteLine($"QUERY_BENCHMARK_MS Users100kCold={usersQueryColdMs:F2}ms Users100kWarm={usersQueryWarmMs:F2}ms Tenants={tenantsQueryMs:F2}ms");
    }

    [Fact]
    public async Task Phase7_To_Phase8_Migration_Preserves_Existing_Data_In_SqlServer()
    {
        var dbName = $"Taboor_P7toP8_{Guid.NewGuid():N}";
        var connStr = $"{LocalDbConnectionBase};Database={dbName}";
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connStr)
            .Options;

        await using var db = new ApplicationDbContext(options);
        try
        {
            // Migrate up to the migration immediately preceding Phase 8
            var allMigrations = db.Database.GetMigrations().ToList();
            var prevMigration = allMigrations[^3];
            await db.Database.MigrateAsync(prevMigration);

            // Seed Phase 7 Plan, Tenant, Subscription, and Role
            var role = ApplicationRole.CreateCustom("Phase7Auditor", "Preserved role");
            db.Roles.Add(role);
            var plan = Plan.Create("Phase7Pro", "Preserved plan", new PlanResourceLimits(3, 10, null, 5, 5, null, null, null, null), true);
            plan.AddPrice(BillingCycle.Monthly, 750m, "EGP", true);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var tenant = Tenant.Create("Phase7 Co", $"p7-{Guid.NewGuid():N}"[..12], "Healthcare", "p7@co.eg", "01055550001");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var sub = TenantSubscription.CreateActive(tenant.Id, plan.Id, plan.Prices.First().Id, 750m, "EGP", BillingCycle.Monthly, plan.GetLimits(), DateTime.UtcNow.AddDays(-5), DateTime.UtcNow.AddDays(25));
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            // Apply Phase 8 migration
            await db.Database.MigrateAsync();

            // Verify zero pending changes and all Phase 7 records preserved intact
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.Equal(1, await db.Plans.CountAsync(p => p.Id == plan.Id));
            Assert.Equal(1, await db.Tenants.CountAsync(t => t.Id == tenant.Id));
            Assert.Equal(1, await db.TenantSubscriptions.CountAsync(s => s.Id == sub.Id));
            Assert.Equal(1, await db.Roles.CountAsync(r => r.Id == role.Id));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
