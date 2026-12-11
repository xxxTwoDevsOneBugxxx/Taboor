using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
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
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.DTOs;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Plans.Commands.CreatePlan;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Application.Features.Roles.Commands.CreateRole;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Application.Features.Services.Commands.CreateService;
using Taboor_Application.Features.Services.DTOs;
using Taboor_Application.Features.Subscriptions.DTOs;
using Taboor_Application.Features.Tenants.Commands.CreateTenant;
using Taboor_Application.Features.Tenants.Requests;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services;
using Xunit;

namespace Taboor.Tests;

public class FeatureFlagsAndEntitlementsTests : IClassFixture<TaboorApiFactory>
{
    private readonly TaboorApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public FeatureFlagsAndEntitlementsTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void FeatureRegistry_Validates_Duplicates_UnknownDeps_Cycles_And_Scopes()
    {
        // Default registry is valid
        Assert.NotEmpty(FeatureRegistry.Default.All);
        Assert.True(FeatureRegistry.Default.IsValid(FeatureKeys.BranchManagement));
        Assert.Contains(FeatureKeys.AppointmentManagement, FeatureRegistry.Default.GetTransitiveDependencies(FeatureKeys.OnlineBooking));
        Assert.Contains(FeatureKeys.BranchManagement, FeatureRegistry.Default.GetTransitiveDependencies(FeatureKeys.OnlineBooking));

        // Duplicate key rejected
        var dup = new FeatureDefinition(
            "Features.Dup", FeatureCategories.Operations, FeatureLifecycleStatus.Available,
            true, true, false, true, [], "N", "D", "C");
        Assert.Throws<InvalidOperationException>(() => FeatureRegistry.Create([dup, dup]));

        // Unknown dependency rejected
        var unknownDep = new FeatureDefinition(
            "Features.A", FeatureCategories.Operations, FeatureLifecycleStatus.Available,
            true, true, false, true, ["Features.Missing"], "N", "D", "C");
        Assert.Throws<InvalidOperationException>(() => FeatureRegistry.Create([unknownDep]));

        // Cycle rejected
        var cycA = new FeatureDefinition(
            "Features.CycA", FeatureCategories.Operations, FeatureLifecycleStatus.Available,
            true, true, false, true, ["Features.CycB"], "N", "D", "C");
        var cycB = new FeatureDefinition(
            "Features.CycB", FeatureCategories.Operations, FeatureLifecycleStatus.Available,
            true, true, false, true, ["Features.CycA"], "N", "D", "C");
        Assert.Throws<InvalidOperationException>(() => FeatureRegistry.Create([cycA, cycB]));

        // Invalid scope combination (branch without tenant) rejected
        var badScope = new FeatureDefinition(
            "Features.BadScope", FeatureCategories.Operations, FeatureLifecycleStatus.Available,
            true, false, true, true, [], "N", "D", "C");
        Assert.Throws<InvalidOperationException>(() => FeatureRegistry.Create([badScope]));

        // Plan entitlement validation rejects Planned, Retired, Unknown, and missing prerequisites
        var retired = new FeatureDefinition(
            "Features.Old", FeatureCategories.Operations, FeatureLifecycleStatus.Retired,
            true, true, false, true, [], "N", "D", "C");
        var planned = new FeatureDefinition(
            "Features.Future", FeatureCategories.Operations, FeatureLifecycleStatus.Planned,
            true, true, false, true, [], "N", "D", "C");
        var prereq = new FeatureDefinition(
            "Features.Prereq", FeatureCategories.Operations, FeatureLifecycleStatus.Available,
            true, true, false, true, [], "N", "D", "C");
        var child = new FeatureDefinition(
            "Features.Child", FeatureCategories.Operations, FeatureLifecycleStatus.Available,
            true, true, false, true, ["Features.Prereq"], "N", "D", "C");
        var reg = FeatureRegistry.Create([retired, planned, prereq, child]);

        var errors = reg.ValidatePlanEntitlements(["Features.Old", "Features.Future", "Features.Child", "Features.Unknown"]);
        Assert.Equal(4, errors.Count);
        Assert.Empty(reg.ValidatePlanEntitlements(["Features.Prereq", "Features.Child"]));
    }

    [Fact]
    public async Task EndToEnd_GlobalFlags_PlanEntitlements_Overrides_Enforcement_And_Snapshots_Work()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");

