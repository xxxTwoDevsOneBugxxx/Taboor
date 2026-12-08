using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Roles.Commands.CreateRole;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class SqlServerHistoryIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SqlServerLocalDbFactory _baseFactory = new();
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        await _baseFactory.InitializeAsync();
        _factory = _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(new NoOpEmailSender());
            });
        });
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _baseFactory.DisposeAsync();
    }

    [Fact]
    public async Task SqlServer_Concurrent_View_Deduplication_Inserts_Exactly_One_Record()
    {
        var client = await CreateAuthenticatedClientAsync("admin@taboor.com");
        var sharedInteractionId = $"sql-concurrent-view-{Guid.NewGuid():N}";

        var tasks = Enumerable.Range(0, 6).Select(_ =>
            client.PostAsJsonAsync("/api/platform/history/views", new RecordHistoryViewRequest(
                ModuleKey: HistoryModuleKeys.Plans,
                EntityType: "Plan",
                EntityId: "1",
                ResourceName: "Starter",
                InteractionId: sharedInteractionId)));

        var responses = await Task.WhenAll(tasks);
        Assert.All(responses, r => r.EnsureSuccessStatusCode());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var insertedCount = await db.AuditLogs.CountAsync(a => a.InteractionId == sharedInteractionId);
        Assert.Equal(1, insertedCount);
    }

    [Fact]
    public async Task SqlServer_Retention_Cleanup_Deletes_Expired_Views_And_Preserves_Mutations()
    {
        Guid expiredViewId;
        Guid activeViewId;
        Guid permanentMutationId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var expiredView = AuditLog.Create(
                actorUserId: "admin",
                actorEmailSnapshot: "admin@taboor.local",
                actorNameSnapshot: "Admin",
                action: "Plan.Viewed",
                entityType: "Plan",
                entityId: "1",
                eventKey: HistoryEventKeys.PlanViewed,
                actionKey: HistoryActionKeys.View,
                moduleKey: HistoryModuleKeys.Plans,
                scope: HistoryScope.Platform,
                retentionExpiresAt: DateTime.UtcNow.AddDays(-5),
                interactionId: $"expired-{Guid.NewGuid():N}");
            expiredViewId = expiredView.Id;

            var activeView = AuditLog.Create(
                actorUserId: "admin",
                actorEmailSnapshot: "admin@taboor.local",
                actorNameSnapshot: "Admin",
                action: "Plan.Viewed",
                entityType: "Plan",
                entityId: "1",
                eventKey: HistoryEventKeys.PlanViewed,
                actionKey: HistoryActionKeys.View,
                moduleKey: HistoryModuleKeys.Plans,
                scope: HistoryScope.Platform,
                retentionExpiresAt: DateTime.UtcNow.AddDays(45),
                interactionId: $"active-{Guid.NewGuid():N}");
            activeViewId = activeView.Id;

            var mutation = AuditLog.Create(
                actorUserId: "admin",
                actorEmailSnapshot: "admin@taboor.local",
                actorNameSnapshot: "Admin",
                action: "Plan.Updated",
                entityType: "Plan",
                entityId: "1",
                eventKey: HistoryEventKeys.PlanUpdated,
                actionKey: HistoryActionKeys.Update,
                moduleKey: HistoryModuleKeys.Plans,
                scope: HistoryScope.Platform,
                retentionExpiresAt: null);
            permanentMutationId = mutation.Id;

            db.AuditLogs.AddRange(expiredView, activeView, mutation);
            await db.SaveChangesAsync();
        }

        using (var runScope = _factory.Services.CreateScope())
        {
            var cleanup = runScope.ServiceProvider
                .GetServices<Microsoft.Extensions.Hosting.IHostedService>()
                .OfType<HistoryRetentionCleanupService>()
                .Single();

            var deleted = await cleanup.RunCleanupOnceAsync(DateTime.UtcNow);
            Assert.True(deleted >= 1);
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.False(await db.AuditLogs.AnyAsync(a => a.Id == expiredViewId));
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Id == activeViewId));
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Id == permanentMutationId));
        }
    }

    [Fact]
    public async Task SqlServer_Audit_Failure_Rolls_Back_Business_Mutation_Atomically()
    {
        using var failingFactory = _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(new NoOpEmailSender());
                services.RemoveAll<IAuditLogService>();
                services.AddScoped<IAuditLogService, ThrowingAuditLogService>();
            });
        });

        using var scope = failingFactory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var admin = await userManager.FindByEmailAsync("admin@taboor.com");
        var jwt = await tokenService.GenerateAccessToken(admin!);

        var client = failingFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        var roleName = $"RollbackRole-{Guid.NewGuid():N}"[..22];
        var resp = await client.PostAsJsonAsync("/api/platform/roles", new CreateRoleCommand(
            roleName, "Should rollback", []));
        Assert.Equal(HttpStatusCode.InternalServerError, resp.StatusCode);

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Roles.AnyAsync(r => r.Name == roleName));
    }

    [Fact]
    public async Task SqlServer_Concurrent_Retention_AppLock_And_Concurrent_Insertion_Are_Safe()
    {
        Guid expiredId;
        string connStr;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            connStr = db.Database.GetConnectionString()!;
            var expired = AuditLog.Create(
                "admin", "admin@taboor.com", "Admin", "Plan.Viewed", "Plan", "1",
                eventKey: HistoryEventKeys.PlanViewed, actionKey: HistoryActionKeys.View,
                moduleKey: HistoryModuleKeys.Plans, scope: HistoryScope.Platform,
                retentionExpiresAt: DateTime.UtcNow.AddDays(-10));
            expiredId = expired.Id;
            db.AuditLogs.Add(expired);
            await db.SaveChangesAsync();
        }

        // Hold sp_getapplock from a separate SQL connection to simulate another instance running cleanup
        await using (var lockConn = new SqlConnection(connStr))
        {
            await lockConn.OpenAsync();
            await using var tx = await lockConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using var cmd = lockConn.CreateCommand();
            cmd.Transaction = (SqlTransaction)tx;
            cmd.CommandText = "EXEC sp_getapplock @Resource = 'Taboor_HistoryRetentionCleanup', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 0;";
            await cmd.ExecuteNonQueryAsync();

            using var scope = _factory.Services.CreateScope();
            var cleanup = scope.ServiceProvider
                .GetServices<Microsoft.Extensions.Hosting.IHostedService>()
                .OfType<HistoryRetentionCleanupService>()
                .Single();

            var skippedCount = await cleanup.RunCleanupOnceAsync(DateTime.UtcNow);
            Assert.Equal(0, skippedCount);
            await tx.RollbackAsync();
        }

        // Concurrent insertion + cleanup after lock release
        using (var runScope = _factory.Services.CreateScope())
        {
            var cleanup = runScope.ServiceProvider
                .GetServices<Microsoft.Extensions.Hosting.IHostedService>()
                .OfType<HistoryRetentionCleanupService>()
                .Single();
            var auditService = runScope.ServiceProvider.GetRequiredService<IAuditLogService>();

            var insertTask = auditService.WriteAsync(new AuditLogEntry(
                "Plan.Updated", "Plan", "99", ResourceNameSnapshot: "ConcurrentPlan",
                EventKey: HistoryEventKeys.PlanUpdated, ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Plans, Scope: HistoryScope.Platform));
            var cleanupTask = cleanup.RunCleanupOnceAsync(DateTime.UtcNow);

            await Task.WhenAll(insertTask, cleanupTask);
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.False(await db.AuditLogs.AnyAsync(a => a.Id == expiredId));
            Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == "99" && a.ResourceNameSnapshot == "ConcurrentPlan"));
        }
    }

    [Fact]
    public async Task SqlServer_Historical_Records_Survive_Actor_And_Resource_Deletion()
    {
        var client = await CreateAuthenticatedClientAsync("admin@taboor.com");
        var roleName = $"SurviveRole-{Guid.NewGuid():N}"[..20];

        var createResp = await client.PostAsJsonAsync("/api/platform/roles", new CreateRoleCommand(
            roleName, "Will be deleted", []));
        createResp.EnsureSuccessStatusCode();
        var roleId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<Taboor_Application.Features.Roles.DTOs.RoleDetailDto>>(JsonOptions))!.Data!.Id;

        (await client.PatchAsync($"/api/platform/roles/{roleId}/deactivate", null)).EnsureSuccessStatusCode();
        (await client.DeleteAsync($"/api/platform/roles/{roleId}")).EnsureSuccessStatusCode();

        // History survives role deletion and marks deleted resource as non-navigable
        var histResp = await client.GetAsync($"/api/platform/history?search={Uri.EscapeDataString(roleName)}");
        histResp.EnsureSuccessStatusCode();
        var hist = (await histResp.Content.ReadFromJsonAsync<ApiResponse<HistoryPagedResponseDto>>(JsonOptions))!.Data!;
        Assert.Contains(hist.Items, i => i.EventKey == HistoryEventKeys.RoleDeleted && !i.CanNavigateToResource);
    }

    [Fact]
    public async Task SqlServer_Legacy_Migration_Preserves_Payloads_And_Enforces_Strict_Scope_Provenance()
    {
        var dbName = $"Taboor_LegacyHist_{Guid.NewGuid():N}";
        var connStr = $"Server=(localdb)\\mssqllocaldb;Database={dbName};Trusted_Connection=True;MultipleActiveResultSets=true";

        try
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(connStr)
                .Options;

            await using var db = new ApplicationDbContext(options);
            var migrator = db.Database.GetService<IMigrator>();
            await migrator.MigrateAsync("20261208145356_AddPlanPricingAndSubscriptionSnapshots");

            var userAuditId = Guid.NewGuid();
            var planSubId = Guid.NewGuid();
            var ambiguousTenantId = Guid.NewGuid();
            var ambiguousBranchSubId = Guid.NewGuid();
            var unknownLegacyId = Guid.NewGuid();
            var fixedCreatedAt = new DateTime(2026, 10, 15, 12, 30, 0, DateTimeKind.Utc);

            await db.Database.ExecuteSqlRawAsync(@"
INSERT INTO [AuditLogs] ([Id], [ActorUserId], [ActorEmailSnapshot], [ActorNameSnapshot], [Action], [EntityType], [EntityId], [TargetUserId], [PreviousValuesJson], [NewValuesJson], [MetadataJson], [IpAddress], [CorrelationId], [Outcome], [CreatedAt])
VALUES
({0}, 'u-leg-1', 'admin@taboor.com', 'Legacy Admin', 'User.Created', 'User', 'u-99', 'u-99', NULL, '{{""email"":""u@x.com""}}', NULL, '1.1.1.1', 'c1', 'Success', {5}),
({1}, 'u-leg-1', 'admin@taboor.com', 'Legacy Admin', 'Subscription.PlanChanged', 'Plan', '2', NULL, '{{""planId"":1}}', '{{""planId"":2}}', NULL, '1.1.1.1', 'c2', 'Success', {5}),
({2}, 't-leg-1', 'owner@tenant.com', 'Tenant Owner', 'Tenant.Updated', 'Tenant', 't-1', NULL, NULL, '{{""name"":""Private""}}', NULL, '2.2.2.2', 'c3', 'Success', {5}),
({3}, 't-leg-1', 'owner@tenant.com', 'Tenant Owner', 'Subscription.PlanChanged', 'Branch', 'b-1', NULL, NULL, '{{""x"":1}}', NULL, '2.2.2.2', 'c4', 'Success', {5}),
({4}, 'x-leg-1', 'x@y.com', 'Unknown', 'Legacy.CustomEvent', 'Custom', 'c-1', NULL, NULL, NULL, NULL, '3.3.3.3', 'c5', 'Success', {5});",
                userAuditId, planSubId, ambiguousTenantId, ambiguousBranchSubId, unknownLegacyId, fixedCreatedAt);

            // Apply AddHistoryAndAuditLogsInfrastructure migration
            await db.Database.MigrateAsync();

            var rows = await db.AuditLogs.AsNoTracking().ToDictionaryAsync(a => a.Id);
            Assert.Equal(5, rows.Count);

            // Preserved IDs, timestamps, actors, and payloads
            Assert.Equal(fixedCreatedAt, rows[userAuditId].CreatedAt);
            Assert.Equal("Legacy Admin", rows[userAuditId].ActorNameSnapshot);
            Assert.Contains("u@x.com", rows[userAuditId].NewValuesJson);

            // Known provenance -> Platform (1)
            Assert.Equal(HistoryScope.Platform, rows[userAuditId].Scope);
            Assert.Equal(HistoryEventKeys.UserCreated, rows[userAuditId].EventKey);
            Assert.Equal(HistoryScope.Platform, rows[planSubId].Scope);
            Assert.Equal(HistoryEventKeys.SubscriptionPlanChanged, rows[planSubId].EventKey);

            // Ambiguous Tenant.*, non-Plan Subscription.*, and Unknown -> stay Unknown (0)
            Assert.Equal(HistoryScope.Unknown, rows[ambiguousTenantId].Scope);
            Assert.Equal(HistoryScope.Unknown, rows[ambiguousBranchSubId].Scope);
            Assert.Equal(HistoryScope.Unknown, rows[unknownLegacyId].Scope);
        }
        finally
        {
            await using var dropConn = new SqlConnection("Server=(localdb)\\mssqllocaldb;Database=master;Trusted_Connection=True;");
            await dropConn.OpenAsync();
            await using var cmd = dropConn.CreateCommand();
            cmd.CommandText = $"IF DB_ID('{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END";
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private sealed class ThrowingAuditLogService : IAuditLogService
    {
        public Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated SQL audit failure.");

        public Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated SQL audit failure.");
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var user = await userManager.FindByEmailAsync(email)
            ?? throw new InvalidOperationException($"User '{email}' was not found.");
        var jwt = await tokenService.GenerateAccessToken(user);

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    private sealed class NoOpEmailSender : IEmailSender
    {
        public Task SendEmailAsync(string email, string subject, string htmlMessage, string? plainTextMessage = null)
            => Task.CompletedTask;
    }
}
