using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Taboor.Tests.TestInfrastructure;
using Taboor_API.Controllers;
using Taboor_Application.Common;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Plans.Commands.CreatePlan;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Application.Features.Subscriptions.Options;
using Taboor_Application.Features.Tenants.Commands.CreateTenant;
using Taboor_Application.Features.Tenants.Requests;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services;
using Xunit;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class SqlServerSubscriptionsIntegrationTests : IAsyncLifetime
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
        _factory = _baseFactory.WithWebHostBuilder(_ => { });
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _baseFactory.DisposeAsync();
    }

    private async Task<HttpClient> CreateAdminClientAsync()
    {
        var client = _factory.CreateClient();
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var admin = await userManager.FindByEmailAsync("admin@taboor.com")
            ?? throw new InvalidOperationException("Seeded admin not found.");
        var jwt = await tokenService.GenerateAccessToken(admin);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    [Fact]
    public async Task Fresh_And_Legacy_Migrations_Backfill_PlanNameSnapshot_And_WasTrial_Safely()
    {
        var legacyDbName = $"Taboor_Legacy_Sub_{Guid.NewGuid():N}";
        var masterCs = "Server=(localdb)\\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True;";
        var legacyCs = $"Server=(localdb)\\MSSQLLocalDB;Database={legacyDbName};Trusted_Connection=True;TrustServerCertificate=True;";

        await using var conn = new SqlConnection(masterCs);
        await conn.OpenAsync();
        await using (var createCmd = conn.CreateCommand())
        {
            createCmd.CommandText = $"CREATE DATABASE [{legacyDbName}]";
            await createCmd.ExecuteNonQueryAsync();
        }

        try
        {
            var optionsBuilder = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(legacyCs);

            await using var db = new ApplicationDbContext(optionsBuilder.Options);
            // Migrate up to Phase 5 (just before Phase 6)
            await db.Database.MigrateAsync("20261209185710_AddTenantsManagementPhase5");

            // Seed legacy Plan, Tenant, and Trial TenantSubscription using raw SQL (pre-Phase 6 columns)
            var planName = "Legacy Gold";
            var tenantId = Guid.NewGuid();
            var subId = Guid.NewGuid();
            await db.Database.ExecuteSqlRawAsync(@"
                INSERT INTO Plans (Name, Description, IsActive, CreatedAt, ConcurrencyStamp)
                VALUES ({0}, N'Legacy', 1, GETUTCDATE(), N'c1');
                DECLARE @planId INT = SCOPE_IDENTITY();
                INSERT INTO Tenants (Id, Name, Slug, Category, CreationSource, Status, IsDeleted, CountryCode, DefaultLanguage, TimeZone, Currency, ContactEmail, ContactPhone, ConcurrencyStamp, CreatedAt)
                VALUES ({1}, N'Legacy Co', N'legacy-co', N'Retail', N'PlatformAdmin', N'Active', 0, N'EG', N'ar', N'Africa/Cairo', N'EGP', N'l@co.eg', N'01000000000', N'c2', GETUTCDATE());
                INSERT INTO TenantSubscriptions (Id, TenantId, PlanId, AgreedPrice, Currency, BillingCycle, TermsCapturedAt, Status, StartDate, EndDate, TrialEndsAt, AutoRenew, CreatedAt, ConcurrencyStamp)
                VALUES ({2}, {1}, @planId, 250.00, N'EGP', 1, GETUTCDATE(), N'Trialing', GETUTCDATE(), DATEADD(DAY, 14, GETUTCDATE()), DATEADD(DAY, 14, GETUTCDATE()), 0, GETUTCDATE(), N'c3');
            ", planName, tenantId, subId);

            // Apply Phase 6 migration on top of legacy schema
            await db.Database.MigrateAsync();

            var migratedSub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(planName, migratedSub.PlanNameSnapshot);
            Assert.True(migratedSub.WasTrial);
            Assert.False(migratedSub.CancelAtPeriodEnd);
        }
        finally
        {
            await using var dropCmd = conn.CreateCommand();
            dropCmd.CommandText = $"ALTER DATABASE [{legacyDbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{legacyDbName}];";
            await dropCmd.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task Concurrent_CreateSubscription_And_LifecycleSweeper_Enforce_SqlServer_Invariants()
    {
        using var admin = await CreateAdminClientAsync();
        var planResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"SqlPlan-{Guid.NewGuid():N}"[..24], "SQL Plan", true,
            [new PlanPriceInput(BillingCycle.Monthly, 400m, "EGP", true)],
            new PlanLimitsInput(2, 5, 3, 5, 3, 2, 2, 100, 50)));
        var plan = (await planResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var ownerId = string.Empty;
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var owner = new ApplicationUser
            {
                UserName = $"sqlown-{Guid.NewGuid():N}@taboor.com",
                Email = $"sqlown-{Guid.NewGuid():N}@taboor.com",
                FullName = "SQL Owner",
                PhoneNumber = "+201055544433",
                EmailConfirmed = true,
                IsActivated = true,
                CreatedAt = DateTime.UtcNow
            };
            await userManager.CreateAsync(owner, "Taboor@123456!");
            await userManager.AddToRoleAsync(owner, SD.Business);
            ownerId = owner.Id;
        }

        var tResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "SQL Sub Co", null, "sqlsub@co.eg", "01055544433", null,
            null, null, null, null, null, Category: BusinessCategory.Retail,
            ExistingOwnerUserId: ownerId, AssignSubscription: false));
        var tenantId = (await tResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        // 1. Concurrent CreateSubscription -> exactly 1 succeeds, others return Conflict
        var createTasks = Enumerable.Range(0, 5).Select(_ =>
            admin.PostAsJsonAsync("/api/platform/subscriptions",
                new CreatePlatformSubscriptionRequest(tenantId, plan.Id, IsTrial: false, BillingCycle: BillingCycle.Monthly)));
        var createResults = await Task.WhenAll(createTasks);
        Assert.Equal(1, createResults.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(4, createResults.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        var subId = (await createResults.First(r => r.StatusCode == HttpStatusCode.Created)
            .Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        // 1b. Concurrent Renew with same ExpectedConcurrencyStamp -> exactly 1 succeeds, others return Conflict (never extends twice)
        var initialStamp = string.Empty;
        using (var stampScope = _factory.Services.CreateScope())
        {
            var db = stampScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            initialStamp = (await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId)).ConcurrencyStamp;
        }
        var renewTasks = Enumerable.Range(0, 5).Select(_ =>
            admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
                new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: initialStamp)));
        var renewResults = await Task.WhenAll(renewTasks);
        Assert.Equal(1, renewResults.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(4, renewResults.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        // 2. Make subscription expired & run 4 concurrent SubscriptionLifecycleBackgroundService sweeps -> sp_getapplock ensures exactly 1 transition
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.TenantSubscriptions
                .Where(s => s.Id == subId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.EndDate, DateTime.UtcNow.AddMinutes(-10)));
        }

        var scopeFactory = _factory.Services.GetRequiredService<IServiceScopeFactory>();
        var sweepResults = new ConcurrentBag<int>();
        await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            var svc = new SubscriptionLifecycleBackgroundService(
                scopeFactory,
                MsOptions.Create(new SubscriptionLifecycleOptions()),
                NullLogger<SubscriptionLifecycleBackgroundService>.Instance);
            sweepResults.Add(await svc.RunLifecycleSweepOnceAsync(DateTime.UtcNow));
        }));

        Assert.Equal(1, sweepResults.Sum());

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Expired, sub.Status);
            var expireAuditCount = await db.AuditLogs.CountAsync(a =>
                a.EntityType == "TenantSubscription" && a.EntityId == subId.ToString() && a.EventKey == "subscriptions.expired");
            Assert.Equal(1, expireAuditCount);
        }
    }
}
