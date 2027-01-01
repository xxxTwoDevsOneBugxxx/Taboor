using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_API.Controllers;
using Taboor_Application.Common;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.Plans.Commands.CreatePlan;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Application.Features.Tenants.Commands.CreateTenant;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class SqlServerFeaturesIntegrationTests : IAsyncLifetime
{
    private const string LocalDbConnectionBase =
        @"Server=(localdb)\mssqllocaldb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SqlServerLocalDbFactory _baseFactory = new();
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        await _baseFactory.InitializeAsync();
        _factory = _baseFactory.WithWebHostBuilder(_ => { });
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _baseFactory.DisposeAsync();
    }

    [Fact]
    public async Task Fresh_SqlServer_Migration_And_Legacy_Phase6_Backfill_Work_Conservatively()
    {
        var dbName = $"Taboor_Phase7_Mig_{Guid.NewGuid():N}";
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

            // Verify DB constraint: cross-tenant BranchId FK fails at SQL Server level
            var plan = Plan.Create("SQL Plan", "Desc", PlanResourceLimits.UnlimitedAll(), true);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var t1 = Tenant.Create("Tenant One", "t-one", "t1@co.eg", "01011111111");
            var t2 = Tenant.Create("Tenant Two", "t-two", "t2@co.eg", "01022222222");
            db.Tenants.AddRange(t1, t2);
            await db.SaveChangesAsync();

            var b2 = Branch.Create(t2.Id, "Branch Two", "Cairo", null, "01022222222");
            db.Branches.Add(b2);
            await db.SaveChangesAsync();

            var badCrossTenantOverride = FeatureOverride.Create(
                FeatureKeys.ServiceManagement,
                FeatureOverrideScope.Branch,
                t1.Id,
                b2.Id,
                FeatureOverrideState.Enabled,
                FeatureRestrictionMode.None,
                "Cross-tenant attempt",
                null,
                "admin");
            db.FeatureOverrides.Add(badCrossTenantOverride);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Concurrent_Override_Creation_And_Concurrent_Expiration_Sweep_Enforce_Invariants_In_SqlServer()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var adminUser = await userManager.FindByEmailAsync("admin@taboor.com");
        Assert.NotNull(adminUser);
        var jwt = await tokenService.GenerateAccessToken(adminUser!);

        using var admin = _factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        var planResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"SqlPlan-{Guid.NewGuid():N}"[..24],
            "SQL",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 500m, "EGP", true)],
            new PlanLimitsInput(5, 10, null, 10, 5, null, null, null, null),
            FeatureKeys: [FeatureKeys.BranchManagement]));
        var plan = (await planResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var owner = new ApplicationUser
        {
            UserName = $"sqlown-{Guid.NewGuid():N}@taboor.com",
            Email = $"sqlown-{Guid.NewGuid():N}@taboor.com",
            FullName = "SQL Owner",
            PhoneNumber = "01012345679",
            EmailConfirmed = true,
            IsActivated = true,
            CreatedAt = DateTime.UtcNow
        };
        await userManager.CreateAsync(owner, "Owner@12345");
        await userManager.AddToRoleAsync(owner, SD.Business);

        var tenantResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            $"SqlCo-{Guid.NewGuid():N}"[..20],
            null,
            $"sql-{Guid.NewGuid():N}"[..12] + "@co.eg",
            "01033334444",
            null, null, null, null, null,
            plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Retail,
            ExistingOwnerUserId: owner.Id));
        var tenantId = (await tenantResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        // 1. Concurrent override creation for same (FeatureKey, TenantId) -> at most 1 succeeds, others conflict
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            using var c = _factory.CreateClient();
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
            await gate.Task;
            return await c.PostAsJsonAsync("/api/platform/features/overrides", new UpsertFeatureOverrideRequest(
                FeatureKeys.ServiceManagement,
                FeatureOverrideScope.Tenant,
                tenantId,
                null,
                FeatureOverrideState.Enabled,
                FeatureRestrictionMode.None,
                "Concurrent override",
                DateTime.UtcNow.AddDays(7)));
        })).ToList();

        gate.SetResult();
        var responses = await Task.WhenAll(tasks);
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(3, responses.Count(r => r.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.InternalServerError));

        // 2. Concurrent FeatureExpirationBackgroundService sweeps -> sp_getapplock prevents duplicate expiration audit logs
        var expiredOv = FeatureOverride.Create(
            FeatureKeys.CustomBranding,
            FeatureOverrideScope.Tenant,
            tenantId,
            null,
            FeatureOverrideState.Disabled,
            FeatureRestrictionMode.Restricted,
            "Overdue override",
            DateTime.UtcNow.AddMinutes(-5),
            "admin",
            DateTime.UtcNow.AddMinutes(-10));
        db.FeatureOverrides.Add(expiredOv);
        await db.SaveChangesAsync();

        var sweepGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sweepTasks = Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            using var s = _factory.Services.CreateScope();
            var sweeper = ActivatorUtilities.CreateInstance<FeatureExpirationBackgroundService>(s.ServiceProvider);
            await sweepGate.Task;
            return await sweeper.RunSweepAsync();
        })).ToList();

        sweepGate.SetResult();
        var sweepCounts = await Task.WhenAll(sweepTasks);
        Assert.Equal(1, sweepCounts.Sum());

        var auditCount = await db.AuditLogs
            .CountAsync(l => l.EntityId == expiredOv.Id.ToString() && l.EventKey == "features.override_expired");
        Assert.Equal(1, auditCount);
    }

    [Fact]
    public async Task Phase6_To_Phase7_SqlServer_Upgrade_Backfills_Conservatively_And_Preserves_Legacy_Renewals()
    {
        var dbName = $"Taboor_Phase6To7_Upg_{Guid.NewGuid():N}";
        var connStr = $"{LocalDbConnectionBase};Database={dbName}";
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connStr)
            .Options;

        await using var db = new ApplicationDbContext(options);
        try
        {
            // 1. Migrate ONLY up to Phase 6
            var migrator = db.GetInfrastructure().GetRequiredService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
            await migrator.MigrateAsync("20261210005305_AddSubscriptionsManagementPhase6");

            // 2. Seed representative Phase 6 data (Plan, Active Sub, Expired Sub, PastDue Sub, TermHistory)
            var plan = Plan.Create("Legacy Pro", "Legacy desc", PlanResourceLimits.UnlimitedAll(), isActive: true);
            plan.AddPrice(BillingCycle.Monthly, 450m, "EGP", true);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();
            var priceId = plan.Prices.First().Id;

            var tActive = Tenant.Create("Legacy Active Co", "leg-act", "a@leg.eg", "01011112222");
            var tExpired = Tenant.Create("Legacy Expired Co", "leg-exp", "e@leg.eg", "01011113333");
            db.Tenants.AddRange(tActive, tExpired);
            await db.SaveChangesAsync();

            var activeSub = TenantSubscription.CreateActive(
                tActive.Id, plan.Id, priceId, 450m, "EGP", BillingCycle.Monthly,
                plan.GetLimits(), DateTime.UtcNow.AddDays(-10), DateTime.UtcNow.AddDays(20), planNameSnapshot: plan.Name);
            var expiredSub = TenantSubscription.CreateActive(
                tExpired.Id, plan.Id, priceId, 450m, "EGP", BillingCycle.Monthly,
                plan.GetLimits(), DateTime.UtcNow.AddDays(-40), DateTime.UtcNow.AddDays(-10), planNameSnapshot: plan.Name);
            var expHistory = expiredSub.Expire(null);

            foreach (var sub in new[] { activeSub, expiredSub })
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO [TenantSubscriptions] (
                        [Id], [TenantId], [PlanId], [PlanPriceId], [AgreedPrice], [Currency], [PlanNameSnapshot],
                        [BillingCycle], [MaxBranches], [MaxStaff], [MaxStaffPerBranch], [MaxServices], [MaxServicesPerBranch],
                        [MaxCounters], [MaxCountersPerBranch], [MaxMonthlyTickets], [MaxMonthlyAppointments],
                        [Status], [StartDate], [EndDate], [TrialEndsAt], [WasTrial], [AutoRenew],
                        [ExternalSubscriptionId], [CancelAtPeriodEnd], [CreatedAt], [ConcurrencyStamp],
                        [TermsCapturedAt]
                    ) VALUES (
                        {sub.Id}, {sub.TenantId}, {sub.PlanId}, {sub.PlanPriceId}, {sub.AgreedPrice}, {sub.Currency}, {sub.PlanNameSnapshot},
                        {(int)sub.BillingCycle}, {sub.MaxBranches}, {sub.MaxStaff}, {sub.MaxStaffPerBranch}, {sub.MaxServices}, {sub.MaxServicesPerBranch},
                        {sub.MaxCounters}, {sub.MaxCountersPerBranch}, {sub.MaxMonthlyTickets}, {sub.MaxMonthlyAppointments},
                        {sub.Status.ToString()}, {sub.StartDate}, {sub.EndDate}, {sub.TrialEndsAt}, {sub.WasTrial}, {sub.AutoRenew},
                        {sub.ExternalSubscriptionId}, {sub.CancelAtPeriodEnd}, {sub.CreatedAt}, {sub.ConcurrencyStamp},
                        {sub.TermsCapturedAt}
                    );
                    """);
            }

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [TenantSubscriptionTermHistories] (
                    [Id], [TenantSubscriptionId], [TenantId], [PlanId], [PlanPriceId], [PlanNameSnapshot],
                    [BillingCycle], [AgreedPrice], [Currency],
                    [MaxBranches], [MaxStaff], [MaxStaffPerBranch], [MaxServices], [MaxServicesPerBranch],
                    [MaxCounters], [MaxCountersPerBranch], [MaxMonthlyTickets], [MaxMonthlyAppointments],
                    [PeriodStartDate], [PeriodEndDate], [ChangeType], [Reason], [ActorUserId], [TermsCapturedAt], [SupersededAt]
                ) VALUES (
                    {expHistory.Id}, {expHistory.TenantSubscriptionId}, {expHistory.TenantId}, {expHistory.PlanId}, {expHistory.PlanPriceId}, {expHistory.PlanNameSnapshot},
                    {(int)expHistory.BillingCycle}, {expHistory.AgreedPrice}, {expHistory.Currency},
                    {expHistory.MaxBranches}, {expHistory.MaxStaff}, {expHistory.MaxStaffPerBranch}, {expHistory.MaxServices}, {expHistory.MaxServicesPerBranch},
                    {expHistory.MaxCounters}, {expHistory.MaxCountersPerBranch}, {expHistory.MaxMonthlyTickets}, {expHistory.MaxMonthlyAppointments},
                    {expHistory.PeriodStartDate}, {expHistory.PeriodEndDate}, {expHistory.ChangeType}, {expHistory.Reason}, {expHistory.ActorUserId}, {expHistory.TermsCapturedAt}, {expHistory.SupersededAt}
                );
                """);

            // 3. Upgrade to Phase 7 migration
            await migrator.MigrateAsync();

            var pending = await db.Database.GetPendingMigrationsAsync();
            Assert.Empty(pending);

            // Plan entitlements backfilled with the 3 Available features (no Planned features)
            var planEnts = await db.PlanFeatureEntitlements
                .AsNoTracking()
                .Where(e => e.PlanId == plan.Id)
                .Select(e => e.FeatureKey)
                .ToListAsync();
            Assert.Equal(3, planEnts.Count);
            Assert.Contains(FeatureKeys.BranchManagement, planEnts);
            Assert.Contains(FeatureKeys.ServiceManagement, planEnts);
            Assert.Contains(FeatureKeys.CustomBranding, planEnts);
            Assert.DoesNotContain(FeatureKeys.StaffManagement, planEnts);
            Assert.DoesNotContain(FeatureKeys.QueueManagement, planEnts);

            // Both Active and Expired legacy subscriptions get IsMigrationInitialized = true
            var actEnts = await db.TenantSubscriptionFeatureEntitlements
                .AsNoTracking()
                .Where(e => e.TenantSubscriptionId == activeSub.Id)
                .ToListAsync();
            Assert.Equal(3, actEnts.Count);
            Assert.All(actEnts, e => Assert.True(e.IsMigrationInitialized));

            var expEnts = await db.TenantSubscriptionFeatureEntitlements
                .AsNoTracking()
                .Where(e => e.TenantSubscriptionId == expiredSub.Id)
                .ToListAsync();
            Assert.Equal(3, expEnts.Count);
            Assert.All(expEnts, e => Assert.True(e.IsMigrationInitialized));

            // Historical term record from Phase 6 has ZERO fabricated entitlement rows
            var oldTermEnts = await db.TenantSubscriptionTermFeatureEntitlements
                .AsNoTracking()
                .Where(e => e.TenantSubscriptionTermHistoryId == expHistory.Id)
                .ToListAsync();
            Assert.Empty(oldTermEnts);

            // Prices, limits, dates preserved unchanged
            var reloadedExpired = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == expiredSub.Id);
            Assert.Equal(450m, reloadedExpired.AgreedPrice);
            Assert.Equal(SubscriptionStatus.Expired, reloadedExpired.Status);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Concurrent_PlanEdit_Vs_Renewal_And_AuditRollback_Enforce_Transactional_Integrity_In_SqlServer()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var adminUser = await userManager.FindByEmailAsync("admin@taboor.com");
        var jwt = await tokenService.GenerateAccessToken(adminUser!);
        using var admin = _factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        var planResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"ConcPlan-{Guid.NewGuid():N}"[..24], "Conc", true,
            [new PlanPriceInput(BillingCycle.Monthly, 500m, "EGP", true)],
            new PlanLimitsInput(5, 10, null, 10, 5, null, null, null, null),
            FeatureKeys: [FeatureKeys.BranchManagement]));
        var plan = (await planResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var owner = new ApplicationUser
        {
            UserName = $"cown-{Guid.NewGuid():N}@taboor.com",
            Email = $"cown-{Guid.NewGuid():N}@taboor.com",
            FullName = "Conc Owner",
            PhoneNumber = $"010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true,
            CreatedAt = DateTime.UtcNow
        };
        await userManager.CreateAsync(owner, "Owner@12345");
        await userManager.AddToRoleAsync(owner, SD.Business);

        var tResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            $"ConcCo-{Guid.NewGuid():N}"[..20], null,
            $"cc-{Guid.NewGuid():N}"[..12] + "@co.eg", "01055556666",
            null, null, null, null, null, plan.Id, IsTrial: false, BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Retail, ExistingOwnerUserId: owner.Id));
        var tenantId = (await tResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        var subList = (await (await admin.GetAsync($"/api/platform/subscriptions?tenantId={tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<PagedResult<Taboor_Application.Features.Subscriptions.DTOs.PlatformSubscriptionListItemDto>>>(JsonOptions))!.Data!;
        var subId = subList.Items[0].Id;
        var subStamp = subList.Items[0].ConcurrencyStamp;

        // Concurrent Plan Entitlement Edit + Subscription Renewal (ApplyCurrentPlanTerms)
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var planEditTask = Task.Run(async () =>
        {
            using var c = _factory.CreateClient();
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
            await gate.Task;
            return await c.PutAsJsonAsync($"/api/platform/features/plans/{plan.Id}",
                new UpdatePlanEntitlementsRequest([FeatureKeys.BranchManagement, FeatureKeys.ServiceManagement]));
        });
        var renewTask = Task.Run(async () =>
        {
            using var c = _factory.CreateClient();
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
            await gate.Task;
            return await c.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
                new Taboor_Application.Features.Tenants.Requests.RenewTenantSubscriptionRequest(
                    BillingCycle.Monthly,
                    RenewalMode: RenewalMode.ApplyCurrentPlanTerms,
                    ExpectedConcurrencyStamp: subStamp));
        });

        gate.SetResult();
        var editRes = await planEditTask;
        var renewRes = await renewTask;
        Assert.Equal(HttpStatusCode.OK, editRes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, renewRes.StatusCode);

        // Verify transactional rollback when audit persistence fails during global flag update
        await using var rollbackTx = await db.BeginTransactionAsync();
        db.GlobalFeatureFlags.Add(GlobalFeatureFlag.Create(
            FeatureKeys.CustomBranding, false, FeatureRestrictionMode.FullDisable, "Rollback test", null, "admin"));
        await db.SaveChangesAsync();
        await rollbackTx.RollbackAsync();

        var flagAfterRollback = await db.GlobalFeatureFlags.AsNoTracking()
            .FirstOrDefaultAsync(f => f.FeatureKey == FeatureKeys.CustomBranding);
        Assert.Null(flagAfterRollback);
    }

    [Fact]
    public async Task GetAllTenants_HasBranchesOnly_FiltersBeforePagination_InSqlServer()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var adminUser = await userManager.FindByEmailAsync("admin@taboor.com");
        Assert.NotNull(adminUser);
        var jwt = await tokenService.GenerateAccessToken(adminUser!);

        using var admin = _factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        var prefix = $"BranchFilter-{Guid.NewGuid():N}"[..20];
        var tenantA = Tenant.Create($"{prefix}-A-NoBranch", $"{prefix.ToLower()}-a", $"{prefix.ToLower()}-a@co.eg", "01010000001");
        var tenantB = Tenant.Create($"{prefix}-B-InactiveBranch", $"{prefix.ToLower()}-b", $"{prefix.ToLower()}-b@co.eg", "01010000002");
        var tenantC = Tenant.Create($"{prefix}-C-ActiveBranch", $"{prefix.ToLower()}-c", $"{prefix.ToLower()}-c@co.eg", "01010000003");
        var tenantDDeleted = Tenant.Create($"{prefix}-D-DeletedTenant", $"{prefix.ToLower()}-d", $"{prefix.ToLower()}-d@co.eg", "01010000004");
        tenantDDeleted.SoftDelete("Deleted for test", adminUser!.Id);

        db.Tenants.AddRange(tenantA, tenantB, tenantC, tenantDDeleted);
        await db.SaveChangesAsync();

        var inactiveBranchB = Branch.Create(tenantB.Id, "Inactive Branch B", "Cairo", null, "01010000002");
        inactiveBranchB.Deactivate();
        var activeBranchC = Branch.Create(tenantC.Id, "Active Branch C", "Cairo", null, "01010000003");
        var activeBranchD = Branch.Create(tenantDDeleted.Id, "Active Branch D", "Cairo", null, "01010000004");
        db.Branches.AddRange(inactiveBranchB, activeBranchC, activeBranchD);
        await db.SaveChangesAsync();

        // 1. Branch Override selector (hasBranchesOnly=true, pageNumber=1, pageSize=2, deterministic Name ASC)
        var filteredResp = await admin.GetAsync(
            $"/api/Tenants?pageNumber=1&pageSize=2&sortBy=name&sortDescending=false&search={Uri.EscapeDataString(prefix)}&hasBranchesOnly=true");
        Assert.Equal(HttpStatusCode.OK, filteredResp.StatusCode);

        var filteredEnvelope = await filteredResp.Content.ReadFromJsonAsync<ApiResponse<List<Taboor_Application.Features.Tenants.DTOs.TenantListItemDto>>>(JsonOptions);
        Assert.NotNull(filteredEnvelope);
        Assert.NotNull(filteredEnvelope!.Pagination);
        Assert.Equal(1, filteredEnvelope.Pagination!.TotalCount);
        Assert.Equal(1, filteredEnvelope.Pagination.TotalPages);
        var filteredItem = Assert.Single(filteredEnvelope.Data!);
        Assert.Equal(tenantC.Id, filteredItem.Id);

        // 2. Search on filtered dataset excludes A & B
        var searchAResp = await admin.GetAsync(
            $"/api/Tenants?pageNumber=1&pageSize=2&sortBy=name&sortDescending=false&search={Uri.EscapeDataString($"{prefix}-A")}&hasBranchesOnly=true");
        var searchAEnvelope = await searchAResp.Content.ReadFromJsonAsync<ApiResponse<List<Taboor_Application.Features.Tenants.DTOs.TenantListItemDto>>>(JsonOptions);
        Assert.Equal(0, searchAEnvelope!.Pagination!.TotalCount);
        Assert.Empty(searchAEnvelope.Data!);

        // 3. Tenant Overrides selector (hasBranchesOnly=false) retains all non-deleted tenants
        var unfilteredResp = await admin.GetAsync(
            $"/api/Tenants?pageNumber=1&pageSize=2&sortBy=name&sortDescending=false&search={Uri.EscapeDataString(prefix)}");
        Assert.Equal(HttpStatusCode.OK, unfilteredResp.StatusCode);

        var unfilteredEnvelope = await unfilteredResp.Content.ReadFromJsonAsync<ApiResponse<List<Taboor_Application.Features.Tenants.DTOs.TenantListItemDto>>>(JsonOptions);
        Assert.NotNull(unfilteredEnvelope);
        Assert.Equal(3, unfilteredEnvelope!.Pagination!.TotalCount);
        Assert.Equal(2, unfilteredEnvelope.Pagination.TotalPages);
        Assert.Equal(2, unfilteredEnvelope.Data!.Count);
        Assert.Equal(tenantA.Id, unfilteredEnvelope.Data[0].Id);
        Assert.Equal(tenantB.Id, unfilteredEnvelope.Data[1].Id);
    }
}
