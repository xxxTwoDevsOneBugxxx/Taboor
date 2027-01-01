using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor.Tests.TestInfrastructure;
using Taboor_API.Controllers;
using Taboor_Application.Common;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Plans.Commands.CreatePlan;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Application.Features.Tenants.Commands.CreateTenant;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class PlansManagementIntegrationTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly WebApplicationFactory<Program> _factory;
    private readonly NoOpEmailSender _emailCapture = new();

    public PlansManagementIntegrationTests(TaboorApiFactory baseFactory)
    {
        _factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(_emailCapture);
            });
        });
    }

    [Fact]
    public async Task Plans_Crud_Filtering_Sorting_Summary_And_DeleteEligibility_Work()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");

        var createCommand = new CreatePlanCommand(
            Name: $"Custom Tier {Guid.NewGuid():N}"[..24],
            Description: "Tier with monthly and yearly pricing",
            IsActive: true,
            Prices:
            [
                new PlanPriceInput(BillingCycle.Monthly, 300m, "EGP", true),
                new PlanPriceInput(BillingCycle.Yearly, 2880m, "EGP", true),
            ],
            Limits: new PlanLimitsInput(2, 10, 5, 10, 5, 4, 2, 500, 200));

        var createResp = await admin.PostAsJsonAsync("/api/Plans", createCommand);
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = (await createResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;
        Assert.Equal(300m, created.MonthlyPrice);
        Assert.Equal(2880m, created.YearlyPrice);
        Assert.Equal(20m, created.AnnualSavingsPercent);
        Assert.True(created.IsActive);

        // Summary includes created plan
        var summaryResp = await admin.GetAsync("/api/Plans/summary");
        Assert.Equal(HttpStatusCode.OK, summaryResp.StatusCode);
        var summary = (await summaryResp.Content.ReadFromJsonAsync<ApiResponse<PlansSummaryDto>>(JsonOptions))!.Data!;
        Assert.True(summary.TotalPlans >= 1);
        Assert.True(summary.ActivePlans >= 1);

        // Search & filter
        var listResp = await admin.GetAsync($"/api/Plans?search={Uri.EscapeDataString(created.Name)}&status=active&billing=both&sortBy=monthlyPrice&sortDescending=false");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var paged = (await listResp.Content.ReadFromJsonAsync<ApiResponse<PagedResult<PlanDto>>>(JsonOptions))!.Data!;
        Assert.Contains(paged.Items, p => p.Id == created.Id);

        // Update with stale concurrency stamp -> 409 Conflict
        var staleUpdate = new UpdatePlanRequest(
            Name: created.Name,
            Description: "Stale update",
            Prices: null,
            Limits: null,
            ConcurrencyStamp: "wrong-stamp");
        var conflictResp = await admin.PutAsJsonAsync($"/api/Plans/{created.Id}", staleUpdate);
        Assert.Equal(HttpStatusCode.Conflict, conflictResp.StatusCode);

        // Valid update
        var validUpdate = new UpdatePlanRequest(
            Name: created.Name,
            Description: "Updated description",
            Prices:
            [
                new PlanPriceInput(BillingCycle.Monthly, 400m, "EGP", true),
                new PlanPriceInput(BillingCycle.Yearly, 3600m, "EGP", true),
            ],
            Limits: new PlanLimitsInput(null, 15, 5, 20, 10, 6, 3, 1000, 300),
            ConcurrencyStamp: created.ConcurrencyStamp);
        var updateResp = await admin.PutAsJsonAsync($"/api/Plans/{created.Id}", validUpdate);
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updated = (await updateResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;
        Assert.Equal(400m, updated.MonthlyPrice);
        Assert.Null(updated.Limits.MaxBranches);

        // Active plan cannot be deleted
        var eligActiveResp = await admin.GetAsync($"/api/Plans/{created.Id}/delete-eligibility");
        var eligActive = (await eligActiveResp.Content.ReadFromJsonAsync<ApiResponse<PlanDeletionEligibilityDto>>(JsonOptions))!.Data!;
        Assert.False(eligActive.CanDelete);
        Assert.Equal("PlanIsActive", eligActive.BlockingReasonCode);

        // Deactivate then verify delete eligibility and delete
        var deactResp = await admin.PatchAsync($"/api/Plans/{created.Id}/deactivate", null);
        Assert.Equal(HttpStatusCode.OK, deactResp.StatusCode);

        var eligInactiveResp = await admin.GetAsync($"/api/Plans/{created.Id}/delete-eligibility");
        var eligInactive = (await eligInactiveResp.Content.ReadFromJsonAsync<ApiResponse<PlanDeletionEligibilityDto>>(JsonOptions))!.Data!;
        Assert.True(eligInactive.CanDelete);

        var delResp = await admin.DeleteAsync($"/api/Plans/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, delResp.StatusCode);

        var afterDel = await admin.GetAsync($"/api/Plans/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, afterDel.StatusCode);
    }

    [Fact]
    public async Task Activate_Deactivate_GetById_And_Query_Sorting_And_Filtering_Cover_All_Branches()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");

        // Create inactive plan
        var createResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            Name: $"BranchPlan {Guid.NewGuid():N}"[..24],
            Description: "For activate/query coverage",
            IsActive: false,
            Prices:
            [
                new PlanPriceInput(BillingCycle.Monthly, 150m, "EGP", true),
                new PlanPriceInput(BillingCycle.Yearly, 1500m, "EGP", false),
            ],
            Limits: new PlanLimitsInput(2, 10, 5, 10, 5, 4, 2, 500, 100)));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var plan = (await createResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        // Duplicate name -> 409 Conflict
        var dupResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            Name: plan.Name,
            Description: null,
            IsActive: false,
            Prices: [new PlanPriceInput(BillingCycle.Monthly, 100m, "EGP", true)],
            Limits: new PlanLimitsInput(1, 1, 1, 1, 1, 1, 1, 10, 10)));
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

        // GetById returns full plan
        var getResp = await admin.GetAsync($"/api/Plans/{plan.Id}");
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        var fetched = (await getResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;
        Assert.Equal(plan.Name, fetched.Name);
        Assert.NotNull(fetched.ActiveSubscribersCount);

        // Activate & idempotent re-activate
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync($"/api/Plans/{plan.Id}/activate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync($"/api/Plans/{plan.Id}/activate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PatchAsync("/api/Plans/999999/activate", null)).StatusCode);

        // Deactivate & idempotent re-deactivate & not found
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync($"/api/Plans/{plan.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync($"/api/Plans/{plan.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PatchAsync("/api/Plans/999999/deactivate", null)).StatusCode);

        // Exercise query filters & sort columns
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/Plans?onlyActivated=true&sortBy=name&sortDescending=false")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/Plans?status=inactive&billing=monthly&sortBy=yearlyPrice&sortDescending=true")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/Plans?billing=yearly&sortBy=subscribers&sortDescending=false")).StatusCode);

        // Not found / empty endpoints
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/Plans/999999/subscribers")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/Plans/999999/activity")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/Plans/999999/delete-eligibility")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync("/api/Plans/999999")).StatusCode);

        // Restricted viewer GetById & GetAll omit subscriber counts
        var viewerRole = $"PlanView_{Guid.NewGuid():N}"[..20];
        await admin.PostAsJsonAsync("/api/platform/roles", new
        {
            name = viewerRole,
            description = "View + Create only",
            permissions = new[] { Permissions.Plans.View, Permissions.Plans.Create },
        });
        var viewerEmail = $"plan-viewer-{Guid.NewGuid():N}@taboor.com";
        await SeedUserAsync(viewerEmail, "Plan Viewer", "Pass123!", [viewerRole]);
        using var viewer = await CreateAuthenticatedClientAsync(viewerEmail);

        var viewerGet = (await (await viewer.GetAsync($"/api/Plans/{plan.Id}"))
            .Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;
        Assert.Null(viewerGet.ActiveSubscribersCount);

        var viewerList = (await (await viewer.GetAsync("/api/Plans?status=active"))
            .Content.ReadFromJsonAsync<ApiResponse<PagedResult<PlanDto>>>(JsonOptions))!.Data!;
        Assert.All(viewerList.Items, item => Assert.Null(item.ActiveSubscribersCount));

        // Creating an active plan without Platform.Plans.Activate is forbidden
        var createActiveForbidden = await viewer.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            Name: $"NoAct_{Guid.NewGuid():N}"[..20],
            Description: null,
            IsActive: true,
            Prices: [new PlanPriceInput(BillingCycle.Monthly, 100m, "EGP", true)],
            Limits: new PlanLimitsInput(1, 1, 1, 1, 1, 1, 1, 10, 10)));
        Assert.Equal(HttpStatusCode.Forbidden, createActiveForbidden.StatusCode);
    }

    [Fact]
    public async Task FieldLevel_Rbac_And_Privacy_Guards_Are_Enforced()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");

        var roleName = $"PlanEdit_{Guid.NewGuid():N}"[..20];
        var createRoleResp = await admin.PostAsJsonAsync("/api/platform/roles", new
        {
            name = roleName,
            description = "View and edit plan metadata only",
            permissions = new[] { Permissions.Plans.View, Permissions.Plans.Edit },
        });
        Assert.Equal(HttpStatusCode.Created, createRoleResp.StatusCode);

        var editorEmail = $"plan-editor-{Guid.NewGuid():N}@taboor.com";
        await SeedUserAsync(editorEmail, "Plan Editor Only", "Pass123!", [roleName]);

        var createdResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            Name: $"RBAC Plan {Guid.NewGuid():N}"[..24],
            Description: "Initial",
            IsActive: false,
            Prices: [new PlanPriceInput(BillingCycle.Monthly, 250m, "EGP", true)],
            Limits: new PlanLimitsInput(2, 5, 5, 5, 5, 2, 2, 100, 50)));
        var plan = (await createdResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        using var editor = await CreateAuthenticatedClientAsync(editorEmail);

        // Editor lacks ViewSubscribers -> summary omits ActiveSubscribers & subscribers/activity endpoints return 403
        var summaryResp = await editor.GetAsync("/api/Plans/summary");
        var summary = (await summaryResp.Content.ReadFromJsonAsync<ApiResponse<PlansSummaryDto>>(JsonOptions))!.Data!;
        Assert.Null(summary.ActiveSubscribers);

        var subsResp = await editor.GetAsync($"/api/Plans/{plan.Id}/subscribers");
        Assert.Equal(HttpStatusCode.Forbidden, subsResp.StatusCode);

        var actResp = await editor.GetAsync($"/api/Plans/{plan.Id}/activity");
        Assert.Equal(HttpStatusCode.Forbidden, actResp.StatusCode);

        // Editor lacks ManagePricing -> sending Prices returns 403
        var priceAttempt = await editor.PutAsJsonAsync($"/api/Plans/{plan.Id}", new UpdatePlanRequest(
            plan.Name,
            "Trying price edit",
            Prices: [new PlanPriceInput(BillingCycle.Monthly, 999m, "EGP", true)],
            Limits: null,
            ConcurrencyStamp: plan.ConcurrencyStamp));
        Assert.Equal(HttpStatusCode.Forbidden, priceAttempt.StatusCode);

        // Editor lacks ManageLimits -> sending Limits returns 403
        var limitAttempt = await editor.PutAsJsonAsync($"/api/Plans/{plan.Id}", new UpdatePlanRequest(
            plan.Name,
            "Trying limit edit",
            Prices: null,
            Limits: new PlanLimitsInput(99, 99, 99, 99, 99, 99, 99, 99, 99),
            ConcurrencyStamp: plan.ConcurrencyStamp));
        Assert.Equal(HttpStatusCode.Forbidden, limitAttempt.StatusCode);

        // Editor updating only Name + Description succeeds
        var nameOnly = await editor.PutAsJsonAsync($"/api/Plans/{plan.Id}", new UpdatePlanRequest(
            $"{plan.Name} Renamed",
            "Allowed edit",
            Prices: null,
            Limits: null,
            ConcurrencyStamp: plan.ConcurrencyStamp));
        Assert.Equal(HttpStatusCode.OK, nameOnly.StatusCode);
    }

    [Fact]
    public async Task Subscription_Snapshots_Preserve_Contracted_Terms_And_Support_RenewalMode()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");

        // 1. Create active plan at 300 EGP/month, MaxBranches = 1
        var planResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            Name: $"SnapPlan {Guid.NewGuid():N}"[..24],
            Description: "Snapshot test plan",
            IsActive: true,
            Prices: [new PlanPriceInput(BillingCycle.Monthly, 300m, "EGP", true)],
            Limits: new PlanLimitsInput(1, 5, 5, 5, 5, 2, 2, 100, 50)));
        var plan = (await planResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        // 2. Create tenant on this plan
        var slug = $"snap-{Guid.NewGuid():N}"[..16];
        var tenantResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            Name: "Snapshot Clinic",
            Slug: slug,
            ContactEmail: $"{slug}@taboor.com",
            ContactPhone: "01012345678",
            LogoUrl: null,
            OwnerFullName: "Owner Snap",
            OwnerEmail: $"owner-{slug}@taboor.com",
            OwnerPhone: "01012345679",
            OwnerJobTitle: "Director",
            PlanId: plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly));
        Assert.Equal(HttpStatusCode.Created, tenantResp.StatusCode);
        var createdTenantJson = await tenantResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions);
        var tenantId = createdTenantJson!.Data.GetProperty("id").GetGuid();
        var tenant = (await (await admin.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(300m, tenant.CurrentSubscription!.Price);
        Assert.Equal(1, tenant.CurrentSubscription.MaxBranches);

        // 3. Admin raises plan price to 600 EGP and MaxBranches to 4
        var updatePlanResp = await admin.PutAsJsonAsync($"/api/Plans/{plan.Id}", new UpdatePlanRequest(
            plan.Name,
            plan.Description,
            Prices: [new PlanPriceInput(BillingCycle.Monthly, 600m, "EGP", true)],
            Limits: new PlanLimitsInput(4, 10, 5, 10, 5, 4, 2, 200, 100),
            ConcurrencyStamp: plan.ConcurrencyStamp));
        Assert.Equal(HttpStatusCode.OK, updatePlanResp.StatusCode);

        // 4. Tenant's existing snapshot remains 300 EGP / MaxBranches = 1
        var tenantBeforeRenew = (await (await admin.GetAsync($"/api/Tenants/{tenant.Id}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(300m, tenantBeforeRenew.CurrentSubscription!.Price);
        Assert.Equal(1, tenantBeforeRenew.CurrentSubscription.MaxBranches);

        // 5. Renew with KeepExistingTerms -> keeps 300 EGP / MaxBranches = 1
        var renewKeep = await admin.PostAsJsonAsync(
            $"/api/Tenants/{tenant.Id}/subscription/renew",
            new
            {
                renewalMode = RenewalMode.KeepExistingTerms,
                expectedConcurrencyStamp = tenantBeforeRenew.CurrentSubscription.ConcurrencyStamp
            });
        Assert.Equal(HttpStatusCode.OK, renewKeep.StatusCode);

        var tenantAfterKeep = (await (await admin.GetAsync($"/api/Tenants/{tenant.Id}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(300m, tenantAfterKeep.CurrentSubscription!.Price);
        Assert.Equal(1, tenantAfterKeep.CurrentSubscription.MaxBranches);

        // 6. Renew with ApplyCurrentPlanTerms -> adopts 600 EGP / MaxBranches = 4
        var renewApply = await admin.PostAsJsonAsync(
            $"/api/Tenants/{tenant.Id}/subscription/renew",
            new
            {
                renewalMode = RenewalMode.ApplyCurrentPlanTerms,
                expectedConcurrencyStamp = tenantAfterKeep.CurrentSubscription.ConcurrencyStamp
            });
        Assert.Equal(HttpStatusCode.OK, renewApply.StatusCode);

        var tenantAfterApply = (await (await admin.GetAsync($"/api/Tenants/{tenant.Id}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(600m, tenantAfterApply.CurrentSubscription!.Price);
        Assert.Equal(4, tenantAfterApply.CurrentSubscription.MaxBranches);

        // 7. Referenced plan cannot be deleted even if deactivated
        await admin.PatchAsync($"/api/Plans/{plan.Id}/deactivate", null);
        var eligResp = await admin.GetAsync($"/api/Plans/{plan.Id}/delete-eligibility");
        var elig = (await eligResp.Content.ReadFromJsonAsync<ApiResponse<PlanDeletionEligibilityDto>>(JsonOptions))!.Data!;
        Assert.False(elig.CanDelete);
        Assert.Equal("PlanHasSubscriptions", elig.BlockingReasonCode);

        var blockedDelete = await admin.DeleteAsync($"/api/Plans/{plan.Id}");
        Assert.Equal(HttpStatusCode.Conflict, blockedDelete.StatusCode);

        // 8. Subscribers & Activity endpoints return audit and subscriber rows for PlatformAdmin
        var subsResp = await admin.GetAsync($"/api/Plans/{plan.Id}/subscribers");
        var subs = (await subsResp.Content.ReadFromJsonAsync<ApiResponse<PagedResult<PlanSubscriberDto>>>(JsonOptions))!.Data!;
        Assert.Contains(subs.Items, s => s.TenantId == tenant.Id && s.AgreedPrice == 600m);

        var actResp = await admin.GetAsync($"/api/Plans/{plan.Id}/activity");
        var acts = (await actResp.Content.ReadFromJsonAsync<ApiResponse<PagedResult<PlanActivityDto>>>(JsonOptions))!.Data!;
        Assert.True(acts.TotalCount >= 2);
    }

    [Fact]
    public async Task CreatePlan_Requires_ManagePricing_And_ManageLimits_Permissions()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");

        // 1. Create + ManageLimits (missing ManagePricing) -> 403 Forbidden
        var noPriceRole = $"NoPrice_{Guid.NewGuid():N}"[..20];
        await admin.PostAsJsonAsync("/api/platform/roles", new
        {
            name = noPriceRole,
            description = "Create + Limits only",
            permissions = new[] { Permissions.Plans.View, Permissions.Plans.Create, Permissions.Plans.ManageLimits },
        });
        var noPriceEmail = $"noprice-{Guid.NewGuid():N}@taboor.com";
        await SeedUserAsync(noPriceEmail, "No Price Creator", "Pass123!", [noPriceRole]);
        using var noPriceClient = await CreateAuthenticatedClientAsync(noPriceEmail);

        var cmd = new CreatePlanCommand(
            Name: $"AuthPlan_{Guid.NewGuid():N}"[..22],
            Description: "Test",
            IsActive: false,
            Prices: [new PlanPriceInput(BillingCycle.Monthly, 100m, "EGP", true)],
            Limits: new PlanLimitsInput(1, 1, 1, 1, 1, 1, 1, 10, 10));

        Assert.Equal(HttpStatusCode.Forbidden, (await noPriceClient.PostAsJsonAsync("/api/Plans", cmd)).StatusCode);

        // 2. Create + ManagePricing (missing ManageLimits) -> 403 Forbidden
        var noLimitRole = $"NoLim_{Guid.NewGuid():N}"[..20];
        await admin.PostAsJsonAsync("/api/platform/roles", new
        {
            name = noLimitRole,
            description = "Create + Pricing only",
            permissions = new[] { Permissions.Plans.View, Permissions.Plans.Create, Permissions.Plans.ManagePricing },
        });
        var noLimitEmail = $"nolim-{Guid.NewGuid():N}@taboor.com";
        await SeedUserAsync(noLimitEmail, "No Limit Creator", "Pass123!", [noLimitRole]);
        using var noLimitClient = await CreateAuthenticatedClientAsync(noLimitEmail);

        Assert.Equal(HttpStatusCode.Forbidden, (await noLimitClient.PostAsJsonAsync("/api/Plans", cmd)).StatusCode);

        // 3. Create + ManagePricing + ManageLimits (IsActive = false) -> 201 Created
        var fullCreateRole = $"FullCr_{Guid.NewGuid():N}"[..20];
        await admin.PostAsJsonAsync("/api/platform/roles", new
        {
            name = fullCreateRole,
            description = "Create + Pricing + Limits",
            permissions = new[]
            {
                Permissions.Plans.View,
                Permissions.Plans.Create,
                Permissions.Plans.ManagePricing,
                Permissions.Plans.ManageLimits
            },
        });
        var fullCreateEmail = $"fullcr-{Guid.NewGuid():N}@taboor.com";
        await SeedUserAsync(fullCreateEmail, "Full Creator", "Pass123!", [fullCreateRole]);
        using var fullClient = await CreateAuthenticatedClientAsync(fullCreateEmail);

        Assert.Equal(HttpStatusCode.Created, (await fullClient.PostAsJsonAsync("/api/Plans", cmd)).StatusCode);
    }

    [Fact]
    public async Task PlanMutation_RollsBack_When_AuditLog_Fails()
    {
        using var failingFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAuditLogService>();
                services.AddScoped<IAuditLogService, ThrowingAuditLogService>();
            });
        });

        using var scope = failingFactory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var adminUser = await userManager.FindByEmailAsync("admin@taboor.com")
            ?? throw new InvalidOperationException("Admin not found.");
        var jwt = await tokenService.GenerateAccessToken(adminUser);

        using var client = failingFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        var planName = $"AuditRollback_{Guid.NewGuid():N}"[..24];
        var resp = await client.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            Name: planName,
            Description: "Should roll back",
            IsActive: false,
            Prices: [new PlanPriceInput(BillingCycle.Monthly, 100m, "EGP", true)],
            Limits: new PlanLimitsInput(1, 1, 1, 1, 1, 1, 1, 10, 10)));

        Assert.Equal(HttpStatusCode.InternalServerError, resp.StatusCode);

        using var verifyScope = failingFactory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Plans.AnyAsync(p => p.Name == planName));
    }

    private sealed class ThrowingAuditLogService : IAuditLogService
    {
        public Task WriteAsync(AuditLogEntry entry, bool saveChanges = false, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated audit log failure.");

        public Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated audit log failure.");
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

    private async Task<string> SeedUserAsync(string email, string fullName, string password, string[]? roles = null)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            FullName = fullName,
            Email = email,
            UserName = email,
            IsActivated = true,
            EmailConfirmed = true
        };
        var res = await userManager.CreateAsync(user, password);
        Assert.True(res.Succeeded, string.Join(", ", res.Errors.Select(e => e.Description)));
        if (roles is { Length: > 0 })
        {
            await userManager.AddToRolesAsync(user, roles);
        }
        return user.Id;
    }

    private sealed class NoOpEmailSender : IEmailSender
    {
        public Task SendEmailAsync(string email, string subject, string htmlMessage, string? plainTextMessage = null)
            => Task.CompletedTask;
    }
}
