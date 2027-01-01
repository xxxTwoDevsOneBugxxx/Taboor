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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor_API.Controllers;
using Taboor_Application.Common;
using Taboor_Application.Features.Branches.Commands.CreateBranch;
using Taboor_Application.Features.Branches.DTOs;
using Taboor_Application.Features.Plans.Commands.CreatePlan;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Application.Features.Tenants.Commands.CreateTenant;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class SqlServerPlansIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly SqlServerLocalDbFactory _baseFactory = new();
    private readonly NoOpEmailSender _emailCapture = new();
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        await _baseFactory.InitializeAsync();
        _factory = _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(_emailCapture);
            });
        });
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _baseFactory.DisposeAsync();
    }

    [Fact]
    public async Task Concurrent_CreatePlan_With_Same_Name_Allows_Only_One_Success()
    {
        using var c1 = await CreateAdminClientAsync();
        using var c2 = await CreateAdminClientAsync();

        var planName = $"Concurrent-{Guid.NewGuid():N}"[..24];
        var cmd = new CreatePlanCommand(
            planName,
            "Race test",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 200m, "EGP", true)],
            new PlanLimitsInput(2, 5, 5, 5, 5, 2, 2, 100, 50));

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var t1 = Task.Run(async () => { await gate.Task; return await c1.PostAsJsonAsync("/api/Plans", cmd); });
        var t2 = Task.Run(async () => { await gate.Task; return await c2.PostAsJsonAsync("/api/Plans", cmd); });
        gate.SetResult();

        var results = await Task.WhenAll(t1, t2);
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Concurrent_Plan_Updates_Enforce_Optimistic_ConcurrencyStamp()
    {
        using var c1 = await CreateAdminClientAsync();
        using var c2 = await CreateAdminClientAsync();

        var createResp = await c1.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"StampRace-{Guid.NewGuid():N}"[..24],
            "Initial",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 150m, "EGP", true)],
            new PlanLimitsInput(1, 5, 5, 5, 5, 2, 2, 100, 50)));
        var plan = (await createResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var r1 = new UpdatePlanRequest(plan.Name, "Edit 1", null, null, plan.ConcurrencyStamp);
        var r2 = new UpdatePlanRequest(plan.Name, "Edit 2", null, null, plan.ConcurrencyStamp);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var t1 = Task.Run(async () => { await gate.Task; return await c1.PutAsJsonAsync($"/api/Plans/{plan.Id}", r1); });
        var t2 = Task.Run(async () => { await gate.Task; return await c2.PutAsJsonAsync($"/api/Plans/{plan.Id}", r2); });
        gate.SetResult();

        var results = await Task.WhenAll(t1, t2);
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Concurrent_Delete_Vs_TenantSubscription_Assignment_Maintains_Consistency()
    {
        using var c1 = await CreateAdminClientAsync();
        using var c2 = await CreateAdminClientAsync();

        var createResp = await c1.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"DelRace-{Guid.NewGuid():N}"[..24],
            "Delete vs subscribe",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 200m, "EGP", true)],
            new PlanLimitsInput(1, 5, 5, 5, 5, 2, 2, 100, 50)));
        var plan = (await createResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;
        await c1.PatchAsync($"/api/Plans/{plan.Id}/deactivate", null);

        var slug = $"delrace-{Guid.NewGuid():N}"[..16];
        var tenantCmd = new CreateTenantCommand(
            "Race Clinic",
            slug,
            $"{slug}@taboor.com",
            "01012345678",
            null,
            "Race Owner",
            $"owner-{slug}@taboor.com",
            "01012345679",
            "Owner",
            plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tDelete = Task.Run(async () => { await gate.Task; return await c1.DeleteAsync($"/api/Plans/{plan.Id}"); });
        var tSub = Task.Run(async () => { await gate.Task; return await c2.PostAsJsonAsync("/api/Tenants", tenantCmd); });
        gate.SetResult();

        var delResp = await tDelete;
        var subResp = await tSub;

        // Plan is inactive so CreateTenant rejects inactive plan OR delete succeeds first;
        // either way, DB must never hold an orphaned subscription referencing a deleted plan.
        Assert.False(delResp.IsSuccessStatusCode && subResp.IsSuccessStatusCode);
    }

    [Fact]
    public async Task Legacy_Schema_To_New_Migration_Backfills_PlanPrices_And_SubscriptionSnapshots()
    {
        var dbName = $"Taboor_LegacyMigVerify_{Guid.NewGuid():N}"[..36];
        var masterConn = "Server=(localdb)\\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True;";
        var testConn = $"Server=(localdb)\\MSSQLLocalDB;Database={dbName};Trusted_Connection=True;TrustServerCertificate=True;";

        await using (var master = new SqlConnection(masterConn))
        {
            await master.OpenAsync();
            await using var cmd = master.CreateCommand();
            cmd.CommandText = $"CREATE DATABASE [{dbName}];";
            await cmd.ExecuteNonQueryAsync();
        }

        try
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(testConn)
                .Options;

            // 1. Migrate to the previous migration before AddPlanPricingAndSubscriptionSnapshots
            await using (var db = new ApplicationDbContext(options))
            {
                var migrator = db.Database.GetInfrastructure()
                    .GetRequiredService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
                await migrator.MigrateAsync("20261207181557_AddUsersManagementAndAuditLogs");
            }

            // 2. Insert legacy Plan + Tenant + TenantSubscription rows directly into legacy columns
            int legacyPlanId;
            Guid legacyTenantId = Guid.NewGuid();
            Guid legacySubId = Guid.NewGuid();
            await using (var conn = new SqlConnection(testConn))
            {
                await conn.OpenAsync();
                await using var insertCmd = conn.CreateCommand();
                insertCmd.CommandText = """
                    INSERT INTO Plans (Name, Description, Price, BillingCycle, MaxBranches, MaxServices, MaxServicesPerBranch, IsActive, CreatedAt)
                    OUTPUT INSERTED.Id
                    VALUES ('Legacy Pro', 'Pre-migration plan', 750.00, 1, 3, 20, 10, 1, GETUTCDATE());
                    """;
                legacyPlanId = Convert.ToInt32(await insertCmd.ExecuteScalarAsync());

                await using var tenantCmd = conn.CreateCommand();
                tenantCmd.CommandText = """
                    INSERT INTO Tenants (Id, Name, Slug, ContactEmail, ContactPhone, Status, CreatedAt)
                    VALUES (@Tid, 'Legacy Clinic', 'legacy-clinic', 'legacy@taboor.com', '01012345678', 1, GETUTCDATE());

                    INSERT INTO TenantSubscriptions (Id, TenantId, PlanId, Status, StartDate, EndDate, AutoRenew, CreatedAt)
                    VALUES (@Sid, @Tid, @Pid, 2, GETUTCDATE(), DATEADD(day, 30, GETUTCDATE()), 1, GETUTCDATE());
                    """;
                tenantCmd.Parameters.AddWithValue("@Tid", legacyTenantId);
                tenantCmd.Parameters.AddWithValue("@Sid", legacySubId);
                tenantCmd.Parameters.AddWithValue("@Pid", legacyPlanId);
                await tenantCmd.ExecuteNonQueryAsync();
            }

            // 3. Apply latest migration (AddPlanPricingAndSubscriptionSnapshots)
            await using (var db = new ApplicationDbContext(options))
            {
                await db.Database.MigrateAsync();

                var migratedPrice = await db.PlanPrices
                    .AsNoTracking()
                    .SingleOrDefaultAsync(pp => pp.PlanId == legacyPlanId);
                Assert.NotNull(migratedPrice);
                Assert.Equal(750.00m, migratedPrice.Amount);
                Assert.Equal(BillingCycle.Monthly, migratedPrice.BillingCycle);
                Assert.Equal("EGP", migratedPrice.Currency);

                var migratedSub = await db.TenantSubscriptions
                    .AsNoTracking()
                    .SingleOrDefaultAsync(s => s.Id == legacySubId);
                Assert.NotNull(migratedSub);
                Assert.Equal(750.00m, migratedSub.AgreedPrice);
                Assert.Equal(BillingCycle.Monthly, migratedSub.BillingCycle);
                Assert.Equal(3, migratedSub.MaxBranches);
                Assert.Equal(20, migratedSub.MaxServices);
                Assert.Equal(10, migratedSub.MaxServicesPerBranch);
                Assert.Null(migratedSub.MaxStaff);
                Assert.Equal(migratedPrice.Id, migratedSub.PlanPriceId);
            }
        }
        finally
        {
            await using var master = new SqlConnection(masterConn);
            await master.OpenAsync();
            await using var dropCmd = master.CreateCommand();
            dropCmd.CommandText = $"""
                IF DB_ID('{dbName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{dbName}];
                END
                """;
            await dropCmd.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task Concurrent_Duplicate_PlanPrice_Enforces_Unique_Cycle_Currency_Constraint()
    {
        using var c1 = await CreateAdminClientAsync();
        var createResp = await c1.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"PriceRace-{Guid.NewGuid():N}"[..24],
            "Price uniqueness",
            false,
            [new PlanPriceInput(BillingCycle.Monthly, 100m, "EGP", true)],
            new PlanLimitsInput(1, 5, 5, 5, 5, 2, 2, 100, 50)));
        var plan = (await createResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        using var s1 = _factory.Services.CreateScope();
        using var s2 = _factory.Services.CreateScope();
        var db1 = s1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var db2 = s2.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        db1.PlanPrices.Add(PlanPrice.Create(plan.Id, BillingCycle.Yearly, 1000m, "EGP", true));
        db2.PlanPrices.Add(PlanPrice.Create(plan.Id, BillingCycle.Yearly, 1200m, "EGP", true));

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var t1 = Task.Run(async () => { await gate.Task; return await db1.SaveChangesAsync(); });
        var t2 = Task.Run(async () => { await gate.Task; return await db2.SaveChangesAsync(); });
        gate.SetResult();

        var results = await Task.WhenAll(
            t1.ContinueWith(t => t.IsCompletedSuccessfully),
            t2.ContinueWith(t => t.IsCompletedSuccessfully));

        Assert.Equal(1, results.Count(ok => ok));
        Assert.Equal(1, results.Count(ok => !ok));
    }

    [Fact]
    public async Task Concurrent_Deactivate_Vs_CreateTenant_Maintains_Consistency()
    {
        using var c1 = await CreateAdminClientAsync();
        using var c2 = await CreateAdminClientAsync();

        var createResp = await c1.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"DeactRace-{Guid.NewGuid():N}"[..24],
            "Deactivate vs subscribe",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 200m, "EGP", true)],
            new PlanLimitsInput(1, 5, 5, 5, 5, 2, 2, 100, 50)));
        var plan = (await createResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var slug = $"deact-{Guid.NewGuid():N}"[..16];
        var tenantCmd = new CreateTenantCommand(
            "Deact Clinic",
            slug,
            $"{slug}@taboor.com",
            "01012345678",
            null,
            "Deact Owner",
            $"owner-{slug}@taboor.com",
            "01012345679",
            "Owner",
            plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tDeact = Task.Run(async () => { await gate.Task; return await c1.PatchAsync($"/api/Plans/{plan.Id}/deactivate", null); });
        var tSub = Task.Run(async () => { await gate.Task; return await c2.PostAsJsonAsync("/api/Tenants", tenantCmd); });
        gate.SetResult();

        var deactResp = await tDeact;
        var subResp = await tSub;
        Assert.Equal(HttpStatusCode.OK, deactResp.StatusCode);
        Assert.True(subResp.StatusCode == HttpStatusCode.Created || subResp.StatusCode == HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Concurrent_DisablePricing_Vs_CreateTenant_Maintains_Consistency()
    {
        using var c1 = await CreateAdminClientAsync();
        using var c2 = await CreateAdminClientAsync();

        var createResp = await c1.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"DisPrice-{Guid.NewGuid():N}"[..24],
            "Disable price vs subscribe",
            true,
            [
                new PlanPriceInput(BillingCycle.Monthly, 200m, "EGP", true),
                new PlanPriceInput(BillingCycle.Yearly, 2000m, "EGP", true),
            ],
            new PlanLimitsInput(1, 5, 5, 5, 5, 2, 2, 100, 50)));
        var plan = (await createResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var disableMonthlyReq = new UpdatePlanRequest(
            plan.Name,
            plan.Description,
            Prices:
            [
                new PlanPriceInput(BillingCycle.Monthly, 200m, "EGP", false),
                new PlanPriceInput(BillingCycle.Yearly, 2000m, "EGP", true),
            ],
            Limits: null,
            ConcurrencyStamp: plan.ConcurrencyStamp);

        var slug = $"dispr-{Guid.NewGuid():N}"[..16];
        var tenantCmd = new CreateTenantCommand(
            "DisPrice Clinic",
            slug,
            $"{slug}@taboor.com",
            "01012345678",
            null,
            "DisPrice Owner",
            $"owner-{slug}@taboor.com",
            "01012345679",
            "Owner",
            plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tUpdate = Task.Run(async () => { await gate.Task; return await c1.PutAsJsonAsync($"/api/Plans/{plan.Id}", disableMonthlyReq); });
        var tSub = Task.Run(async () => { await gate.Task; return await c2.PostAsJsonAsync("/api/Tenants", tenantCmd); });
        gate.SetResult();

        var updResp = await tUpdate;
        var subResp = await tSub;
        Assert.Equal(HttpStatusCode.OK, updResp.StatusCode);
        Assert.True(subResp.StatusCode == HttpStatusCode.Created || subResp.StatusCode == HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Concurrent_PlanUpdate_Vs_CreateTenant_Snapshot_Captures_Consistent_Terms()
    {
        using var c1 = await CreateAdminClientAsync();
        using var c2 = await CreateAdminClientAsync();

        var createResp = await c1.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"SnapRace-{Guid.NewGuid():N}"[..24],
            "Edit vs snapshot",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 300m, "EGP", true)],
            new PlanLimitsInput(1, 5, 5, 5, 5, 2, 2, 100, 50)));
        var plan = (await createResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var raiseReq = new UpdatePlanRequest(
            plan.Name,
            plan.Description,
            Prices: [new PlanPriceInput(BillingCycle.Monthly, 600m, "EGP", true)],
            Limits: new PlanLimitsInput(4, 10, 5, 10, 5, 4, 2, 200, 100),
            ConcurrencyStamp: plan.ConcurrencyStamp);

        var slug = $"snaprc-{Guid.NewGuid():N}"[..16];
        var tenantCmd = new CreateTenantCommand(
            "SnapRace Clinic",
            slug,
            $"{slug}@taboor.com",
            "01012345678",
            null,
            "SnapRace Owner",
            $"owner-{slug}@taboor.com",
            "01012345679",
            "Owner",
            plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tUpd = Task.Run(async () => { await gate.Task; return await c1.PutAsJsonAsync($"/api/Plans/{plan.Id}", raiseReq); });
        var tSub = Task.Run(async () => { await gate.Task; return await c2.PostAsJsonAsync("/api/Tenants", tenantCmd); });
        gate.SetResult();

        Assert.Equal(HttpStatusCode.OK, (await tUpd).StatusCode);
        var subResp = await tSub;
        Assert.Equal(HttpStatusCode.Created, subResp.StatusCode);

        var createdTenantJson = await subResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions);
        var tenantId = createdTenantJson!.Data.GetProperty("id").GetGuid();
        var detail = (await (await c1.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;

        // Snapshot must match either V1 (300 EGP, 1 branch) or V2 (600 EGP, 4 branches), never torn!
        var sub = detail.CurrentSubscription!;
        Assert.True((sub.Price == 300m && sub.MaxBranches == 1) || (sub.Price == 600m && sub.MaxBranches == 4));
    }

    [Fact]
    public async Task Concurrent_CreateBranch_Enforces_MaxBranches_Quota_In_SqlServer()
    {
        using var admin = await CreateAdminClientAsync();
        var createResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"QuotaRace-{Guid.NewGuid():N}"[..24],
            "Quota race",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 100m, "EGP", true)],
            new PlanLimitsInput(1, 5, 5, 5, 5, 2, 2, 100, 50)));
        var plan = (await createResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var slug = $"qrace-{Guid.NewGuid():N}"[..16];
        var ownerEmail = $"owner-{slug}@taboor.com";

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var ownerUser = new ApplicationUser
        {
            UserName = ownerEmail,
            Email = ownerEmail,
            FullName = "Quota Owner",
            PhoneNumber = "01012345679",
            EmailConfirmed = true,
            IsActivated = true,
            CreatedAt = DateTime.UtcNow
        };
        var createOwnerRes = await userManager.CreateAsync(ownerUser, "Owner@12345");
        Assert.True(createOwnerRes.Succeeded);
        await userManager.AddToRoleAsync(ownerUser, Taboor_Application.Common.Constants.SD.Business);

        var tenantResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Quota Clinic",
            slug,
            $"{slug}@taboor.com",
            "01012345678",
            null,
            "Quota Owner",
            ownerEmail,
            "01012345679",
            "Owner",
            plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly,
            ExistingOwnerUserId: ownerUser.Id));
        var tenantId = (await tenantResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        var ownerJwt = await tokenService.GenerateAccessToken(ownerUser);

        using var b1Client = _factory.CreateClient();
        b1Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerJwt);
        b1Client.DefaultRequestHeaders.Add("X-Tenant-Id", tenantId.ToString());

        using var b2Client = _factory.CreateClient();
        b2Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerJwt);
        b2Client.DefaultRequestHeaders.Add("X-Tenant-Id", tenantId.ToString());

        var hours = Enum.GetValues<DayOfWeek>()
            .Select(d => new BranchWorkingHourDto(d, true, "09:00", "17:00"))
            .ToList();
        var b1Cmd = new CreateBranchCommand("Branch One", "10 Nile St", "Cairo", "01012345671", null, null, null, hours);
        var b2Cmd = new CreateBranchCommand("Branch Two", "20 Nile St", "Cairo", "01012345672", null, null, null, hours);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var t1 = Task.Run(async () => { await gate.Task; return await b1Client.PostAsJsonAsync("/api/Branches", b1Cmd); });
        var t2 = Task.Run(async () => { await gate.Task; return await b2Client.PostAsJsonAsync("/api/Branches", b2Cmd); });
        gate.SetResult();

        var results = await Task.WhenAll(t1, t2);
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Forbidden || r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Concurrent_Renew_KeepExistingTerms_Vs_PlanUpdate_Preserves_Original_Snapshot()
    {
        using var c1 = await CreateAdminClientAsync();
        using var c2 = await CreateAdminClientAsync();

        var createResp = await c1.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"RenKeep-{Guid.NewGuid():N}"[..24],
            "Renew KeepExistingTerms vs PlanUpdate",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 300m, "EGP", true)],
            new PlanLimitsInput(1, 5, 5, 5, 5, 2, 2, 100, 50)));
        var plan = (await createResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var slug = $"rk-{Guid.NewGuid():N}"[..16];
        var tenantResp = await c1.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Renew Keep Clinic",
            slug,
            $"{slug}@taboor.com",
            "01012345678",
            null,
            "Renew Owner",
            $"owner-{slug}@taboor.com",
            "01012345679",
            "Owner",
            plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly));
        var tenantId = (await tenantResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();
        var tenantDetailBefore = (await (await c1.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;

        var raiseReq = new UpdatePlanRequest(
            plan.Name,
            plan.Description,
            Prices: [new PlanPriceInput(BillingCycle.Monthly, 600m, "EGP", true)],
            Limits: new PlanLimitsInput(4, 10, 5, 10, 5, 4, 2, 200, 100),
            ConcurrencyStamp: plan.ConcurrencyStamp);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tUpd = Task.Run(async () => { await gate.Task; return await c1.PutAsJsonAsync($"/api/Plans/{plan.Id}", raiseReq); });
        var tRen = Task.Run(async () => { await gate.Task; return await c2.PostAsJsonAsync($"/api/Tenants/{tenantId}/subscription/renew", new { renewalMode = RenewalMode.KeepExistingTerms, expectedConcurrencyStamp = tenantDetailBefore.CurrentSubscription!.ConcurrencyStamp }); });
        gate.SetResult();

        Assert.Equal(HttpStatusCode.OK, (await tUpd).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tRen).StatusCode);

        var detail = (await (await c1.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(300m, detail.CurrentSubscription!.Price);
        Assert.Equal(1, detail.CurrentSubscription.MaxBranches);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var histories = await db.TenantSubscriptionTermHistories
            .AsNoTracking()
            .Where(h => h.TenantId == tenantId)
            .ToListAsync();
        Assert.Contains(histories, h => h.ChangeType == SubscriptionTermChangeTypes.SubscriptionCreated);
        Assert.Contains(histories, h => h.ChangeType == SubscriptionTermChangeTypes.RenewedKeepingTerms);
    }

    [Fact]
    public async Task Concurrent_Renew_ApplyCurrentPlanTerms_Vs_PlanUpdate_Captures_Consistent_Terms_And_History()
    {
        using var c1 = await CreateAdminClientAsync();
        using var c2 = await CreateAdminClientAsync();

        var createResp = await c1.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"RenApp-{Guid.NewGuid():N}"[..24],
            "Renew ApplyCurrentPlanTerms vs PlanUpdate",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 300m, "EGP", true)],
            new PlanLimitsInput(1, 5, 5, 5, 5, 2, 2, 100, 50)));
        var plan = (await createResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var slug = $"ra-{Guid.NewGuid():N}"[..16];
        var tenantResp = await c1.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Renew Apply Clinic",
            slug,
            $"{slug}@taboor.com",
            "01012345678",
            null,
            "Renew Apply Owner",
            $"owner-{slug}@taboor.com",
            "01012345679",
            "Owner",
            plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly));
        var tenantId = (await tenantResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();
        var tenantDetailBefore = (await (await c1.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;

        var raiseReq = new UpdatePlanRequest(
            plan.Name,
            plan.Description,
            Prices: [new PlanPriceInput(BillingCycle.Monthly, 600m, "EGP", true)],
            Limits: new PlanLimitsInput(4, 10, 5, 10, 5, 4, 2, 200, 100),
            ConcurrencyStamp: plan.ConcurrencyStamp);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tUpd = Task.Run(async () => { await gate.Task; return await c1.PutAsJsonAsync($"/api/Plans/{plan.Id}", raiseReq); });
        var tRen = Task.Run(async () => { await gate.Task; return await c2.PostAsJsonAsync($"/api/Tenants/{tenantId}/subscription/renew", new { renewalMode = RenewalMode.ApplyCurrentPlanTerms, expectedConcurrencyStamp = tenantDetailBefore.CurrentSubscription!.ConcurrencyStamp }); });
        gate.SetResult();

        Assert.Equal(HttpStatusCode.OK, (await tUpd).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tRen).StatusCode);

        var detail = (await (await c1.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        var sub = detail.CurrentSubscription!;
        Assert.True((sub.Price == 300m && sub.MaxBranches == 1) || (sub.Price == 600m && sub.MaxBranches == 4));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var history = await db.TenantSubscriptionTermHistories
            .AsNoTracking()
            .SingleOrDefaultAsync(h => h.TenantId == tenantId && h.ChangeType == SubscriptionTermChangeTypes.RenewedWithCurrentTerms);
        Assert.NotNull(history);
        Assert.Equal(300m, history.AgreedPrice);
        Assert.Equal(1, history.MaxBranches);
        Assert.Equal("RenewedWithCurrentTerms", history.ChangeType);
    }

    private async Task<HttpClient> CreateAdminClientAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var user = await userManager.FindByEmailAsync("admin@taboor.com")
            ?? throw new InvalidOperationException("Admin not found.");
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
