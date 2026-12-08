using System.Data;
using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Queries.GetHistory;
using Taboor_Application.Features.History.Queries.GetHistoryById;
using Taboor_Application.Features.History.Queries.GetHistorySummary;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services;
using Xunit;
using Xunit.Abstractions;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class SqlServerHistoryBenchmarkTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly SqlServerLocalDbFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    [Trait("Category", "Benchmark")]
    public async Task SqlServer_100k_Record_Performance_Benchmark()
    {
        const int totalRows = 100_000;
        var baseUtc = DateTime.UtcNow;
        var actorIds = Enumerable.Range(1, 20).Select(i => $"bench-actor-{i:D2}").ToArray();
        var modules = new[] { "roles", "users", "plans", "tenants", "subscriptions", "history" };
        var actions = new[] { "create", "update", "delete", "activate", "deactivate", "block", "view" };
        var outcomes = new[] { "Success", "Success", "Success", "Success", "Failure" };

        var table = new DataTable();
        table.Columns.Add("Id", typeof(Guid));
        table.Columns.Add("ActorUserId", typeof(string));
        table.Columns.Add("ActorEmailSnapshot", typeof(string));
        table.Columns.Add("ActorNameSnapshot", typeof(string));
        table.Columns.Add("Action", typeof(string));
        table.Columns.Add("EntityType", typeof(string));
        table.Columns.Add("EntityId", typeof(string));
        table.Columns.Add("TargetUserId", typeof(string));
        table.Columns.Add("PreviousValuesJson", typeof(string));
        table.Columns.Add("NewValuesJson", typeof(string));
        table.Columns.Add("MetadataJson", typeof(string));
        table.Columns.Add("IpAddress", typeof(string));
        table.Columns.Add("CorrelationId", typeof(string));
        table.Columns.Add("Outcome", typeof(string));
        table.Columns.Add("CreatedAt", typeof(DateTime));
        table.Columns.Add("ActionKey", typeof(string));
        table.Columns.Add("BranchId", typeof(Guid));
        table.Columns.Add("EventKey", typeof(string));
        table.Columns.Add("InteractionId", typeof(string));
        table.Columns.Add("ModuleKey", typeof(string));
        table.Columns.Add("Reason", typeof(string));
        table.Columns.Add("ResourceNameSnapshot", typeof(string));
        table.Columns.Add("RetentionExpiresAt", typeof(DateTime));
        table.Columns.Add("RetentionPolicyVersion", typeof(int));
        table.Columns.Add("Scope", typeof(int));
        table.Columns.Add("TenantId", typeof(Guid));
        table.Columns.Add("UserAgent", typeof(string));

        Guid sampleTargetId = Guid.Empty;
        for (var i = 0; i < totalRows; i++)
        {
            var id = Guid.NewGuid();
            // 85% Platform (1), 10% Tenant (2), 5% Unknown (0)
            var scope = i % 20 < 17 ? 1 : (i % 20 < 19 ? 2 : 0);
            var mod = modules[i % modules.Length];
            var act = actions[i % actions.Length];
            var eventKey = $"{mod}.{(act == "view" ? "viewed" : "updated")}";
            var createdAt = baseUtc.AddMinutes(-i * 2.5);
            var isView = act == "view";
            DateTime? expiresAt = isView
                ? (i < 2000 ? baseUtc.AddDays(-2) : createdAt.AddDays(90))
                : null;

            if (scope == 1 && i == 500) sampleTargetId = id;

            var row = table.NewRow();
            row["Id"] = id;
            row["ActorUserId"] = actorIds[i % actorIds.Length];
            row["ActorEmailSnapshot"] = $"{actorIds[i % actorIds.Length]}@taboor.com";
            row["ActorNameSnapshot"] = $"Benchmark Admin {i % actorIds.Length}";
            row["Action"] = eventKey;
            row["EntityType"] = mod == "plans" ? "Plan" : "User";
            row["EntityId"] = (i % 500).ToString();
            row["TargetUserId"] = DBNull.Value;
            row["PreviousValuesJson"] = """{"monthlyPrice":100}""";
            row["NewValuesJson"] = """{"monthlyPrice":199}""";
            row["MetadataJson"] = DBNull.Value;
            row["IpAddress"] = "127.0.0.1";
            row["CorrelationId"] = $"corr-{i}";
            row["Outcome"] = outcomes[i % outcomes.Length];
            row["CreatedAt"] = createdAt;
            row["ActionKey"] = act;
            row["BranchId"] = DBNull.Value;
            row["EventKey"] = eventKey;
            row["InteractionId"] = isView ? $"bench-int-{i}" : DBNull.Value;
            row["ModuleKey"] = mod;
            row["Reason"] = DBNull.Value;
            row["ResourceNameSnapshot"] = $"Plan Resource {i % 200}";
            row["RetentionExpiresAt"] = expiresAt.HasValue ? expiresAt.Value : DBNull.Value;
            row["RetentionPolicyVersion"] = 1;
            row["Scope"] = scope;
            row["TenantId"] = scope == 2 ? Guid.NewGuid() : DBNull.Value;
            row["UserAgent"] = "Benchmark/1.0";
            table.Rows.Add(row);
        }

        using var scopeService = _factory.Services.CreateScope();
        var db = scopeService.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var connStr = db.Database.GetConnectionString()!;

        var bulkSw = Stopwatch.StartNew();
        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            using var bulk = new SqlBulkCopy(conn)
            {
                DestinationTableName = "AuditLogs",
                BatchSize = 10_000,
                BulkCopyTimeout = 120
            };
            foreach (DataColumn col in table.Columns)
            {
                bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);
            }
            await bulk.WriteToServerAsync(table);
        }
        bulkSw.Stop();
        output.WriteLine($"Seeded {totalRows:N0} AuditLogs rows in {bulkSw.ElapsedMilliseconds} ms.");

        var localizer = scopeService.ServiceProvider.GetRequiredService<IHistoryLocalizer>();
        var adminUser = new BenchmarkCurrentUserService
        {
            UserId = (await db.ApplicationUsers.AsNoTracking().FirstAsync(u => u.Email == "admin@taboor.com")).Id,
            IsAuthenticated = true
        };
        var permService = scopeService.ServiceProvider.GetRequiredService<IPlatformPermissionService>();

        async Task<(double cold, double median, double p95)> MeasureAsync(Func<Task> op)
        {
            var coldSw = Stopwatch.StartNew();
            await op();
            coldSw.Stop();

            var samples = new List<double>(7);
            for (var run = 0; run < 7; run++)
            {
                var sw = Stopwatch.StartNew();
                await op();
                sw.Stop();
                samples.Add(sw.Elapsed.TotalMilliseconds);
            }
            samples.Sort();
            var median = samples[samples.Count / 2];
            var p95 = samples[(int)Math.Ceiling(samples.Count * 0.95) - 1];
            return (Math.Round(coldSw.Elapsed.TotalMilliseconds, 2), Math.Round(median, 2), Math.Round(p95, 2));
        }

        var getHistoryHandler = new GetHistoryQueryHandler(db, adminUser, permService, localizer);
        var summaryHandler = new GetHistorySummaryQueryHandler(db, adminUser, permService);
        var byIdHandler = new GetHistoryByIdQueryHandler(db, adminUser, permService, localizer);
        var auditService = new AuditLogService(db, adminUser, HistoryEventRegistry.Default);
        var cleanup = scopeService.ServiceProvider
            .GetServices<Microsoft.Extensions.Hosting.IHostedService>()
            .OfType<HistoryRetentionCleanupService>()
            .Single();

        var results = new List<(string Name, double Cold, double Median, double P95)>
        {
            ("1. Initial Load (Page 1)", default, default, default)
        };
        results.Clear();

        var r1 = await MeasureAsync(() => getHistoryHandler.Handle(new GetHistoryQuery(SortBy: "createdAt", SortDirection: "desc", PageNumber: 1, PageSize: 20), CancellationToken.None));
        results.Add(("1. Initial Load / Newest First (CreatedAt DESC, Page 1)", r1.cold, r1.median, r1.p95));

        var r1Asc = await MeasureAsync(() => getHistoryHandler.Handle(new GetHistoryQuery(SortBy: "createdAt", SortDirection: "asc", PageNumber: 1, PageSize: 20), CancellationToken.None));
        results.Add(("1b. Oldest First (CreatedAt ASC, Page 1)", r1Asc.cold, r1Asc.median, r1Asc.p95));

        var r2 = await MeasureAsync(() => getHistoryHandler.Handle(new GetHistoryQuery(Search: "Plan Resource 42", PageNumber: 1, PageSize: 20), CancellationToken.None));
        results.Add(("2. Search ('Plan Resource 42')", r2.cold, r2.median, r2.p95));

        var r3 = await MeasureAsync(() => getHistoryHandler.Handle(new GetHistoryQuery(ModuleKey: "plans", ActionKey: "update", DatePreset: "last30days", PageNumber: 1, PageSize: 20), CancellationToken.None));
        results.Add(("3. Combined Filters (Module+Action+30d)", r3.cold, r3.median, r3.p95));

        var r4 = await MeasureAsync(() => getHistoryHandler.Handle(new GetHistoryQuery(ActorUserId: "bench-actor-01", PageNumber: 1, PageSize: 20), CancellationToken.None));
        results.Add(("4. Actor Filter", r4.cold, r4.median, r4.p95));

        var r5 = await MeasureAsync(() => getHistoryHandler.Handle(new GetHistoryQuery(FromUtc: baseUtc.AddDays(-7), ToUtc: baseUtc, PageNumber: 1, PageSize: 20), CancellationToken.None));
        results.Add(("5. Custom Date Range (7 days)", r5.cold, r5.median, r5.p95));

        var r6 = await MeasureAsync(() => getHistoryHandler.Handle(new GetHistoryQuery(SortBy: "module", SortDirection: "asc", PageNumber: 1, PageSize: 20), CancellationToken.None));
        results.Add(("6. Sorting (Module ASC)", r6.cold, r6.median, r6.p95));

        var r7 = await MeasureAsync(() => getHistoryHandler.Handle(new GetHistoryQuery(PageNumber: 2, PageSize: 20), CancellationToken.None));
        results.Add(("7. Early Pagination (Page 2)", r7.cold, r7.median, r7.p95));

        var r8 = await MeasureAsync(() => getHistoryHandler.Handle(new GetHistoryQuery(PageNumber: 2500, PageSize: 20), CancellationToken.None));
        results.Add(("8. Deep Pagination (Page 2500)", r8.cold, r8.median, r8.p95));

        var r9 = await MeasureAsync(() => summaryHandler.Handle(new GetHistorySummaryQuery(0), CancellationToken.None));
        results.Add(("9. Summary Cards Aggregation", r9.cold, r9.median, r9.p95));

        var r10 = await MeasureAsync(() => byIdHandler.Handle(new GetHistoryByIdQuery(sampleTargetId), CancellationToken.None));
        results.Add(("10. Get History By Id", r10.cold, r10.median, r10.p95));

        var r11 = await MeasureAsync(() => auditService.WriteAsync(new AuditLogEntry("Plan.Updated", "Plan", "1", ResourceNameSnapshot: "Starter"), saveChanges: true));
        results.Add(("11. Single Audit Insertion", r11.cold, r11.median, r11.p95));

        var cleanupSw = Stopwatch.StartNew();
        var purged = await cleanup.RunCleanupOnceAsync(baseUtc);
        cleanupSw.Stop();
        output.WriteLine($"12. Retention Batch Cleanup: deleted {purged} expired rows in {cleanupSw.ElapsedMilliseconds} ms.");

        foreach (var (name, cold, median, p95) in results)
        {
            output.WriteLine($"{name} => Cold: {cold} ms | Warm Median: {median} ms | P95: {p95} ms");
            Assert.True(median < 2000, $"Benchmark '{name}' exceeded 2000ms threshold: {median} ms");
        }
    }

    private sealed class BenchmarkCurrentUserService : ICurrentUserService
    {
        public string? UserId { get; set; }
        public string? RequestedTenantIdRaw => null;
        public bool IsAuthenticated { get; set; }
        public string? IpAddress => "127.0.0.1";
        public string? CorrelationId => "bench-corr";
        public string? UserAgent => "Benchmark/1.0";
    }
}
