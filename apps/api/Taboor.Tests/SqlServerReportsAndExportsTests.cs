using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Exports.Common;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerShard4")]
[Trait("RequiresSqlServer", "true")]
public class SqlServerReportsAndExportsTests : IAsyncLifetime
{
    private readonly SqlServerLocalDbFactory _factory = new(4);

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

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
    public async Task Phase7_To_Phase8_Migration_Preserves_Existing_Data_In_SqlServer()
    {
        var dbName = $"Taboor_P7toP8_{Guid.NewGuid():N}";
        var connStr = SqlServerTestcontainerFixture.BuildConnectionString(dbName, multipleActiveResultSets: true);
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