        // 1. Create a plan with ONLY BranchManagement (omitting ServiceManagement)
        var planResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"FeatPlan-{Guid.NewGuid():N}"[..24],
            "Feature test plan",
            true,
            [
                new PlanPriceInput(BillingCycle.Monthly, 400m, "EGP", true),
                new PlanPriceInput(BillingCycle.Yearly, 4000m, "EGP", true)
            ],
            new PlanLimitsInput(5, 10, null, 10, 5, null, null, null, null),
            FeatureKeys: [FeatureKeys.BranchManagement]));
        Assert.Equal(HttpStatusCode.Created, planResp.StatusCode);
        var plan = (await planResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        // 2. Create Business Owner & Tenant on that plan
        var ownerEmail = $"fown-{Guid.NewGuid():N}@taboor.com";
        var owner = await CreateUserWithRoleAsync(ownerEmail, "Feature Owner", SD.Business);

        var tenantResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            $"FeatCo-{Guid.NewGuid():N}"[..20],
            null,
            $"fc-{Guid.NewGuid():N}"[..12] + "@co.eg",
            "01011223344",
            null, null, null, null, null,
            plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Retail,
            ExistingOwnerUserId: owner.Id));
        Assert.Equal(HttpStatusCode.Created, tenantResp.StatusCode);
        var tenantId = (await tenantResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        using var ownerClient = await CreateClientForUserAsync(owner, tenantId);

        // 3. BranchManagement is entitled -> POST /api/Branches succeeds
        var hours = Enum.GetValues<DayOfWeek>().Select(d => new BranchWorkingHourDto(d, true, "09:00", "17:00")).ToList();
        var branchResp = await ownerClient.PostAsJsonAsync("/api/Branches",
            new CreateBranchCommand("Main Branch", "10 Nile", "Cairo", "01012345678", null, null, null, hours));
        Assert.Equal(HttpStatusCode.Created, branchResp.StatusCode);
        var branchId = (await branchResp.Content.ReadFromJsonAsync<ApiResponse<BranchDto>>(JsonOptions))!.Data!.Id;

        // 4. ServiceManagement is NOT entitled -> POST /api/Services returns 403 Forbidden
        var svcBlockedResp = await ownerClient.PostAsJsonAsync("/api/Services",
            new CreateServiceCommand("Haircut", "Cut", "HC", 30, 100m, [branchId]));
        Assert.Equal(HttpStatusCode.Forbidden, svcBlockedResp.StatusCode);

        // 5. Grant Tenant-level Enabled override for ServiceManagement -> POST /api/Services succeeds!
        var grantTenantOvResp = await admin.PostAsJsonAsync("/api/platform/features/overrides",
            new UpsertFeatureOverrideRequest(
                FeatureKeys.ServiceManagement,
                FeatureOverrideScope.Tenant,
                tenantId,
                null,
                FeatureOverrideState.Enabled,
                FeatureRestrictionMode.None,
                "Temporary pilot access",
                DateTime.UtcNow.AddDays(7)));
        Assert.Equal(HttpStatusCode.OK, grantTenantOvResp.StatusCode);
        var tenantOvId = (await grantTenantOvResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        var svcAllowedResp = await ownerClient.PostAsJsonAsync("/api/Services",
            new CreateServiceCommand("Haircut", "Cut", "HC", 30, 100m, [branchId]));
        Assert.Equal(HttpStatusCode.Created, svcAllowedResp.StatusCode);
        var serviceId = (await svcAllowedResp.Content.ReadFromJsonAsync<ApiResponse<ServiceDto>>(JsonOptions))!.Data!.Id;

        // 6. Branch-level Disabled (Restricted) override blocks new branch assignment, while tenant-level Disabled cannot be weakened by branch Enabled
        var branchDisableResp = await admin.PostAsJsonAsync("/api/platform/features/overrides",
            new UpsertFeatureOverrideRequest(
                FeatureKeys.ServiceManagement,
                FeatureOverrideScope.Branch,
                tenantId,
                branchId,
                FeatureOverrideState.Disabled,
                FeatureRestrictionMode.Restricted,
                "Branch audit pause",
                DateTime.UtcNow.AddDays(7)));
        Assert.Equal(HttpStatusCode.OK, branchDisableResp.StatusCode);
        var branchOvId = (await branchDisableResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        // Deactivating existing branch assignment works under Restricted (ManageExisting), while activating (NewUsage) is 403
        var deactivateAssign = await ownerClient.PutAsJsonAsync($"/api/Services/{serviceId}/branches/{branchId}", new { isActive = false });
        Assert.Equal(HttpStatusCode.OK, deactivateAssign.StatusCode);
        var activateAssignBlocked = await ownerClient.PutAsJsonAsync($"/api/Services/{serviceId}/branches/{branchId}", new { isActive = true });
        Assert.Equal(HttpStatusCode.Forbidden, activateAssignBlocked.StatusCode);

        // Revoke branch override -> assignment works again
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/features/overrides/{branchOvId}/revoke",
            new RevokeFeatureOverrideRequest("Audit complete"))).StatusCode);

        // Tenant-level Disabled override cannot be bypassed by Branch Enabled override
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/platform/features/overrides/{tenantOvId}",
            new UpsertFeatureOverrideRequest(
                FeatureKeys.ServiceManagement,
                FeatureOverrideScope.Tenant,
                tenantId,
                null,
                FeatureOverrideState.Disabled,
                FeatureRestrictionMode.FullDisable,
                "Tenant-level disable"))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/platform/features/overrides",
            new UpsertFeatureOverrideRequest(
                FeatureKeys.ServiceManagement,
                FeatureOverrideScope.Branch,
                tenantId,
                branchId,
                FeatureOverrideState.Enabled,
                FeatureRestrictionMode.None,
                "Attempted branch bypass"))).StatusCode);

        // Read on Services must now be 403 because tenant-level FullDisable wins!
        Assert.Equal(HttpStatusCode.Forbidden, (await ownerClient.GetAsync("/api/Services")).StatusCode);

        // 7. Global FullDisable overrides everything, and Global Restore restores BranchManagement
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/platform/features/{FeatureKeys.BranchManagement}/global",
            new UpdateGlobalFeatureFlagRequest(false, FeatureRestrictionMode.FullDisable, "Emergency maintenance", DateTime.UtcNow.AddDays(1)))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ownerClient.GetAsync("/api/Branches")).StatusCode);

        // Core Platform Admin endpoints remain unaffected!
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/platform/features")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/platform/features/summary")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/platform/features/{FeatureKeys.BranchManagement}/global",
            new UpdateGlobalFeatureFlagRequest(true, FeatureRestrictionMode.None, "Maintenance completed"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ownerClient.GetAsync("/api/Branches")).StatusCode);

        // 8. Plan Entitlement Update affects FUTURE terms only (KeepExistingTerms preserves old snapshot, ApplyCurrentPlanTerms captures new snapshot)
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/platform/features/plans/{plan.Id}",
            new UpdatePlanEntitlementsRequest([FeatureKeys.BranchManagement, FeatureKeys.ServiceManagement]))).StatusCode);

        var subList = (await (await admin.GetAsync($"/api/platform/subscriptions?tenantId={tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<PagedResult<PlatformSubscriptionListItemDto>>>(JsonOptions))!.Data!;
        var subId = subList.Items[0].Id;
        var stamp1 = subList.Items[0].ConcurrencyStamp;

        var detailBeforeRenew = (await (await admin.GetAsync($"/api/platform/subscriptions/{subId}"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSubscriptionDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal([FeatureKeys.BranchManagement], detailBeforeRenew.EntitledFeatureKeys);

        // Renew KeepExistingTerms -> still only BranchManagement
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: stamp1))).StatusCode);

        var detailAfterKeep = (await (await admin.GetAsync($"/api/platform/subscriptions/{subId}"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSubscriptionDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal([FeatureKeys.BranchManagement], detailAfterKeep.EntitledFeatureKeys);

        // Renew ApplyCurrentPlanTerms -> now captures BranchManagement + ServiceManagement and archives old term
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/subscriptions/{subId}/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.ApplyCurrentPlanTerms, ExpectedConcurrencyStamp: detailAfterKeep.ConcurrencyStamp))).StatusCode);

        var detailAfterApply = (await (await admin.GetAsync($"/api/platform/subscriptions/{subId}"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSubscriptionDetailDto>>(JsonOptions))!.Data!;
        Assert.Contains(FeatureKeys.BranchManagement, detailAfterApply.EntitledFeatureKeys!);
        Assert.Contains(FeatureKeys.ServiceManagement, detailAfterApply.EntitledFeatureKeys!);

        var termHistory = (await (await admin.GetAsync($"/api/platform/subscriptions/{subId}/history"))
            .Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<SubscriptionTermHistoryDto>>>(JsonOptions))!.Data!;
        Assert.NotEmpty(termHistory);
        Assert.Equal([FeatureKeys.BranchManagement], termHistory[0].EntitledFeatureKeys);

        // 9. Tenant-facing contract (/api/tenants/me/features) hides Planned features
        var myFeaturesResp = await ownerClient.GetAsync("/api/tenants/me/features");
        Assert.Equal(HttpStatusCode.OK, myFeaturesResp.StatusCode);
        var myFeatures = (await myFeaturesResp.Content.ReadFromJsonAsync<ApiResponse<BusinessFeaturesContractDto>>(JsonOptions))!.Data!;
        Assert.DoesNotContain(myFeatures.Features, f => f.FeatureKey == FeatureKeys.QueueManagement);
        Assert.Contains(myFeatures.Features, f => f.FeatureKey == FeatureKeys.BranchManagement);
    }

    [Fact]
    public async Task Permissions_PlannedLifecycle_And_ExpirationSweep_Are_Enforced()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");

        // Create a custom role with ONLY Platform.Plans.Edit + Platform.Plans.View (no Platform.Features.*)
        var roleName = $"PlanOnly-{Guid.NewGuid():N}"[..20];
        var roleResp = await admin.PostAsJsonAsync("/api/platform/roles", new CreateRoleCommand(
            roleName, "Plans only", [Permissions.Plans.View, Permissions.Plans.Edit]));
        Assert.Equal(HttpStatusCode.Created, roleResp.StatusCode);

        var staffEmail = $"planonly-{Guid.NewGuid():N}@taboor.com";
        var staffUser = await CreateUserWithRoleAsync(staffEmail, "Plan Only User", roleName);
        using var staffClient = await CreateClientForUserAsync(staffUser);

        // Cannot access Features endpoints
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.GetAsync("/api/platform/features")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.PutAsJsonAsync($"/api/platform/features/{FeatureKeys.BranchManagement}/global",
            new UpdateGlobalFeatureFlagRequest(false, FeatureRestrictionMode.FullDisable, "No perm"))).StatusCode);

        // Planned feature cannot be globally activated or added to a plan
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/platform/features/{FeatureKeys.QueueManagement}/global",
            new UpdateGlobalFeatureFlagRequest(true, FeatureRestrictionMode.None, "Enable planned"))).StatusCode);

        // Background expiration sweep expires overdue global restriction & override idempotently
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var expiredFlag = await db.GlobalFeatureFlags.FirstOrDefaultAsync(f => f.FeatureKey == FeatureKeys.CustomBranding);
            if (expiredFlag is null)
            {
                expiredFlag = GlobalFeatureFlag.Create(
                    FeatureKeys.CustomBranding, false, FeatureRestrictionMode.FullDisable,
                    "Past temp restriction", DateTime.UtcNow.AddMinutes(-5), "admin-test", DateTime.UtcNow.AddMinutes(-10));
                db.GlobalFeatureFlags.Add(expiredFlag);
            }
            else
            {
                expiredFlag.Update(false, FeatureRestrictionMode.FullDisable, "Past temp restriction", DateTime.UtcNow.AddMinutes(-5), "admin-test", DateTime.UtcNow.AddMinutes(-10));
            }
            await db.SaveChangesAsync();

            var sweeper = ActivatorUtilities.CreateInstance<FeatureExpirationBackgroundService>(scope.ServiceProvider);
            var processedFirst = await sweeper.RunSweepAsync();
            Assert.True(processedFirst >= 1);

            // Second sweep is idempotent -> 0 processed, no duplicate audit logs
            var processedSecond = await sweeper.RunSweepAsync();
            Assert.Equal(0, processedSecond);
        }
    }

    [Fact]
    public async Task CustomBranding_OverridesFiltering_CacheConsistency_And_EdgeErrors_Work()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");

        // Plan WITHOUT CustomBranding
        var planResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"BrandPlan-{Guid.NewGuid():N}"[..24],
            "Brand test",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 350m, "EGP", true)],
            new PlanLimitsInput(5, 10, null, 10, 5, null, null, null, null),
            FeatureKeys: [FeatureKeys.BranchManagement]));
        var plan = (await planResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var owner = await CreateUserWithRoleAsync($"bown-{Guid.NewGuid():N}@taboor.com", "Brand Owner", SD.Business);
        var tResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            $"BrandCo-{Guid.NewGuid():N}"[..20],
            null,
            $"br-{Guid.NewGuid():N}"[..12] + "@co.eg",
            "01044445555",
            null, null, null, null, null,
            plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Retail,
            ExistingOwnerUserId: owner.Id));
        var tenantId = (await tResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        using var ownerClient = await CreateClientForUserAsync(owner, tenantId);

        // 1. CustomBranding enforcement:
        // Essential profile update (no LogoUrl change) succeeds even without CustomBranding
        Assert.Equal(HttpStatusCode.OK, (await ownerClient.PutAsJsonAsync("/api/tenants/me", new
        {
            name = "BrandCo Updated",
            contactEmail = "brand@co.eg",
            contactPhone = "01044445556",
            logoUrl = (string?)null
        })).StatusCode);

        // Setting LogoUrl without CustomBranding entitlement -> 403 Forbidden
        Assert.Equal(HttpStatusCode.Forbidden, (await ownerClient.PutAsJsonAsync("/api/tenants/me", new
        {
            name = "BrandCo Updated",
            contactEmail = "brand@co.eg",
            contactPhone = "01044445556",
            logoUrl = "https://cdn.taboor.eg/logos/custom-logo.png"
        })).StatusCode);

        // Grant Tenant override for CustomBranding -> setting LogoUrl succeeds!
        var brandOvResp = await admin.PostAsJsonAsync("/api/platform/features/overrides", new UpsertFeatureOverrideRequest(
            FeatureKeys.CustomBranding,
            FeatureOverrideScope.Tenant,
            tenantId,
            null,
            FeatureOverrideState.Enabled,
            FeatureRestrictionMode.None,
            "Enable branding pilot",
            DateTime.UtcNow.AddDays(7)));
        Assert.Equal(HttpStatusCode.OK, brandOvResp.StatusCode);
        var brandOvId = (await brandOvResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await ownerClient.PutAsJsonAsync("/api/tenants/me", new
        {
            name = "BrandCo Updated",
            contactEmail = "brand@co.eg",
            contactPhone = "01044445556",
            logoUrl = "https://cdn.taboor.eg/logos/custom-logo.png"
        })).StatusCode);

        // Duplicate active override rejected (409)
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/platform/features/overrides", new UpsertFeatureOverrideRequest(
            FeatureKeys.CustomBranding,
            FeatureOverrideScope.Tenant,
            tenantId,
            null,
            FeatureOverrideState.Disabled,
            FeatureRestrictionMode.Restricted,
            "Duplicate conflict"))).StatusCode);

        // Update existing override to Disabled (Restricted) -> clearing logo (ManageExisting) allowed, setting new logo (NewUsage) blocked
        var ovListBeforeEdit = (await (await admin.GetAsync($"/api/platform/features/overrides?tenantId={tenantId}&featureKey={FeatureKeys.CustomBranding}&scope=Tenant&state=Enabled&activeOnly=true&search=BrandCo&pageNumber=1&pageSize=10"))
            .Content.ReadFromJsonAsync<ApiResponse<PagedResult<FeatureOverrideDto>>>(JsonOptions))!.Data!;
        Assert.Single(ovListBeforeEdit.Items);
        var ovStamp = ovListBeforeEdit.Items[0].ConcurrencyStamp;

        // Stale concurrency stamp rejected (409)
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/platform/features/overrides/{brandOvId}", new UpsertFeatureOverrideRequest(
            FeatureKeys.CustomBranding,
            FeatureOverrideScope.Tenant,
            tenantId,
            null,
            FeatureOverrideState.Disabled,
            FeatureRestrictionMode.Restricted,
            "Stale edit",
            ExpectedConcurrencyStamp: "stale"))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/platform/features/overrides/{brandOvId}", new UpsertFeatureOverrideRequest(
            FeatureKeys.CustomBranding,
            FeatureOverrideScope.Tenant,
            tenantId,
            null,
            FeatureOverrideState.Disabled,
            FeatureRestrictionMode.Restricted,
            "Restrict branding",
            ExpectedConcurrencyStamp: ovStamp))).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await ownerClient.PutAsJsonAsync("/api/tenants/me", new
        {
            name = "BrandCo Updated",
            contactEmail = "brand@co.eg",
            contactPhone = "01044445556",
            logoUrl = "https://cdn.taboor.eg/logos/new-logo.png"
        })).StatusCode);

        // Clearing logo works in Restricted mode
        Assert.Equal(HttpStatusCode.OK, (await ownerClient.PutAsJsonAsync("/api/tenants/me", new
        {
            name = "BrandCo Updated",
            contactEmail = "brand@co.eg",
            contactPhone = "01044445556",
            logoUrl = (string?)null
        })).StatusCode);

        // 2. Query endpoints & filter combinations
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/platform/features?search=Branch&category=Operations&lifecycleStatus=Available&globalStatus=enabled")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/platform/features?globalStatus=planned")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/platform/features/{FeatureKeys.BranchManagement}/impact")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/platform/features/Features.Unknown/impact")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/platform/features/plans/{plan.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/platform/features/tenants/{tenantId}/effective")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/platform/features/tenants/{tenantId}/branches")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/platform/features/activity?featureKey={FeatureKeys.CustomBranding}&tenantId={tenantId}&pageNumber=1&pageSize=10")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/platform/features/overrides?activeOnly=false")).StatusCode);

        // 3. Cross-instance DB-backed FeatureConfigVersions cache invalidation test
        //    Use a completely independent ServiceProvider + IMemoryCache (Instance A) separate from _factory (Instance B)
        using (var scope = _factory.Services.CreateScope())
        {
            var dbA = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var registry = scope.ServiceProvider.GetRequiredService<IFeatureRegistry>();
            var localizer = scope.ServiceProvider.GetRequiredService<IFeatureLocalizer>();

            var servicesA = new ServiceCollection();
            servicesA.AddMemoryCache();
            servicesA.AddSingleton<IApplicationDbContext>(dbA);
            servicesA.AddSingleton(registry);
            servicesA.AddSingleton(localizer);
            servicesA.AddSingleton<IFeatureCacheService, FeatureCacheService>();
            servicesA.AddSingleton<IFeatureResolutionService, FeatureResolutionService>();

            using var spA = servicesA.BuildServiceProvider();
            var memCacheA = (Microsoft.Extensions.Caching.Memory.MemoryCache)spA.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>();
            var memCacheB = _factory.Services.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>();
            Assert.False(ReferenceEquals(memCacheA, memCacheB));
            var resA = spA.GetRequiredService<IFeatureResolutionService>();

            // Warm Instance A's isolated IMemoryCache with an active grant
            var rBefore = await resA.ResolveAsync(FeatureKeys.BranchManagement, tenantId);
            Assert.Equal(FeatureAccessMode.Normal, rBefore.EffectiveAccessMode);
            Assert.True(memCacheA.Count > 0);

            // Instance B (_factory's separate IMemoryCache & ServiceProvider) commits global FullDisable via API
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/platform/features/{FeatureKeys.BranchManagement}/global",
                new UpdateGlobalFeatureFlagRequest(false, FeatureRestrictionMode.FullDisable, "Cross-instance emergency", DateTime.UtcNow.AddHours(1)))).StatusCode);

            // Instance A immediately observes FullDisable despite its previously cached grant in memCacheA
            var rAfter = await resA.ResolveAsync(FeatureKeys.BranchManagement, tenantId);
            Assert.Equal(FeatureAccessMode.FullDisable, rAfter.EffectiveAccessMode);

            // Restore global flag via Instance B and confirm Instance A observes Normal again
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/platform/features/{FeatureKeys.BranchManagement}/global",
                new UpdateGlobalFeatureFlagRequest(true, FeatureRestrictionMode.None, "Cross-instance restore"))).StatusCode);
            var rRestored = await resA.ResolveAsync(FeatureKeys.BranchManagement, tenantId);
            Assert.Equal(FeatureAccessMode.Normal, rRestored.EffectiveAccessMode);
        }

        // 4. Revoke override + stale/double revoke error paths
        var ovAfter = (await (await admin.GetAsync($"/api/platform/features/overrides?tenantId={tenantId}&featureKey={FeatureKeys.CustomBranding}"))
            .Content.ReadFromJsonAsync<ApiResponse<PagedResult<FeatureOverrideDto>>>(JsonOptions))!.Data!.Items[0];
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/features/overrides/{brandOvId}/revoke",
            new RevokeFeatureOverrideRequest("Stale revoke", ExpectedConcurrencyStamp: "wrong"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/features/overrides/{brandOvId}/revoke",
            new RevokeFeatureOverrideRequest("Done", ExpectedConcurrencyStamp: ovAfter.ConcurrencyStamp))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/features/overrides/{brandOvId}/revoke",
            new RevokeFeatureOverrideRequest("Already revoked"))).StatusCode);
    }

    [Fact]
    public async Task FeatureEndpoints_Authorization_Activity_Lookups_And_ValidationErrors_Work()
    {
        var admin = await CreateClientForEmailAsync("admin@taboor.com");

        // Create two custom roles via Roles API: one with ManageTenantOverrides only, one with ManageBranchOverrides only
        var tenantOnlyRole = $"TenantOv_{Guid.NewGuid():N}"[..20];
        var branchOnlyRole = $"BranchOv_{Guid.NewGuid():N}"[..20];
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/platform/roles", new
        {
            name = tenantOnlyRole,
            description = "Tenant overrides only",
            permissions = new[] { Permissions.Features.View, Permissions.Features.ManageTenantOverrides }
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/platform/roles", new
        {
            name = branchOnlyRole,
            description = "Branch overrides only",
            permissions = new[] { Permissions.Features.View, Permissions.Features.ManageBranchOverrides }
        })).StatusCode);

        var tenantOnlyUser = await CreateUserWithRoleAsync($"to_{Guid.NewGuid():N}@t.test", "Tenant Only", tenantOnlyRole);
        var branchOnlyUser = await CreateUserWithRoleAsync($"bo_{Guid.NewGuid():N}@t.test", "Branch Only", branchOnlyRole);
        var tenantOnlyClient = await CreateClientForUserAsync(tenantOnlyUser);
        var branchOnlyClient = await CreateClientForUserAsync(branchOnlyUser);

        Guid tenantId;
        Guid otherTenantId;
        Guid deletedTenantId;
        Guid branchId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var t1 = Tenant.Create("Activity Tenant", "act-t-" + Guid.NewGuid().ToString("N")[..6], "Other", "act@t.test", "+201000000101");
            var t2 = Tenant.Create("Other Tenant", "oth-t-" + Guid.NewGuid().ToString("N")[..6], "Other", "oth@t.test", "+201000000102");
            var tDel = Tenant.Create("Deleted Tenant", "del-t-" + Guid.NewGuid().ToString("N")[..6], "Other", "del@t.test", "+201000000103");
            tDel.SoftDelete("admin", "Test delete");
            db.Tenants.AddRange(t1, t2, tDel);
            await db.SaveChangesAsync();

            var br = Branch.Create(t1.Id, "Main Branch", "123 Nile St", null, "Cairo");
            db.Branches.Add(br);
            await db.SaveChangesAsync();

            tenantId = t1.Id;
            otherTenantId = t2.Id;
            deletedTenantId = tDel.Id;
            branchId = br.Id;
        }

        // 1. Authorization isolation on Create/Update/Revoke overrides
        Assert.Equal(HttpStatusCode.Forbidden, (await tenantOnlyClient.PostAsJsonAsync("/api/platform/features/overrides",
            new UpsertFeatureOverrideRequest(FeatureKeys.ServiceManagement, FeatureOverrideScope.Branch, tenantId, branchId, FeatureOverrideState.Disabled, FeatureRestrictionMode.FullDisable, "No branch perm"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await branchOnlyClient.PostAsJsonAsync("/api/platform/features/overrides",
            new UpsertFeatureOverrideRequest(FeatureKeys.BranchManagement, FeatureOverrideScope.Tenant, tenantId, null, FeatureOverrideState.Disabled, FeatureRestrictionMode.FullDisable, "No tenant perm"))).StatusCode);

        // Create tenant & branch overrides as full admin, then test Update/Revoke forbid with wrong role
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/platform/features/overrides",
            new UpsertFeatureOverrideRequest(FeatureKeys.CustomBranding, FeatureOverrideScope.Tenant, tenantId, null, FeatureOverrideState.Disabled, FeatureRestrictionMode.FullDisable, "Initial"))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/platform/features/overrides",
            new UpsertFeatureOverrideRequest(FeatureKeys.ServiceManagement, FeatureOverrideScope.Branch, tenantId, branchId, FeatureOverrideState.Disabled, FeatureRestrictionMode.Restricted, "Branch restrict"))).StatusCode);

        var listOv = (await (await admin.GetAsync($"/api/platform/features/overrides?tenantId={tenantId}&branchId={branchId}&search=Service"))
            .Content.ReadFromJsonAsync<ApiResponse<PagedResult<FeatureOverrideDto>>>(JsonOptions))!.Data!;
        Assert.Single(listOv.Items);
        var branchOvId = listOv.Items[0].Id;

        var listTenantOv = (await (await admin.GetAsync($"/api/platform/features/overrides?tenantId={tenantId}&featureKey={FeatureKeys.CustomBranding}"))
            .Content.ReadFromJsonAsync<ApiResponse<PagedResult<FeatureOverrideDto>>>(JsonOptions))!.Data!;
        var tenantOvId = listTenantOv.Items[0].Id;

        Assert.Equal(HttpStatusCode.Forbidden, (await tenantOnlyClient.PutAsJsonAsync($"/api/platform/features/overrides/{branchOvId}",
            new UpsertFeatureOverrideRequest(FeatureKeys.ServiceManagement, FeatureOverrideScope.Branch, tenantId, branchId, FeatureOverrideState.Disabled, FeatureRestrictionMode.FullDisable, "No perm"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenantOnlyClient.PostAsJsonAsync($"/api/platform/features/overrides/{branchOvId}/revoke",
            new RevokeFeatureOverrideRequest("No perm"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await branchOnlyClient.PostAsJsonAsync($"/api/platform/features/overrides/{tenantOvId}/revoke",
            new RevokeFeatureOverrideRequest("No perm"))).StatusCode);

        // Update existing override via PUT (valid + stale stamp)
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/platform/features/overrides/{branchOvId}",
            new UpsertFeatureOverrideRequest(FeatureKeys.ServiceManagement, FeatureOverrideScope.Branch, tenantId, branchId, FeatureOverrideState.Disabled, FeatureRestrictionMode.FullDisable, "Stale", ExpectedConcurrencyStamp: "stale"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/platform/features/overrides/{branchOvId}",
            new UpsertFeatureOverrideRequest(FeatureKeys.ServiceManagement, FeatureOverrideScope.Branch, tenantId, branchId, FeatureOverrideState.Disabled, FeatureRestrictionMode.FullDisable, "Updated via PUT", ExpectedConcurrencyStamp: listOv.Items[0].ConcurrencyStamp))).StatusCode);

        // 2. Registry filtering + Lookups + Tenant Effective + Activity endpoints
        var regFiltered = await admin.GetAsync($"/api/platform/features?search=Branch&category={FeatureCategories.Operations}&lifecycleStatus={FeatureLifecycleStatus.Available}");
        Assert.Equal(HttpStatusCode.OK, regFiltered.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/platform/features/plans/999999")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/platform/features/tenants/{Guid.NewGuid()}/effective")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/platform/features/tenants/{Guid.NewGuid()}/branches")).StatusCode);

        var effRes = await admin.GetAsync($"/api/platform/features/tenants/{tenantId}/effective?branchId={branchId}");
        Assert.Equal(HttpStatusCode.OK, effRes.StatusCode);
        var brLookupRes = await admin.GetAsync($"/api/platform/features/tenants/{tenantId}/branches");
        Assert.Equal(HttpStatusCode.OK, brLookupRes.StatusCode);

        var activityRes = await admin.GetAsync($"/api/platform/features/activity?tenantId={tenantId}&pageNumber=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, activityRes.StatusCode);
        var activityJson = await activityRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.True(activityJson.GetProperty("data").GetProperty("items").GetArrayLength() > 0);

        // Also exercise UpdateGlobalFeatureFlag & UpdatePlanEntitlements error branches
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync("/api/platform/features/Features.Unknown/global",
            new UpdateGlobalFeatureFlagRequest(false, FeatureRestrictionMode.FullDisable, "Unknown"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync("/api/platform/features/plans/999999",
            new UpdatePlanEntitlementsRequest([FeatureKeys.BranchManagement]))).StatusCode);
        var testPlanResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"ErrPlan-{Guid.NewGuid():N}"[..24], "Error test plan", true,
            [new PlanPriceInput(BillingCycle.Monthly, 100m, "EGP", true)],
            new PlanLimitsInput(5, 10, null, 10, 5, null, null, null, null),
            FeatureKeys: [FeatureKeys.BranchManagement]));
        Assert.Equal(HttpStatusCode.Created, testPlanResp.StatusCode);
        var firstPlanId = (await testPlanResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!.Id;
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/platform/features/plans/{firstPlanId}",
            new UpdatePlanEntitlementsRequest([FeatureKeys.StaffManagement]))).StatusCode);

        // 3. UpsertFeatureOverride domain/validation error branches
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync("/api/platform/features/overrides",
            new UpsertFeatureOverrideRequest("Features.UnknownKey", FeatureOverrideScope.Tenant, tenantId, null, FeatureOverrideState.Disabled, FeatureRestrictionMode.FullDisable, "Unknown"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/platform/features/overrides",
            new UpsertFeatureOverrideRequest(FeatureKeys.CustomBranding, FeatureOverrideScope.Branch, tenantId, branchId, FeatureOverrideState.Disabled, FeatureRestrictionMode.FullDisable, "No branch scope"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/platform/features/overrides",
            new UpsertFeatureOverrideRequest(FeatureKeys.StaffManagement, FeatureOverrideScope.Tenant, tenantId, null, FeatureOverrideState.Enabled, FeatureRestrictionMode.None, "Planned cannot enable"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/platform/features/overrides",
            new UpsertFeatureOverrideRequest(FeatureKeys.BranchManagement, FeatureOverrideScope.Tenant, deletedTenantId, null, FeatureOverrideState.Disabled, FeatureRestrictionMode.FullDisable, "Deleted tenant"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync("/api/platform/features/overrides",
            new UpsertFeatureOverrideRequest(FeatureKeys.ServiceManagement, FeatureOverrideScope.Branch, otherTenantId, branchId, FeatureOverrideState.Disabled, FeatureRestrictionMode.FullDisable, "Branch wrong tenant"))).StatusCode);
    }

    [Fact]
    public async Task FeatureResolution_Dependencies_RestrictedPropagation_And_GlobalDepBlock_Work()
    {
        var admin = await CreateClientForEmailAsync("admin@taboor.com");

        // Create a plan with BranchManagement + ServiceManagement, and create a tenant with active subscription via API
        var createPlanRes = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"DepPlan-{Guid.NewGuid():N}"[..24],
            "Dependency test plan",
            true,
            [new PlanPriceInput(BillingCycle.Monthly, 100m, "EGP", true)],
            new PlanLimitsInput(5, 10, null, 10, 5, null, null, null, null),
            FeatureKeys: [FeatureKeys.BranchManagement, FeatureKeys.ServiceManagement]));
        Assert.Equal(HttpStatusCode.Created, createPlanRes.StatusCode);
        var plan = (await createPlanRes.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var ownerEmail = $"dep_owner_{Guid.NewGuid():N}@t.test";
        var owner = await CreateUserWithRoleAsync(ownerEmail, "Dep Owner", SD.Business);
        var createTenantRes = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            $"Dep Tenant {Guid.NewGuid():N}"[..22],
            null,
            "dep@t.test",
            "01000000201",
            null, null, null, null, null,
            plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Other,
            ExistingOwnerUserId: owner.Id));
        Assert.Equal(HttpStatusCode.Created, createTenantRes.StatusCode);
        var tenantId = (await createTenantRes.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        Guid branchId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var br = Branch.Create(tenantId, "Dep Branch", "456 Pyramids Rd", null, "Giza");
            db.Branches.Add(br);
            await db.SaveChangesAsync();
            branchId = br.Id;
        }

        // 1. Restrict BranchManagement via tenant override -> verify Restricted resolution & EnsureFeatureAccessAsync Forbidden
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/platform/features/overrides",
            new UpsertFeatureOverrideRequest(FeatureKeys.BranchManagement, FeatureOverrideScope.Tenant, tenantId, null, FeatureOverrideState.Disabled, FeatureRestrictionMode.Restricted, "Restrict branches"))).StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var res = scope.ServiceProvider.GetRequiredService<IFeatureResolutionService>();
            var brResult = await res.ResolveAsync(FeatureKeys.BranchManagement, tenantId, branchId);
            Assert.Equal(FeatureAccessMode.Restricted, brResult.EffectiveAccessMode);

            var unknownResult = await res.ResolveAsync("Features.DoesNotExist", tenantId);
            Assert.Equal(FeatureAccessMode.Unavailable, unknownResult.EffectiveAccessMode);
            Assert.Equal(FeatureReasonCodes.UnknownFeature, unknownResult.ReasonCode);

            await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
                res.EnsureFeatureAccessAsync(FeatureKeys.BranchManagement, tenantId, FeatureOperationType.NewUsage, branchId));

            var cache = scope.ServiceProvider.GetRequiredService<IFeatureCacheService>();
            await cache.BumpGlobalVersionAsync(CancellationToken.None);
        }

        // 2. Globally disable BranchManagement and verify ServiceManagement still resolves independently, then restore
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/platform/features/{FeatureKeys.BranchManagement}/global",
            new UpdateGlobalFeatureFlagRequest(false, FeatureRestrictionMode.FullDisable, "Global block"))).StatusCode);
        using (var scope = _factory.Services.CreateScope())
        {
            var res = scope.ServiceProvider.GetRequiredService<IFeatureResolutionService>();
            var svcResult = await res.ResolveAsync(FeatureKeys.ServiceManagement, tenantId, branchId);
            Assert.Equal(FeatureAccessMode.Normal, svcResult.EffectiveAccessMode);
        }

        // Restore global flag so subsequent tests are unaffected
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/platform/features/{FeatureKeys.BranchManagement}/global",
            new UpdateGlobalFeatureFlagRequest(true, FeatureRestrictionMode.None, "Restore"))).StatusCode);
    }

    [Fact]
    public async Task NewlyDevelopedFeature_RemainsGloballyDisabledByDefault_UntilExplicitlyReleased_AndPersistsAcrossRestarts()
    {
        var admin = await CreateClientForEmailAsync("admin@taboor.com");

        // Existing released features default to DefaultGlobalEnabled = true
        Assert.True(FeatureRegistry.Default.FindByKey(FeatureKeys.BranchManagement)!.DefaultGlobalEnabled);
        Assert.True(FeatureRegistry.Default.FindByKey(FeatureKeys.ServiceManagement)!.DefaultGlobalEnabled);
        Assert.True(FeatureRegistry.Default.FindByKey(FeatureKeys.CustomBranding)!.DefaultGlobalEnabled);
        // Planned features default to DefaultGlobalEnabled = false
        Assert.False(FeatureRegistry.Default.FindByKey(FeatureKeys.StaffManagement)!.DefaultGlobalEnabled);

        // Simulate a newly developed feature promoted from Planned -> Available (DefaultGlobalEnabled = false)
        const string newFeatKey = "Features.NewReleasedCap";
        const string plannedKey = "Features.StillPlanned";
        const string retiredKey = "Features.OldRetired";
        var customRegistry = FeatureRegistry.Create(
        [
            new FeatureDefinition(newFeatKey, FeatureCategories.Operations, FeatureLifecycleStatus.Available,
                true, true, false, true, [], "N", "D", "C", DefaultGlobalEnabled: false),
            new FeatureDefinition(plannedKey, FeatureCategories.Operations, FeatureLifecycleStatus.Planned,
                true, true, false, true, [], "N", "D", "C", DefaultGlobalEnabled: false),
            new FeatureDefinition(retiredKey, FeatureCategories.Operations, FeatureLifecycleStatus.Retired,
                true, true, false, true, [], "N", "D", "C", DefaultGlobalEnabled: false),
        ]);

        // Create a real tenant with active subscription via API
        var planResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"RelPlan-{Guid.NewGuid():N}"[..24], "Release gate plan", true,
            [new PlanPriceInput(BillingCycle.Monthly, 200m, "EGP", true)],
            new PlanLimitsInput(5, 10, null, 10, 5, null, null, null, null),
            FeatureKeys: [FeatureKeys.BranchManagement]));
        Assert.Equal(HttpStatusCode.Created, planResp.StatusCode);
        var plan = (await planResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var owner = await CreateUserWithRoleAsync($"rel_own_{Guid.NewGuid():N}@t.test", "Release Owner", SD.Business);
        var tenantResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            $"RelCo-{Guid.NewGuid():N}"[..20], null, "rel@co.eg", "01099887766",
            null, null, null, null, null, plan.Id, IsTrial: false, BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Retail, ExistingOwnerUserId: owner.Id));
        Assert.Equal(HttpStatusCode.Created, tenantResp.StatusCode);
        var tenantId = (await tenantResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var subId = await db.TenantSubscriptions.Where(s => s.TenantId == tenantId).Select(s => s.Id).FirstAsync();
        db.TenantSubscriptionFeatureEntitlements.Add(TenantSubscriptionFeatureEntitlement.Create(subId, tenantId, newFeatKey));
        await db.SaveChangesAsync();

        var localizer = scope.ServiceProvider.GetRequiredService<IFeatureLocalizer>();
        var currentUser = scope.ServiceProvider.GetRequiredService<ICurrentUserService>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLogService>();

        IFeatureResolutionService BuildInstance(out Microsoft.Extensions.Caching.Memory.MemoryCache mc)
        {
            mc = new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions());
            var cache = new FeatureCacheService(db, mc);
            return new FeatureResolutionService(db, customRegistry, localizer, cache, mc);
        }

        // 1. Before admin release: newly developed Available feature is globally FullDisable despite entitlement
        using (var mc1 = new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()))
        {
            var res1 = new FeatureResolutionService(db, customRegistry, localizer, new FeatureCacheService(db, mc1), mc1);
            var before = await res1.ResolveAsync(newFeatKey, tenantId);
            Assert.Equal(FeatureAccessMode.FullDisable, before.EffectiveAccessMode);
            Assert.Equal(FeatureReasonCodes.GloballyFullDisabled, before.ReasonCode);

            // Planned & Retired remain Unavailable even if a GlobalFeatureFlag row exists
            db.GlobalFeatureFlags.Add(GlobalFeatureFlag.Create(plannedKey, true, FeatureRestrictionMode.None, "Force", null, "admin", DateTime.UtcNow));
            db.GlobalFeatureFlags.Add(GlobalFeatureFlag.Create(retiredKey, true, FeatureRestrictionMode.None, "Force", null, "admin", DateTime.UtcNow));
            await db.SaveChangesAsync();

            Assert.Equal(FeatureAccessMode.Unavailable, (await res1.ResolveAsync(plannedKey, tenantId)).EffectiveAccessMode);
            Assert.Equal(FeatureAccessMode.Unavailable, (await res1.ResolveAsync(retiredKey, tenantId)).EffectiveAccessMode);
        }

        // 2. Registry & Summary report unreleased feature as globally disabled
        var regQuery = new Taboor_Application.Features.Features.Queries.GetFeaturesRegistry.GetFeaturesRegistryQueryHandler(
            db, customRegistry, localizer, currentUser, scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>());
        var regItems = await regQuery.Handle(new Taboor_Application.Features.Features.Queries.GetFeaturesRegistry.GetFeaturesRegistryQuery(), CancellationToken.None);
        var newFeatItem = Assert.Single(regItems, i => i.Key == newFeatKey);
        Assert.False(newFeatItem.GlobalIsEnabled);
        Assert.Equal(FeatureRestrictionMode.FullDisable, newFeatItem.GlobalRestrictionMode);

        // 3. Admin explicitly releases the feature -> persisted in GlobalFeatureFlags -> fresh instance (restart) sees Normal!
        var updateHandler = new Taboor_Application.Features.Features.Commands.UpdateGlobalFeatureFlag.UpdateGlobalFeatureFlagCommandHandler(
            db, customRegistry, new FeatureCacheService(db, new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions())), currentUser, audit);
        await updateHandler.Handle(new Taboor_Application.Features.Features.Commands.UpdateGlobalFeatureFlag.UpdateGlobalFeatureFlagCommand(
            newFeatKey, true, FeatureRestrictionMode.None, "Explicit release", null, null), CancellationToken.None);

        var resAfterRestart = BuildInstance(out var mc2);
        using (mc2)
        {
            var released = await resAfterRestart.ResolveAsync(newFeatKey, tenantId);
            Assert.Equal(FeatureAccessMode.Normal, released.EffectiveAccessMode);

            // Restrict -> FullDisable -> Restore without redeployment
            await updateHandler.Handle(new Taboor_Application.Features.Features.Commands.UpdateGlobalFeatureFlag.UpdateGlobalFeatureFlagCommand(
                newFeatKey, false, FeatureRestrictionMode.Restricted, "Restrict", DateTime.UtcNow.AddHours(1), null), CancellationToken.None);
            Assert.Equal(FeatureAccessMode.Restricted, (await resAfterRestart.ResolveAsync(newFeatKey, tenantId)).EffectiveAccessMode);

            await updateHandler.Handle(new Taboor_Application.Features.Features.Commands.UpdateGlobalFeatureFlag.UpdateGlobalFeatureFlagCommand(
                newFeatKey, false, FeatureRestrictionMode.FullDisable, "Disable", null, null), CancellationToken.None);
            Assert.Equal(FeatureAccessMode.FullDisable, (await resAfterRestart.ResolveAsync(newFeatKey, tenantId)).EffectiveAccessMode);

            await updateHandler.Handle(new Taboor_Application.Features.Features.Commands.UpdateGlobalFeatureFlag.UpdateGlobalFeatureFlagCommand(
                newFeatKey, true, FeatureRestrictionMode.None, "Restore", null, null), CancellationToken.None);
            Assert.Equal(FeatureAccessMode.Normal, (await resAfterRestart.ResolveAsync(newFeatKey, tenantId)).EffectiveAccessMode);

            // Temporary global restrictions expire correctly for both newly developed (released) and previously released features
            var pastUtc = DateTime.UtcNow.AddMinutes(-5);
            var newlyRestrictedFlag = await db.GlobalFeatureFlags.FirstAsync(f => f.FeatureKey == newFeatKey);
            newlyRestrictedFlag.Update(false, FeatureRestrictionMode.Restricted, "Expired temp restriction", pastUtc, "admin", pastUtc.AddMinutes(-10));

            var prevReleasedFlag = await db.GlobalFeatureFlags.FirstOrDefaultAsync(f => f.FeatureKey == FeatureKeys.BranchManagement);
            if (prevReleasedFlag is null)
            {
                prevReleasedFlag = GlobalFeatureFlag.Create(FeatureKeys.BranchManagement, false, FeatureRestrictionMode.Restricted, "Expired temp restriction", pastUtc, "admin", pastUtc.AddMinutes(-10));
                db.GlobalFeatureFlags.Add(prevReleasedFlag);
            }
            else
            {
                prevReleasedFlag.Update(false, FeatureRestrictionMode.Restricted, "Expired temp restriction", pastUtc, "admin", pastUtc.AddMinutes(-10));
            }
            await db.SaveChangesAsync();
            await new FeatureCacheService(db, mc2).BumpGlobalVersionAsync(CancellationToken.None);

            Assert.Equal(FeatureAccessMode.Normal, (await resAfterRestart.ResolveAsync(newFeatKey, tenantId)).EffectiveAccessMode);
            var defaultRes = scope.ServiceProvider.GetRequiredService<IFeatureResolutionService>();
            Assert.Equal(FeatureAccessMode.Normal, (await defaultRes.ResolveAsync(FeatureKeys.BranchManagement, tenantId)).EffectiveAccessMode);
        }
    }

    [Fact]
    public async Task GetTenants_HasBranchesOnly_FiltersDeletedAndBranchlessBeforePagination_WithoutAffectingDefaultList()
    {
        var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var marker = Guid.NewGuid().ToString("N")[..6];

        Guid tWithBranchId;
        Guid tNoBranchId;
        Guid tDeletedWithBranchId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var t1 = Tenant.Create($"HasBr {marker}", $"hasbr-{marker}", "Other", $"hb-{marker}@t.test", "+201000001111");
            var t2 = Tenant.Create($"NoBr {marker}", $"nobr-{marker}", "Other", $"nb-{marker}@t.test", "+201000001112");
            var t3 = Tenant.Create($"DelBr {marker}", $"delbr-{marker}", "Other", $"db-{marker}@t.test", "+201000001113");
            t3.SoftDelete("admin", "Test soft delete");
            db.Tenants.AddRange(t1, t2, t3);
            await db.SaveChangesAsync();

            db.Branches.AddRange(
                Branch.Create(t1.Id, $"ActiveBr {marker}", "Cairo St", null, "Cairo"),
                Branch.Create(t3.Id, $"DelTenantBr {marker}", "Giza St", null, "Giza"));
            await db.SaveChangesAsync();

            tWithBranchId = t1.Id;
            tNoBranchId = t2.Id;
            tDeletedWithBranchId = t3.Id;
        }

        // 1. hasBranchesOnly=true filters out branchless & deleted tenants before search and pagination
        var filteredRes = await admin.GetAsync($"/api/Tenants?search={marker}&hasBranchesOnly=true&pageNumber=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, filteredRes.StatusCode);
        var filteredJson = await filteredRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var filteredItems = filteredJson.GetProperty("data").EnumerateArray().ToList();
        Assert.Single(filteredItems);
        Assert.Equal(tWithBranchId, filteredItems[0].GetProperty("id").GetGuid());
        Assert.Equal(1, filteredJson.GetProperty("pagination").GetProperty("totalCount").GetInt32());

        // 2. Default GET /api/Tenants (without hasBranchesOnly) still includes both non-deleted tenants
        var defaultRes = await admin.GetAsync($"/api/Tenants?search={marker}&pageNumber=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, defaultRes.StatusCode);
        var defaultJson = await defaultRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var defaultIds = defaultJson.GetProperty("data").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(tWithBranchId, defaultIds);
        Assert.Contains(tNoBranchId, defaultIds);
        Assert.DoesNotContain(tDeletedWithBranchId, defaultIds);

        // 3. Branch lookup returns only branches belonging to the selected tenant
        var brLookup = await admin.GetAsync($"/api/platform/features/tenants/{tWithBranchId}/branches");
        Assert.Equal(HttpStatusCode.OK, brLookup.StatusCode);
        var brJson = await brLookup.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var branches = brJson.GetProperty("data").EnumerateArray().ToList();
        Assert.Single(branches);
        Assert.Equal($"ActiveBr {marker}", branches[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task GetFeaturesRegistry_FiltersByCategoryLifecycleGlobalStatusAndSearch()
    {
        var admin = await CreateClientForEmailAsync("admin@taboor.com");

        var byCatResp = await admin.GetAsync("/api/platform/features?category=Operations");
        Assert.Equal(HttpStatusCode.OK, byCatResp.StatusCode);
        var byCat = (await byCatResp.Content.ReadFromJsonAsync<ApiResponse<List<FeatureRegistryItemDto>>>(JsonOptions))!.Data!;
        Assert.NotEmpty(byCat);
        Assert.All(byCat, f => Assert.Equal("Operations", f.Category));

        var byLifecycleResp = await admin.GetAsync("/api/platform/features?lifecycleStatus=Planned");
        Assert.Equal(HttpStatusCode.OK, byLifecycleResp.StatusCode);
        var byLifecycle = (await byLifecycleResp.Content.ReadFromJsonAsync<ApiResponse<List<FeatureRegistryItemDto>>>(JsonOptions))!.Data!;
        Assert.NotEmpty(byLifecycle);
        Assert.All(byLifecycle, f => Assert.Equal(FeatureLifecycleStatus.Planned, f.LifecycleStatus));

        var byGlobalEnabledResp = await admin.GetAsync("/api/platform/features?globalStatus=enabled");
        Assert.Equal(HttpStatusCode.OK, byGlobalEnabledResp.StatusCode);
        var byGlobalPlannedResp = await admin.GetAsync("/api/platform/features?globalStatus=planned");
        Assert.Equal(HttpStatusCode.OK, byGlobalPlannedResp.StatusCode);
        var byGlobalRestrictedResp = await admin.GetAsync("/api/platform/features?globalStatus=restricted");
        Assert.Equal(HttpStatusCode.OK, byGlobalRestrictedResp.StatusCode);
        var byGlobalDisabledResp = await admin.GetAsync("/api/platform/features?globalStatus=disabled");
        Assert.Equal(HttpStatusCode.OK, byGlobalDisabledResp.StatusCode);

        var bySearchResp = await admin.GetAsync("/api/platform/features?search=Branch");
        Assert.Equal(HttpStatusCode.OK, bySearchResp.StatusCode);
        var bySearch = (await bySearchResp.Content.ReadFromJsonAsync<ApiResponse<List<FeatureRegistryItemDto>>>(JsonOptions))!.Data!;
        Assert.Contains(bySearch, f => f.Key == FeatureKeys.BranchManagement);
    }

    [Fact]
    public async Task FeatureOverrides_And_Registry_Respect_AcceptLanguage_Header_And_Preserve_User_Strings()
    {
        var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var marker = Guid.NewGuid().ToString("N")[..8];

        Guid tenantId;
        Guid branchId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tenant = Tenant.Create($"LocCo {marker}", $"loc-{marker}", "Other", $"loc-{marker}@t.test", "+201000001119");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var branch = Branch.Create(tenant.Id, $"Branch {marker}", "Cairo", null, "01012345678");
            db.Branches.Add(branch);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
            branchId = branch.Id;
        }

        // Release ServiceManagement globally so branch override can disable/enable cleanly
        var releaseResp = await admin.PutAsJsonAsync(
            $"/api/platform/features/{FeatureKeys.ServiceManagement}/global",
            new UpdateGlobalFeatureFlagRequest(true, FeatureRestrictionMode.None, "Release for localization test"));
        Assert.Equal(HttpStatusCode.OK, releaseResp.StatusCode);

        var customReason = $"سبب مخصص {marker}";
        var upsertResp = await admin.PostAsJsonAsync("/api/platform/features/overrides", new UpsertFeatureOverrideRequest(
            FeatureKeys.ServiceManagement,
            FeatureOverrideScope.Branch,
            tenantId,
            branchId,
            FeatureOverrideState.Disabled,
            FeatureRestrictionMode.Restricted,
            customReason));
        Assert.Equal(HttpStatusCode.OK, upsertResp.StatusCode);

        // Request in Arabic
        admin.DefaultRequestHeaders.AcceptLanguage.Clear();
        admin.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ar");
        var arResp = await admin.GetAsync($"/api/platform/features/overrides?scope=Branch&tenantId={tenantId}");
        Assert.Equal(HttpStatusCode.OK, arResp.StatusCode);
        var arData = (await arResp.Content.ReadFromJsonAsync<ApiResponse<PagedResult<FeatureOverrideDto>>>(JsonOptions))!.Data!;
        var arItem = Assert.Single(arData.Items);
        Assert.Equal(FeatureKeys.ServiceManagement, arItem.FeatureKey);
        Assert.Equal("إدارة الخدمات", arItem.FeatureName);
        Assert.Equal(FeatureReasonCodes.BranchRestricted, arItem.EffectiveReasonCode);
        Assert.Equal("هذه الميزة مقيدة حالياً لهذا الفرع.", arItem.EffectiveReasonMessage);
        Assert.Equal($"LocCo {marker}", arItem.TenantName);
        Assert.Equal($"Branch {marker}", arItem.BranchName);
        Assert.Equal(customReason, arItem.Reason);

        // Request in English
        admin.DefaultRequestHeaders.AcceptLanguage.Clear();
        admin.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");
        var enResp = await admin.GetAsync($"/api/platform/features/overrides?scope=Branch&tenantId={tenantId}");
        Assert.Equal(HttpStatusCode.OK, enResp.StatusCode);
        var enData = (await enResp.Content.ReadFromJsonAsync<ApiResponse<PagedResult<FeatureOverrideDto>>>(JsonOptions))!.Data!;
        var enItem = Assert.Single(enData.Items);
        Assert.Equal(FeatureKeys.ServiceManagement, enItem.FeatureKey);
        Assert.Equal("Service Management", enItem.FeatureName);
        Assert.Equal(FeatureReasonCodes.BranchRestricted, enItem.EffectiveReasonCode);
        Assert.Equal("This feature is currently restricted for this branch.", enItem.EffectiveReasonMessage);
        Assert.Equal($"LocCo {marker}", enItem.TenantName);
        Assert.Equal($"Branch {marker}", enItem.BranchName);
        Assert.Equal(customReason, enItem.Reason);
    }

    private async Task<HttpClient> CreateClientForEmailAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByEmailAsync(email);
        Assert.NotNull(user);
        return await CreateClientForUserAsync(user!);
    }

    private async Task<HttpClient> CreateClientForUserAsync(ApplicationUser user, Guid? tenantId = null)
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

    private async Task<ApplicationUser> CreateUserWithRoleAsync(string email, string fullName, string roleName)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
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
        var res = await userManager.CreateAsync(user, "Test@12345");
        Assert.True(res.Succeeded);
        await userManager.AddToRoleAsync(user, roleName);
        return user;
    }
}
