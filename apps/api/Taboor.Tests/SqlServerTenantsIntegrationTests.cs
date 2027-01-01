using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Branches.Commands.CreateBranch;
using Taboor_Application.Features.Branches.DTOs;
using Taboor_Application.Features.Plans.Commands.CreatePlan;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Application.Features.Services.Commands.CreateService;
using Taboor_Application.Features.Services.DTOs;
using Taboor_Application.Features.Tenants.Commands.CreateTenant;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Application.Features.Tenants.Requests;
using Taboor_Application.Features.Users.Requests;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;
using Xunit.Abstractions;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class SqlServerTenantsIntegrationTests(ITestOutputHelper output) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SqlServerLocalDbFactory _baseFactory = new();
    private readonly CapturingEmailSender _emailSender = new();
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        await _baseFactory.InitializeAsync();
        _factory = _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(_emailSender);
            });
        });
    }

    public async Task DisposeAsync()
    {
        await _baseFactory.DisposeAsync();
    }

    [Fact]
    public async Task Legacy_Migration_Backfills_TenantDefaults_ConcurrencyStamp_And_BranchServices_TenantId()
    {
        var dbName = $"taboor_p5_mig_{Guid.NewGuid():N}";
        var masterConn = "Server=(localdb)\\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True;";
        var targetConn = $"Server=(localdb)\\MSSQLLocalDB;Database={dbName};Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True;";
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(targetConn).Options;

        var legacyTenantId = Guid.NewGuid();
        var legacyBranchId = Guid.NewGuid();
        var legacyServiceId = Guid.NewGuid();

        try
        {
            await using (var db = new ApplicationDbContext(options))
            {
                await db.Database.MigrateAsync(targetMigration: "20261208204014_AddHistoryAndAuditLogsInfrastructure");
            }

            await using (var conn = new SqlConnection(targetConn))
            {
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO Tenants (Id, Name, Slug, ContactEmail, ContactPhone, Status, CreatedAt)
                    VALUES (@Tid, 'Legacy Co', 'legacy-co', 'leg@co.com', '01000000000', 'Active', GETUTCDATE());

                    INSERT INTO Branches (Id, TenantId, Name, Address, Phone, IsActive, CreatedAt)
                    VALUES (@Bid, @Tid, 'Main', 'Cairo', '01000000001', 1, GETUTCDATE());

                    INSERT INTO Services (Id, TenantId, Name, TicketPrefix, EstimatedDurationMinutes, IsActive, CreatedAt)
                    VALUES (@Sid, @Tid, 'Consultation', 'A', 15, 1, GETUTCDATE());

                    INSERT INTO BranchServices (BranchId, ServiceId, IsActive, AssignedAt)
                    VALUES (@Bid, @Sid, 1, GETUTCDATE());
                    """;
                cmd.Parameters.AddWithValue("@Tid", legacyTenantId);
                cmd.Parameters.AddWithValue("@Bid", legacyBranchId);
                cmd.Parameters.AddWithValue("@Sid", legacyServiceId);
                await cmd.ExecuteNonQueryAsync();
            }

            await using (var db = new ApplicationDbContext(options))
            {
                await db.Database.MigrateAsync();

                var tenant = await db.Tenants.AsNoTracking().SingleAsync(t => t.Id == legacyTenantId);
                Assert.Equal(BusinessCategory.Unspecified, tenant.Category);
                Assert.Equal(TenantCreationSource.Unknown, tenant.CreationSource);
                Assert.Equal("EG", tenant.CountryCode);
                Assert.Equal("ar", tenant.DefaultLanguage);
                Assert.Equal("Africa/Cairo", tenant.TimeZone);
                Assert.Equal("EGP", tenant.Currency);
                Assert.False(string.IsNullOrWhiteSpace(tenant.ConcurrencyStamp));

                var bs = await db.BranchServices.AsNoTracking()
                    .SingleAsync(x => x.BranchId == legacyBranchId && x.ServiceId == legacyServiceId);
                Assert.Equal(legacyTenantId, bs.TenantId);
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
    public async Task Concurrent_AssignSubscription_And_SetServiceBranchAssignment_Enforce_Invariants_In_SqlServer()
    {
        using var admin = await CreateAdminClientAsync();
        var planResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"P5Race-{Guid.NewGuid():N}"[..24],
            "Concurrency plan",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 200m, "EGP", true)],
            new PlanLimitsInput(2, 5, 5, 5, 1, 2, 2, 100, 50)));
        var plan = (await planResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var owner = await CreateActivatedOwnerAsync($"race-own-{Guid.NewGuid():N}@taboor.com");

        var createResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Sub Race Co", null, "sr@co.com", "01077778888", null,
            null, null, null, null, null, IsTrial: false,
            Category: BusinessCategory.Retail, ExistingOwnerUserId: owner.Id, AssignSubscription: false));
        var tenantId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        // 1. Concurrent AssignSubscription -> only ONE succeeds (filtered unique index + lock)
        using var a1 = await CreateAdminClientAsync();
        using var a2 = await CreateAdminClientAsync();
        var gate1 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var s1 = Task.Run(async () => { await gate1.Task; return await a1.PostAsJsonAsync($"/api/Tenants/{tenantId}/subscription", new AssignTenantSubscriptionRequest(plan.Id, false, null, BillingCycle.Monthly)); });
        var s2 = Task.Run(async () => { await gate1.Task; return await a2.PostAsJsonAsync($"/api/Tenants/{tenantId}/subscription", new AssignTenantSubscriptionRequest(plan.Id, false, null, BillingCycle.Monthly)); });
        gate1.SetResult();
        var subResults = await Task.WhenAll(s1, s2);
        Assert.Equal(1, subResults.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, subResults.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        // 2. Concurrent SetServiceBranchAssignment at MaxServicesPerBranch = 1 -> only ONE succeeds
        using var ownerClient1 = await CreateClientForUserAsync(owner, tenantId);
        using var ownerClient2 = await CreateClientForUserAsync(owner, tenantId);
        var hours = Enum.GetValues<DayOfWeek>().Select(d => new BranchWorkingHourDto(d, true, "09:00", "17:00")).ToList();
        var bResp = await ownerClient1.PostAsJsonAsync("/api/Branches",
            new CreateBranchCommand("Main Branch", "Cairo", "Cairo", "01011112222", null, null, null, hours));
        Assert.Equal(HttpStatusCode.Created, bResp.StatusCode);
        var branchId = (await bResp.Content.ReadFromJsonAsync<ApiResponse<BranchDto>>(JsonOptions))!.Data!.Id;

        var svc1Resp = await ownerClient1.PostAsJsonAsync("/api/Services",
            new CreateServiceCommand("Svc A", null, "A", 15, 50m, []));
        var svc2Resp = await ownerClient1.PostAsJsonAsync("/api/Services",
            new CreateServiceCommand("Svc B", null, "B", 15, 50m, []));
        var svc1Id = (await svc1Resp.Content.ReadFromJsonAsync<ApiResponse<ServiceDto>>(JsonOptions))!.Data!.Id;
        var svc2Id = (await svc2Resp.Content.ReadFromJsonAsync<ApiResponse<ServiceDto>>(JsonOptions))!.Data!.Id;

        var gate2 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bs1 = Task.Run(async () => { await gate2.Task; return await ownerClient1.PutAsJsonAsync($"/api/Services/{svc1Id}/branches/{branchId}", new { isActive = true }); });
        var bs2 = Task.Run(async () => { await gate2.Task; return await ownerClient2.PutAsJsonAsync($"/api/Services/{svc2Id}/branches/{branchId}", new { isActive = true }); });
        gate2.SetResult();
        var bsResults = await Task.WhenAll(bs1, bs2);
        Assert.Equal(1, bsResults.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, bsResults.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    private async Task<ApplicationUser> CreateActivatedOwnerAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "SQL Owner",
            PhoneNumber = $"010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true,
            CreatedAt = DateTime.UtcNow
        };
        await userManager.CreateAsync(user, "Owner@12345");
        await userManager.AddToRoleAsync(user, SD.Business);
        return user;
    }

    private async Task<HttpClient> CreateAdminClientAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByEmailAsync("admin@taboor.com")
            ?? throw new InvalidOperationException("Admin not found.");
        return await CreateClientForUserAsync(admin, null);
    }

    private async Task<HttpClient> CreateClientForUserAsync(ApplicationUser user, Guid? tenantId)
    {
        using var scope = _factory.Services.CreateScope();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var jwt = await tokenService.GenerateAccessToken(user);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        if (tenantId.HasValue)
        {
            client.DefaultRequestHeaders.Add("X-Tenant-Id", tenantId.Value.ToString());
        }
        return client;
    }

    [Fact]
    public async Task Concurrent_LastOwner_OwnershipTransfer_Capacity_InvitationAccept_And_PermanentDelete_In_SqlServer()
    {
        using var admin = await CreateAdminClientAsync();
        var planResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"P5Conc-{Guid.NewGuid():N}"[..24],
            "Concurrency matrix plan",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 300m, "EGP", true)],
            new PlanLimitsInput(2, 2, 2, 5, 5, 1, 1, 100, 50)));
        var plan = (await planResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var owner1 = await CreateActivatedOwnerAsync($"cown1-{Guid.NewGuid():N}@taboor.com");
        var owner2 = await CreateActivatedOwnerAsync($"cown2-{Guid.NewGuid():N}@taboor.com");
        var extraUser = await CreateActivatedOwnerAsync($"cextra-{Guid.NewGuid():N}@taboor.com");

        // 1. Concurrent Invitation Acceptance -> exactly ONE succeeds (200 OK), ONE gets Conflict
        var invEmail = $"cinv-{Guid.NewGuid():N}@taboor.com";
        var invTenantResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Concurrent Invite Clinic", null, "ci@clinic.eg", "01090000001", null,
            "Inv Owner", invEmail, $"010{Random.Shared.Next(10000000, 99999999)}", null,
            plan.Id, IsTrial: false, BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Healthcare, AssignSubscription: true));
        Assert.Equal(HttpStatusCode.Created, invTenantResp.StatusCode);

        var rawToken = _emailSender.ExtractLastToken(invEmail);
        Assert.False(string.IsNullOrWhiteSpace(rawToken));

        using var anon1 = _factory.CreateClient();
        using var anon2 = _factory.CreateClient();
        var gateInv = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var invT1 = Task.Run(async () => { await gateInv.Task; return await anon1.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(rawToken, "StrongPass@123")); });
        var invT2 = Task.Run(async () => { await gateInv.Task; return await anon2.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(rawToken, "StrongPass@123")); });
        gateInv.SetResult();
        var invResults = await Task.WhenAll(invT1, invT2);
        Assert.Equal(1, invResults.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, invResults.Count(r => r.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest));

        // 2. Concurrent Membership Capacity (MaxStaff = 2, 1 active owner already exists -> only 1 of 2 concurrent adds succeeds)
        var capTenantResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Capacity Race Co", null, "caprace@co.eg", "01090000002", null,
            null, null, null, null, plan.Id, IsTrial: false, BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Retail, ExistingOwnerUserId: owner1.Id));
        var capTenantId = (await capTenantResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        using var a1 = await CreateAdminClientAsync();
        using var a2 = await CreateAdminClientAsync();
        var gateCap = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var c1 = Task.Run(async () => { await gateCap.Task; return await a1.PostAsJsonAsync($"/api/Tenants/{capTenantId}/members", new AddOrInviteTenantMemberRequest(TenantRole.Owner, null, owner2.Id)); });
        var c2 = Task.Run(async () => { await gateCap.Task; return await a2.PostAsJsonAsync($"/api/Tenants/{capTenantId}/members", new AddOrInviteTenantMemberRequest(TenantRole.Staff, null, extraUser.Id)); });
        gateCap.SetResult();
        var capResults = await Task.WhenAll(c1, c2);
        Assert.Equal(1, capResults.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, capResults.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        // 3. Last-Owner Protection under concurrency: if 2 owners exist, concurrent removals allow ONLY 1 to succeed!
        // Ensure owner2 is also an active Owner (if extraUser won the capacity race above, swap)
        var capMembers = (await (await admin.GetAsync($"/api/Tenants/{capTenantId}/members"))
            .Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<TenantMemberDto>>>(JsonOptions))!.Data!;
        var nonOwnerMem = capMembers.FirstOrDefault(m => m.Role != TenantRole.Owner);
        if (nonOwnerMem is not null)
        {
            await admin.PutAsJsonAsync($"/api/Tenants/{capTenantId}/members/{nonOwnerMem.Id}", new UpdateTenantMemberRequest(TenantRole.Owner, null));
            capMembers = (await (await admin.GetAsync($"/api/Tenants/{capTenantId}/members"))
                .Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<TenantMemberDto>>>(JsonOptions))!.Data!;
        }
        Assert.Equal(2, capMembers.Count(m => m.Role == TenantRole.Owner && m.IsActive));

        var gateLast = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rm1 = Task.Run(async () => { await gateLast.Task; return await a1.DeleteAsync($"/api/Tenants/{capTenantId}/members/{capMembers[0].Id}"); });
        var rm2 = Task.Run(async () => { await gateLast.Task; return await a2.DeleteAsync($"/api/Tenants/{capTenantId}/members/{capMembers[1].Id}"); });
        gateLast.SetResult();
        var lastResults = await Task.WhenAll(rm1, rm2);
        Assert.Equal(1, lastResults.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, lastResults.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        // 4. Concurrent Ownership Transfers serialize cleanly and preserve an active owner
        var survivor = await CreateActivatedOwnerAsync($"surv-{Guid.NewGuid():N}@taboor.com");
        var gateXfer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var xf1 = Task.Run(async () => { await gateXfer.Task; return await a1.PostAsJsonAsync($"/api/Tenants/{capTenantId}/ownership/transfer", new TransferTenantOwnershipRequest(extraUser.Id, null, TenantRole.Staff)); });
        var xf2 = Task.Run(async () => { await gateXfer.Task; return await a2.PostAsJsonAsync($"/api/Tenants/{capTenantId}/ownership/transfer", new TransferTenantOwnershipRequest(survivor.Id, null, TenantRole.Staff)); });
        gateXfer.SetResult();
        var xferResults = await Task.WhenAll(xf1, xf2);
        Assert.All(xferResults, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict));
        var finalMembers = (await (await admin.GetAsync($"/api/Tenants/{capTenantId}/members"))
            .Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<TenantMemberDto>>>(JsonOptions))!.Data!;
        Assert.True(finalMembers.Count(m => m.Role == TenantRole.Owner && m.IsActive) >= 1);

        // 5. Concurrent Permanent Deletion on eligible soft-deleted tenant -> 1 OK, 1 NotFound/Conflict
        var delCoOwner = await CreateActivatedOwnerAsync($"pdel-{Guid.NewGuid():N}@taboor.com");
        var delResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "PermDel Race Co", null, "pdel@co.eg", "01090000003", null,
            null, null, null, null, null, Category: BusinessCategory.Other,
            ExistingOwnerUserId: delCoOwner.Id, AssignSubscription: false));
        var delTenantId = (await delResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/Tenants/{delTenantId}")).StatusCode);

        var gateDel = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pd1 = Task.Run(async () => { await gateDel.Task; return await a1.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/Tenants/{delTenantId}/permanent") { Content = JsonContent.Create(new PermanentDeleteTenantRequest("PermDel Race Co")) }); });
        var pd2 = Task.Run(async () => { await gateDel.Task; return await a2.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/Tenants/{delTenantId}/permanent") { Content = JsonContent.Create(new PermanentDeleteTenantRequest("PermDel Race Co")) }); });
        gateDel.SetResult();
        var delResults = await Task.WhenAll(pd1, pd2);
        Assert.Equal(1, delResults.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, delResults.Count(r => r.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict));
    }

    [Fact]
    [Trait("Category", "Benchmark")]
    public async Task Measure_Tenants_Endpoints_Performance_In_SqlServer()
    {
        using var admin = await CreateAdminClientAsync();

        // Seed 250 tenants directly via DbContext for realistic SQL Server query measurement
        Guid sampleTenantId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tenants = Enumerable.Range(1, 250).Select(i => Tenant.Create(
                name: $"Perf Clinic {i:D4}",
                slug: $"perf-clinic-{i:D4}-{Guid.NewGuid():N}"[..32],
                contactEmail: $"perf{i}@clinic.eg",
                contactPhone: $"010{10000000 + i}",
                category: (BusinessCategory)((i % 7) + 1),
                initialStatus: i % 5 == 0 ? TenantStatus.Suspended : TenantStatus.Active)).ToList();
            db.Tenants.AddRange(tenants);
            await db.SaveChangesAsync();
            sampleTenantId = tenants[0].Id;
        }

        // Warm-up
        await admin.GetAsync("/api/Tenants?pageNumber=1&pageSize=10");

        static async Task<double> MeasureAsync(Func<Task<HttpResponseMessage>> call)
        {
            var sw = Stopwatch.StartNew();
            var resp = await call();
            sw.Stop();
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            return sw.Elapsed.TotalMilliseconds;
        }

        var listMs = await MeasureAsync(() => admin.GetAsync("/api/Tenants?pageNumber=1&pageSize=10"));
        var searchMs = await MeasureAsync(() => admin.GetAsync("/api/Tenants?pageNumber=1&pageSize=10&search=Perf%20Clinic%200125"));
        var filterMs = await MeasureAsync(() => admin.GetAsync("/api/Tenants?pageNumber=1&pageSize=10&status=Active&category=Healthcare&sortBy=name&sortDescending=false"));
        var summaryMs = await MeasureAsync(() => admin.GetAsync("/api/Tenants/summary"));
        var detailMs = await MeasureAsync(() => admin.GetAsync($"/api/Tenants/{sampleTenantId}"));

        output.WriteLine($"SQL Server Tenants Benchmark (250+ rows): List={listMs:F2}ms, Search={searchMs:F2}ms, Filter+Sort={filterMs:F2}ms, Summary={summaryMs:F2}ms, Detail={detailMs:F2}ms");
    }

    private sealed class CapturingEmailSender : IEmailSender
    {
        public ConcurrentQueue<(string To, string Body)> SentEmails { get; } = new();

        public Task SendEmailAsync(string toEmail, string subject, string htmlBody, string? plainTextBody = null)
        {
            SentEmails.Enqueue((toEmail, htmlBody));
            return Task.CompletedTask;
        }

        public string ExtractLastToken(string email)
        {
            var match = SentEmails.Reverse().FirstOrDefault(e => string.Equals(e.To, email, StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(match.Body)) return string.Empty;
            var m = Regex.Match(match.Body, @"token=([^""'&\s<]+)", RegexOptions.IgnoreCase);
            return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value) : string.Empty;
        }
    }
}
