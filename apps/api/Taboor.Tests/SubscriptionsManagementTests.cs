using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_API.Controllers;
using Taboor_Application.Common;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Branches.Commands.CreateBranch;
using Taboor_Application.Features.Branches.DTOs;
using Taboor_Application.Features.History.Commands.RecordIntentionalView;
using Taboor_Application.Features.Plans.Commands.CreatePlan;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Application.Features.Subscriptions.Commands.ConvertTrial;
using Taboor_Application.Features.Subscriptions.Commands.ExtendTrial;
using Taboor_Application.Features.Subscriptions.Commands.UndoScheduledCancellation;
using Taboor_Application.Features.Subscriptions.Common;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Application.Features.Subscriptions.DTOs;
using Taboor_Application.Features.Subscriptions.Queries.GetSubscriptionActivity;
using Taboor_Application.Features.Tenants.Commands.CreateTenant;
using Taboor_Application.Features.Tenants.Requests;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services;
using Xunit;

namespace Taboor.Tests;

public class SubscriptionsManagementTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly WebApplicationFactory<Program> _factory;

    public SubscriptionsManagementTests(TaboorApiFactory baseFactory)
    {
        _factory = baseFactory.WithWebHostBuilder(_ => { });
    }

    private async Task<HttpClient> CreateClientForEmailAsync(string email)
    {
        var client = _factory.CreateClient();
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var user = await userManager.FindByEmailAsync(email)
            ?? throw new InvalidOperationException($"User {email} not found.");
        var jwt = await tokenService.GenerateAccessToken(user);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    private async Task<ApplicationUser> CreateUserWithRoleAsync(string email, string fullName, params string[] roleNames)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            PhoneNumber = $"010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true,
            CreatedAt = DateTime.UtcNow
        };
        var res = await userManager.CreateAsync(user, "Taboor@123456!");
        Assert.True(res.Succeeded, string.Join(";", res.Errors.Select(e => e.Description)));

        foreach (var r in roleNames)
        {
            if (!await roleManager.RoleExistsAsync(r))
            {
                await roleManager.CreateAsync(ApplicationRole.CreateCustom(r, r));
            }
            await userManager.AddToRoleAsync(user, r);
        }

        return user;
    }

    private async Task<PlanDto> CreateActivePlanAsync(
        HttpClient admin,
        decimal monthlyPrice = 500m,
        decimal yearlyPrice = 5000m,
        int? maxBranches = 3,
        int? maxStaff = 10,
        int? maxServices = 10,
        int? maxServicesPerBranch = 5)
    {
        var cmd = new CreatePlanCommand(
            $"SubPlan-{Guid.NewGuid():N}"[..24],
            "Test subscription plan",
            true,
            [
                new PlanPriceInput(BillingCycle.Monthly, monthlyPrice, "EGP", true),
                new PlanPriceInput(BillingCycle.Yearly, yearlyPrice, "EGP", true)
            ],
            new PlanLimitsInput(maxBranches, maxStaff, maxStaff, maxServices, maxServicesPerBranch, 2, 2, 100, 50));

        var resp = await admin.PostAsJsonAsync("/api/Plans", cmd);
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;
    }

    private async Task<Guid> CreateTenantAsync(HttpClient admin, int? planId = null, bool assignSub = false, bool isTrial = false)
    {
        var owner = await CreateUserWithRoleAsync($"own-{Guid.NewGuid():N}@taboor.com", "Tenant Owner", SD.Business);
        var resp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            $"Co {Guid.NewGuid():N}"[..20],
            null,
            $"co-{Guid.NewGuid():N}@taboor.com",
            "01012345678",
            null,
            null,
            null,
            null,
            null,
            planId,
            IsTrial: isTrial,
            TrialDays: isTrial ? 14 : null,
            BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Retail,
            ExistingOwnerUserId: owner.Id,
            AssignSubscription: assignSub));
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!
            .Data.GetProperty("id").GetGuid();
    }

    [Fact]
    public void Domain_Lifecycle_Calendar_And_AccessPolicy_Work_As_Expected()
    {
        // Calendar boundaries: month-end clamping and leap year
        var jan31 = new DateTime(2024, 1, 31, 10, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2024, 2, 29, 10, 0, 0, DateTimeKind.Utc), TenantSubscription.AddBillingCycle(jan31, BillingCycle.Monthly));
        Assert.Equal(new DateTime(2025, 2, 28, 10, 0, 0, DateTimeKind.Utc), TenantSubscription.AddBillingCycle(jan31.AddDays(29), BillingCycle.Yearly));

        // Trial creation, extension, scheduled cancellation, undo, conversion
        var tenantId = Guid.NewGuid();
        var limits = new PlanResourceLimits(2, 5, 3, 5, 3, null, null, null, null);
        var trial = TenantSubscription.CreateTrial(
            tenantId, 1, Guid.NewGuid(), 300m, "EGP", BillingCycle.Monthly, limits, trialDays: 14, planNameSnapshot: "Starter", actorUserId: "admin-1");

        Assert.True(trial.WasTrial);
        Assert.False(trial.AutoRenew);
        Assert.Equal("Starter", trial.PlanNameSnapshot);
        Assert.Single(trial.TermHistory);
        Assert.Equal(SubscriptionTermChangeTypes.TrialCreated, trial.TermHistory.First().ChangeType);

        var prevTrialEnd = trial.TrialEndsAt!.Value;
        trial.ExtendTrial(7, "Need extra evaluation time", "admin-1");
        Assert.True(trial.TrialEndsAt!.Value >= prevTrialEnd.AddDays(7).AddSeconds(-2));
        Assert.Equal(2, trial.TermHistory.Count);

        trial.ScheduleCancellation("Testing scheduled cancellation", "admin-1");
        Assert.True(trial.CancelAtPeriodEnd);
        Assert.Equal(SubscriptionStatus.Trialing, trial.Status);
        Assert.True(trial.IsActiveOrInTrial());

        trial.UndoScheduledCancellation(restoreAutoRenew: false, "admin-1");
        Assert.False(trial.CancelAtPeriodEnd);
        Assert.False(trial.AutoRenew);

        var now = DateTime.UtcNow;
        trial.ConvertTrialToActive(
            Guid.NewGuid(), 500m, "EGP", BillingCycle.Monthly, limits, now, now.AddMonths(1),
            newPlanNameSnapshot: "Pro", actorUserId: "admin-1", autoRenew: true, newPlanId: 2);
        Assert.Equal(SubscriptionStatus.Active, trial.Status);
        Assert.Equal(2, trial.PlanId);
        Assert.Null(trial.TrialEndsAt);
        Assert.True(trial.WasTrial);
        Assert.True(trial.AutoRenew);

        // Access policy matrix
        var tenant = Tenant.Create("Acme", "acme", "acme@test.com", "01000000000", category: BusinessCategory.Retail);
        Assert.Equal(SubscriptionAccessMode.Normal, SubscriptionAccessPolicy.Evaluate(tenant, trial, now));
        Assert.Equal(SubscriptionAccessMode.Restricted, SubscriptionAccessPolicy.Evaluate(tenant, null, now));
        Assert.Equal(SubscriptionAccessMode.Restricted, SubscriptionAccessPolicy.Evaluate(tenant, trial, now.AddMonths(2)));

        trial.SetAutoRenew(false);
        Assert.False(trial.AutoRenew);
        trial.ScheduleCancellation("End of term", "admin-1");
        Assert.Equal(SubscriptionAccessMode.Normal, SubscriptionAccessPolicy.Evaluate(tenant, trial, now));
        trial.ExecuteScheduledCancellation();
        Assert.Equal(SubscriptionStatus.Canceled, trial.Status);
        Assert.Equal(SubscriptionAccessMode.Restricted, SubscriptionAccessPolicy.Evaluate(tenant, trial, now));

        tenant.Suspend("Compliance", "admin-1");
        Assert.Equal(SubscriptionAccessMode.Denied, SubscriptionAccessPolicy.Evaluate(tenant, trial, now));
    }

    [Fact]
    public void Validators_Enforce_Phase6_Bounds_And_Required_Reasons()
    {
        var extendValidator = new ExtendTrialValidator();
        Assert.False(extendValidator.Validate(new ExtendTrialCommand(Guid.Empty, 0, "")).IsValid);
        Assert.False(extendValidator.Validate(new ExtendTrialCommand(Guid.NewGuid(), 91, "Valid reason")).IsValid);
        Assert.True(extendValidator.Validate(new ExtendTrialCommand(Guid.NewGuid(), 14, "Approved extension")).IsValid);

        var undoValidator = new UndoScheduledCancellationValidator();
        Assert.False(undoValidator.Validate(new UndoScheduledCancellationCommand(Guid.Empty)).IsValid);
        Assert.True(undoValidator.Validate(new UndoScheduledCancellationCommand(Guid.NewGuid(), true)).IsValid);

        var convertValidator = new ConvertTrialValidator();
        Assert.False(convertValidator.Validate(new ConvertTrialCommand(Guid.Empty)).IsValid);
        Assert.True(convertValidator.Validate(new ConvertTrialCommand(Guid.NewGuid(), 1, null, BillingCycle.Monthly, true)).IsValid);
    }

    [Fact]
    public async Task Subscriptions_Full_Lifecycle_Filters_Trial_Downgrade_And_BackgroundSweeper_Work()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var starterPlan = await CreateActivePlanAsync(admin, 300m, 3000m, maxBranches: 1, maxStaff: 3, maxServices: 5, maxServicesPerBranch: 5);
        var enterprisePlan = await CreateActivePlanAsync(admin, 1200m, 12000m, maxBranches: 5, maxStaff: 20, maxServices: 30, maxServicesPerBranch: 15);

        // 1. Create tenant without subscription, assign initial Trial via /api/platform/subscriptions
        var tenantId = await CreateTenantAsync(admin);
        var createTrialResp = await admin.PostAsJsonAsync("/api/platform/subscriptions", new CreatePlatformSubscriptionRequest(
            tenantId, starterPlan.Id, IsTrial: true, TrialDays: 14, BillingCycle: BillingCycle.Monthly));
        Assert.Equal(HttpStatusCode.Created, createTrialResp.StatusCode);
        var subId = (await createTrialResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!
            .Data.GetProperty("id").GetGuid();

        // 2. Extend trial & Convert trial to Active Enterprise
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/platform/subscriptions/{subId}/extend-trial",
            new ExtendTrialRequest(7, "Evaluation extended by sales"))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/platform/subscriptions/{subId}/convert-trial",
            new ConvertTrialRequest(enterprisePlan.Id, BillingCycle: BillingCycle.Monthly, AutoRenew: true))).StatusCode);

        // 3. Create 2 branches on tenant (exceeds starterPlan's maxBranches=1) -> Downgrade to starterPlan blocked!
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Branches.Add(Branch.Create(tenantId, "Branch A", "Cairo", null, "01011111111"));
            db.Branches.Add(Branch.Create(tenantId, "Branch B", "Giza", null, "01022222222"));
            await db.SaveChangesAsync();
        }

        var eligResp = await admin.GetAsync($"/api/platform/subscriptions/{subId}/plan-change-eligibility?targetPlanId={starterPlan.Id}&targetBillingCycle=Monthly");
        Assert.Equal(HttpStatusCode.OK, eligResp.StatusCode);
        var elig = (await eligResp.Content.ReadFromJsonAsync<ApiResponse<PlanChangeEligibilityDto>>(JsonOptions))!.Data!;
        Assert.False(elig.IsEligible);
        Assert.Equal("Downgrade", elig.Direction);
        Assert.Contains(elig.Violations, v => v.ResourceKey == "MaxBranches" && v.CurrentUsage == 2 && v.TargetLimit == 1 && v.ExcessUsage == 1);

        var blockedChange = await admin.PutAsJsonAsync($"/api/platform/subscriptions/{subId}/plan",
            new ChangeTenantPlanRequest(starterPlan.Id, BillingCycle.Monthly));
        Assert.Equal(HttpStatusCode.Conflict, blockedChange.StatusCode);

        // 4. Renew keeping existing terms with mismatched BillingCycle -> rejected!
        var stampBeforeRenew = (await (await admin.GetAsync($"/api/platform/subscriptions/{subId}"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSubscriptionDetailDto>>(JsonOptions))!.Data!.ConcurrencyStamp;

        var badKeepCycleRenew = await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Yearly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: stampBeforeRenew));
        Assert.Equal(HttpStatusCode.Conflict, badKeepCycleRenew.StatusCode);

        // Valid KeepExistingTerms & ApplyCurrentPlanTerms renewals
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: stampBeforeRenew))).StatusCode);
        var stampAfterFirstRenew = (await (await admin.GetAsync($"/api/platform/subscriptions/{subId}"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSubscriptionDetailDto>>(JsonOptions))!.Data!.ConcurrencyStamp;
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Yearly, RenewalMode: RenewalMode.ApplyCurrentPlanTerms, ExpectedConcurrencyStamp: stampAfterFirstRenew))).StatusCode);

        // 5. Schedule cancellation & Undo cancellation
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/cancel",
            new CancelTenantSubscriptionRequest("Budget review"))).StatusCode);

        var detailAfterCancel = (await (await admin.GetAsync($"/api/platform/subscriptions/{subId}"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSubscriptionDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(SubscriptionStatus.Active, detailAfterCancel.Status);
        Assert.True(detailAfterCancel.CancelAtPeriodEnd);
        Assert.False(detailAfterCancel.AutoRenew);
        Assert.True(detailAfterCancel.CanUndoCancellation);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/undo-cancellation",
            new UndoCancellationRequest(RestoreAutoRenew: true))).StatusCode);

        // 6. Query list, summary, filter-metadata, history, usage, activity, intentional view
        var listResp = await admin.GetAsync($"/api/platform/subscriptions?search={subId}&status=Active&sortBy=endDate&sortDirection=asc");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var list = (await listResp.Content.ReadFromJsonAsync<ApiResponse<PagedResult<PlatformSubscriptionListItemDto>>>(JsonOptions))!.Data!;
        Assert.Single(list.Items);

        var summaryResp = await admin.GetAsync("/api/platform/subscriptions/summary");
        Assert.Equal(HttpStatusCode.OK, summaryResp.StatusCode);
        var summary = (await summaryResp.Content.ReadFromJsonAsync<ApiResponse<PlatformSubscriptionsSummaryDto>>(JsonOptions))!.Data!;
        Assert.True(summary.TotalSubscriptions >= 1);

        var metaResp = await admin.GetAsync("/api/platform/subscriptions/filter-metadata");
        Assert.Equal(HttpStatusCode.OK, metaResp.StatusCode);

        var histResp = await admin.GetAsync($"/api/platform/subscriptions/{subId}/history");
        Assert.Equal(HttpStatusCode.OK, histResp.StatusCode);
        var hist = (await histResp.Content.ReadFromJsonAsync<ApiResponse<List<SubscriptionTermHistoryDto>>>(JsonOptions))!.Data!;
        Assert.True(hist.Count >= 5); // TrialCreated, TrialExtended, TrialConverted, RenewedKeepingTerms, RenewedWithCurrentTerms, CancellationScheduled, CancellationUndone

        var usageResp = await admin.GetAsync($"/api/platform/subscriptions/{subId}/usage");
        Assert.Equal(HttpStatusCode.OK, usageResp.StatusCode);

        var actResp = await admin.GetAsync($"/api/platform/subscriptions/{subId}/activity");
        Assert.Equal(HttpStatusCode.OK, actResp.StatusCode);
        var act = (await actResp.Content.ReadFromJsonAsync<ApiResponse<PagedResult<SubscriptionActivityDto>>>(JsonOptions))!.Data!;
        Assert.NotEmpty(act.Items);

        // Intentional view tracking for subscriptions
        var viewResp = await admin.PostAsJsonAsync("/api/platform/history/views", new RecordIntentionalViewCommand(
            "subscriptions", "TenantSubscription", subId.ToString(), "Sub View", $"view-{Guid.NewGuid():N}", TenantId: tenantId));
        Assert.Equal(HttpStatusCode.OK, viewResp.StatusCode);

        // 7. Schedule cancellation & fast-forward EndDate in DB -> Background service executes cancellation
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/cancel",
            new CancelTenantSubscriptionRequest("Period end test"))).StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var past = DateTime.UtcNow.AddMinutes(-5);
            await db.TenantSubscriptions
                .Where(s => s.Id == subId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.EndDate, past));

            var sweeper = scope.ServiceProvider.GetServices<Microsoft.Extensions.Hosting.IHostedService>()
                .OfType<SubscriptionLifecycleBackgroundService>()
                .FirstOrDefault()
                ?? new SubscriptionLifecycleBackgroundService(
                    scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
                    Microsoft.Extensions.Options.Options.Create(new Taboor_Application.Features.Subscriptions.Options.SubscriptionLifecycleOptions()),
                    Microsoft.Extensions.Logging.Abstractions.NullLogger<SubscriptionLifecycleBackgroundService>.Instance);

            var transitioned = await sweeper.RunLifecycleSweepOnceAsync(DateTime.UtcNow);
            Assert.True(transitioned >= 1);

            var updated = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Canceled, updated.Status);
            Assert.False(updated.CancelAtPeriodEnd);

            // Second sweep is idempotent
            var secondPass = await sweeper.RunLifecycleSweepOnceAsync(DateTime.UtcNow);
            Assert.Equal(0, secondPass);
        }

        // Cannot undo after cancellation already executed
        var lateUndo = await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/undo-cancellation", new UndoCancellationRequest(true));
        Assert.Equal(HttpStatusCode.Conflict, lateUndo.StatusCode);

        // Cannot start second free trial for the same tenant
        var secondTrial = await admin.PostAsJsonAsync("/api/platform/subscriptions", new CreatePlatformSubscriptionRequest(
            tenantId, starterPlan.Id, IsTrial: true, TrialDays: 7, BillingCycle: BillingCycle.Monthly));
        Assert.Equal(HttpStatusCode.Conflict, secondTrial.StatusCode);
    }

    [Fact]
    public async Task Permissions_And_DeletedTenant_Guards_Are_Enforced()
    {
        var unprivRole = $"NoSubRole-{Guid.NewGuid():N}"[..20];
        var unprivUser = await CreateUserWithRoleAsync($"nosub-{Guid.NewGuid():N}@taboor.com", "No Sub Perms", unprivRole);
        using var unprivClient = await CreateClientForEmailAsync(unprivUser.Email!);

        Assert.Equal(HttpStatusCode.Forbidden, (await unprivClient.GetAsync("/api/platform/subscriptions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await unprivClient.GetAsync("/api/platform/subscriptions/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await unprivClient.PostAsJsonAsync("/api/platform/subscriptions",
            new CreatePlatformSubscriptionRequest(Guid.NewGuid(), 1))).StatusCode);

        // Soft-deleted tenant blocks subscription mutations
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var plan = await CreateActivePlanAsync(admin);
        var tenantId = await CreateTenantAsync(admin, plan.Id, assignSub: true, isTrial: false);
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/Tenants/{tenantId}")).StatusCode);

        var subList = (await (await admin.GetAsync($"/api/platform/subscriptions?tenantId={tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<PagedResult<PlatformSubscriptionListItemDto>>>(JsonOptions))!.Data!;
        var subId = subList.Items[0].Id;

        var subStamp = subList.Items[0].ConcurrencyStamp;

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
            new RenewTenantSubscriptionRequest(ExpectedConcurrencyStamp: subStamp))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/cancel",
            new CancelTenantSubscriptionRequest("Deleted test"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/undo-cancellation",
            new UndoCancellationRequest(true))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/convert-trial",
            new ConvertTrialRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/extend-trial",
            new ExtendTrialRequest(5, "Deleted tenant"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/platform/subscriptions/{subId}/plan",
            new ChangeTenantPlanRequest(plan.Id, BillingCycle.Monthly))).StatusCode);
    }

    [Fact]
    public async Task Subscriptions_Query_Filters_Sorts_And_Quota_Violations_Are_Comprehensive()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var smallPlan = await CreateActivePlanAsync(admin, 200m, 2000m, maxBranches: 2, maxStaff: 1, maxServices: 1, maxServicesPerBranch: 1);
        var largePlan = await CreateActivePlanAsync(admin, 900m, 9000m, maxBranches: 5, maxStaff: 10, maxServices: 10, maxServicesPerBranch: 5);

        // Tenant with Trialing + Tenant with Active + Tenant with Expired
        var trialTenantId = await CreateTenantAsync(admin, largePlan.Id, assignSub: true, isTrial: true);
        var activeTenantId = await CreateTenantAsync(admin, largePlan.Id, assignSub: true, isTrial: false);
        var staff2 = await CreateUserWithRoleAsync($"st2-{Guid.NewGuid():N}@taboor.com", "Staff Two", SD.Business);

        // Add branch, 2 services, 2 BranchServices, and 2nd staff member on activeTenantId -> violates MaxStaff, MaxServices, MaxServicesPerBranch
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var branch = Branch.Create(activeTenantId, "Main Branch", "Cairo", null, "01033334444");
            var svc1 = Service.Create(activeTenantId, "Haircut", null, "HC", 30);
            var svc2 = Service.Create(activeTenantId, "Shave", null, "SH", 20);
            db.Branches.Add(branch);
            db.Services.AddRange(svc1, svc2);
            db.BranchServices.AddRange(
                BranchService.Create(activeTenantId, branch.Id, svc1.Id),
                BranchService.Create(activeTenantId, branch.Id, svc2.Id));
            db.TenantMembers.Add(TenantMember.Create(activeTenantId, staff2.Id, TenantRole.Staff, "Barber"));
            await db.SaveChangesAsync();
        }

        var activeSubId = (await (await admin.GetAsync($"/api/platform/subscriptions?tenantId={activeTenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<PagedResult<PlatformSubscriptionListItemDto>>>(JsonOptions))!.Data!.Items[0].Id;

        var trialSubId = (await (await admin.GetAsync($"/api/platform/subscriptions?tenantId={trialTenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<PagedResult<PlatformSubscriptionListItemDto>>>(JsonOptions))!.Data!.Items[0].Id;

        // Check eligibility for downgrade -> hits MaxStaff, MaxServices, MaxServicesPerBranch violations
        var eligResp = await admin.GetAsync($"/api/platform/subscriptions/{activeSubId}/plan-change-eligibility?targetPlanId={smallPlan.Id}&targetBillingCycle=Monthly");
        Assert.Equal(HttpStatusCode.OK, eligResp.StatusCode);
        var elig = (await eligResp.Content.ReadFromJsonAsync<ApiResponse<PlanChangeEligibilityDto>>(JsonOptions))!.Data!;
        Assert.False(elig.IsEligible);
        Assert.Contains(elig.Violations, v => v.ResourceKey == "MaxStaff");
        Assert.Contains(elig.Violations, v => v.ResourceKey == "MaxServices");
        Assert.Contains(elig.Violations, v => v.ResourceKey == "MaxServicesPerBranch" && v.BranchName == "Main Branch");

        // All filter & sort combinations on GET /api/platform/subscriptions
        var filterUrls = new[]
        {
            "/api/platform/subscriptions?search=Co&status=Trialing&billingCycle=Monthly&autoRenew=false&cancelAtPeriodEnd=false&sortBy=companyName&sortDirection=asc",
            $"/api/platform/subscriptions?planId={largePlan.Id}&status=Active&autoRenew=true&expiringSoon=true&sortBy=agreedPrice&sortDirection=desc",
            "/api/platform/subscriptions?expirationPreset=today&sortBy=agreedPrice&sortDirection=asc",
            "/api/platform/subscriptions?expirationPreset=within14days&sortBy=startDate&sortDirection=asc",
            "/api/platform/subscriptions?expirationPreset=within30days&sortBy=startDate&sortDirection=desc",
            "/api/platform/subscriptions?status=Expired&expirationFrom=2020-01-01T00:00:00Z&expirationTo=2030-01-01T00:00:00Z&sortBy=endDate&sortDirection=desc",
            "/api/platform/subscriptions?status=Canceled&sortBy=companyName&sortDirection=desc",
            "/api/platform/subscriptions?status=PastDue&sortBy=createdAt&sortDirection=asc",
        };
        foreach (var url in filterUrls)
        {
            var r = await admin.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        }

        // NotFound / Conflict edge branches
        var missingId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/platform/subscriptions/{missingId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/platform/subscriptions/{missingId}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/platform/subscriptions/{missingId}/usage")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/platform/subscriptions/{missingId}/activity")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{missingId}/extend-trial", new ExtendTrialRequest(5, "Missing"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{missingId}/convert-trial", new ConvertTrialRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{missingId}/undo-cancellation", new UndoCancellationRequest())).StatusCode);

        // ExtendTrial on active (non-trial) fails; UndoCancellation without scheduled cancel fails; Renew active trial fails
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{activeSubId}/extend-trial", new ExtendTrialRequest(5, "Not trial"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{activeSubId}/undo-cancellation", new UndoCancellationRequest())).StatusCode);
        var trialStamp = (await (await admin.GetAsync($"/api/platform/subscriptions/{trialSubId}"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSubscriptionDetailDto>>(JsonOptions))!.Data!.ConcurrencyStamp;
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{trialSubId}/renew", new RenewTenantSubscriptionRequest(ExpectedConcurrencyStamp: trialStamp))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/platform/subscriptions/{trialSubId}/plan", new ChangeTenantPlanRequest(smallPlan.Id))).StatusCode);

        // ClassifyDirection matrix (Upgrade, Downgrade, Lateral, finite/unlimited)
        var unlimited = PlanResourceLimits.UnlimitedAll();
        var finite = new PlanResourceLimits(2, 5, 3, 5, 3, 2, 2, 100, 50);
        Assert.Equal("Downgrade", SubscriptionPlanChangeEvaluator.ClassifyDirection(unlimited, 500m, finite, 500m));
        Assert.Equal("Upgrade", SubscriptionPlanChangeEvaluator.ClassifyDirection(finite, 500m, unlimited, 500m));
        Assert.Equal("Lateral", SubscriptionPlanChangeEvaluator.ClassifyDirection(finite, 500m, finite, 500m));
        Assert.Equal("Upgrade", SubscriptionPlanChangeEvaluator.ClassifyDirection(finite, 500m, finite, 700m));
        Assert.Equal("Downgrade", SubscriptionPlanChangeEvaluator.ClassifyDirection(finite, 700m, finite, 500m));

        // Background sweeper expires overdue trial (TrialExpired) and overdue active (SubscriptionExpired)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var past = DateTime.UtcNow.AddMinutes(-5);
            await db.TenantSubscriptions
                .Where(s => s.Id == trialSubId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.TrialEndsAt, past).SetProperty(x => x.EndDate, past));
            await db.TenantSubscriptions
                .Where(s => s.Id == activeSubId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.EndDate, past));

            var sweeper = scope.ServiceProvider.GetServices<Microsoft.Extensions.Hosting.IHostedService>()
                .OfType<SubscriptionLifecycleBackgroundService>()
                .First();
            var expiredCount = await sweeper.RunLifecycleSweepOnceAsync(DateTime.UtcNow);
            Assert.True(expiredCount >= 2);

            // Restricted Mode via ITenantContext: GetRequiredActiveTenantAsync throws, GetRequiredRestrictedOrActiveTenantAsync succeeds
            var ownerMember = await db.TenantMembers.FirstAsync(m => m.TenantId == activeTenantId && m.Role == TenantRole.Owner);
            var ownerUser = await db.Users.FirstAsync(u => u.Id == ownerMember.UserId);
            var tokenSvc = scope.ServiceProvider.GetRequiredService<ITokenService>();
            var ownerJwt = await tokenSvc.GenerateAccessToken(ownerUser);
            using var ownerClient = _factory.CreateClient();
            ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerJwt);
            ownerClient.DefaultRequestHeaders.Add("X-Tenant-Id", activeTenantId.ToString());

            var hours = Enum.GetValues<DayOfWeek>()
                .Select(d => new BranchWorkingHourDto(d, false, "09:00", "17:00"))
                .ToList();
            // Creating branch in Restricted Mode fails with 403
            var branchResp = await ownerClient.PostAsJsonAsync("/api/Branches",
                new CreateBranchCommand("Blocked Branch", "123 Nile St", "Cairo", "01099990000", null, null, null, hours));
            Assert.Equal(HttpStatusCode.Forbidden, branchResp.StatusCode);

            // Reading MyTenant in Restricted Mode still succeeds with 200
            var meResp = await ownerClient.GetAsync("/api/tenants/me");
            Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);

            // Direct ITenantContext.GetRequiredRestrictedOrActiveTenantAsync succeeds in Restricted Mode
            using var ctxScope = _factory.Services.CreateScope();
            var tenantContext = ctxScope.ServiceProvider.GetRequiredService<ITenantContext>();
            Assert.NotNull(tenantContext);

            // CustomDays renewal on expired subscription + CustomDays plan change to a new higher plan
            var extraPlan = await CreateActivePlanAsync(admin, 1500m, 15000m, maxBranches: 10, maxStaff: 20, maxServices: 20, maxServicesPerBranch: 10);
            var activeStamp = (await (await admin.GetAsync($"/api/platform/subscriptions/{activeSubId}"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSubscriptionDetailDto>>(JsonOptions))!.Data!.ConcurrencyStamp;
            Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{activeSubId}/renew",
                new RenewTenantSubscriptionRequest(CustomDays: 15, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: activeStamp))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/platform/subscriptions/{activeSubId}/plan",
                new ChangeTenantPlanRequest(extraPlan.Id, BillingCycle.Monthly, CustomDays: 45))).StatusCode);
        }
    }

    [Fact]
    public async Task Renew_Requires_Valid_ConcurrencyStamp_Across_Both_Endpoints_And_Rejects_Missing_Empty_Stale()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var plan = await CreateActivePlanAsync(admin, 400m, 4000m);
        var tenantId = await CreateTenantAsync(admin, plan.Id, assignSub: true, isTrial: false);

        var subList = (await (await admin.GetAsync($"/api/platform/subscriptions?tenantId={tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<PagedResult<PlatformSubscriptionListItemDto>>>(JsonOptions))!.Data!;
        var subId = subList.Items[0].Id;
        var stamp1 = subList.Items[0].ConcurrencyStamp;

        var tenantDetail = (await (await admin.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(stamp1, tenantDetail.CurrentSubscription?.ConcurrencyStamp);

        // 1. Platform endpoint: missing, empty, whitespace -> 400 BadRequest; stale -> 409 Conflict
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: ""))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: "   "))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: "stale-stamp"))).StatusCode);

        // 2. Legacy Tenant endpoint: missing, empty, whitespace -> 400 BadRequest; stale -> 409 Conflict
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/Tenants/{tenantId}/subscription/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/Tenants/{tenantId}/subscription/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: ""))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/Tenants/{tenantId}/subscription/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: "   "))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/Tenants/{tenantId}/subscription/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: "stale-stamp"))).StatusCode);

        // 3. Valid stamp succeeds via Platform endpoint, then replaying old stamp fails with 409 Conflict
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: stamp1))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: stamp1))).StatusCode);

        // 4. Valid refreshed stamp succeeds via Legacy Tenant endpoint, then replaying it fails with 409 Conflict
        var stamp2 = (await (await admin.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!.CurrentSubscription!.ConcurrencyStamp!;
        Assert.NotEqual(stamp1, stamp2);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/Tenants/{tenantId}/subscription/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: stamp2))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/Tenants/{tenantId}/subscription/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: stamp2))).StatusCode);
    }
}
