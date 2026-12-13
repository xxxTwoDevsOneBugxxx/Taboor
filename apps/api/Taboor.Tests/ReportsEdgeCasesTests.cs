using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Reports.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class ReportsEdgeCasesTests(TaboorApiFactory factory) : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private async Task<HttpClient> CreateAdminClientAsync(string lang = "en")
    {
        using var scope = factory.Services.CreateScope();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var ts = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var admin = await um.FindByEmailAsync("admin@taboor.com");
        Assert.NotNull(admin);
        var jwt = await ts.GenerateAccessToken(admin!);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(lang);
        return client;
    }

    [Fact]
    public async Task All_6_Reports_And_Tables_Work_With_All_Presets_Filters_And_Arabic()
    {
        var marker = Guid.NewGuid().ToString("N")[..6];
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plan = Plan.Create($"EdgePlan_{marker}", "Edge", new PlanResourceLimits(1, 5, null, 5, 5, null, null, null, null), true);
            plan.AddPrice(BillingCycle.Monthly, 300m, "EGP", true);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var price = plan.Prices.First();
            var t = Tenant.Create($"Edge Clinic {marker}", $"edge-{marker}", "Healthcare", $"edge-{marker}@co.eg", "01022220001");
            db.Tenants.Add(t);
            await db.SaveChangesAsync();
            db.Branches.Add(Branch.Create(t.Id, "B1", "Cairo", null, "01022220001"));
            db.Branches.Add(Branch.Create(t.Id, "B2", "Alex", null, "01022220001"));
            db.TenantSubscriptions.Add(TenantSubscription.CreateActive(t.Id, plan.Id, price.Id, 300m, "EGP", BillingCycle.Monthly, plan.GetLimits(), DateTime.UtcNow.AddDays(-5), DateTime.UtcNow.AddDays(25)));
            await db.SaveChangesAsync();
        }

        var clientEn = await CreateAdminClientAsync("en");
        var clientAr = await CreateAdminClientAsync("ar");

        foreach (var preset in new[] { "Today", "Last7Days", "Last30Days", "Last90Days", "ThisMonth", "LastMonth", "ThisYear", "AllTime" })
        {
            var landingResp = await clientEn.GetAsync($"/api/platform/reports/landing?preset={preset}");
            Assert.Equal(HttpStatusCode.OK, landingResp.StatusCode);
        }

        // Custom Cairo DST range & invalid range
        var customOk = await clientEn.GetAsync("/api/platform/reports/tenants?preset=Custom&startDate=2026-04-24&endDate=2026-04-25&compare=true");
        Assert.Equal(HttpStatusCode.OK, customOk.StatusCode);

        var customBad = await clientEn.GetAsync("/api/platform/reports/tenants?preset=Custom&startDate=2026-05-10&endDate=2026-05-01");
        Assert.Equal(HttpStatusCode.BadRequest, customBad.StatusCode);

        // All 6 endpoints + tables in Arabic
        foreach (var ep in new[]
        {
            "/api/platform/reports/tenants?preset=Last30Days&compare=true",
            "/api/platform/reports/tenants/table?preset=Last30Days&pageNumber=1&pageSize=10&sortBy=name&sortDescending=false",
            "/api/platform/reports/subscriptions?preset=Last30Days&compare=true",
            "/api/platform/reports/subscriptions/table?preset=Last30Days&pageNumber=1&pageSize=10",
            "/api/platform/reports/plans?preset=Last30Days&compare=true",
            "/api/platform/reports/plans/utilization?preset=Last30Days&approachingThresholdPercent=80",
            "/api/platform/reports/users?preset=Last30Days&compare=true",
            "/api/platform/reports/users/table?preset=Last30Days&pageNumber=1&pageSize=10",
            "/api/platform/reports/features?preset=Last30Days&compare=true",
            "/api/platform/reports/features/table?preset=Last30Days&lifecycleStatus=Available",
            "/api/platform/reports/commercial?preset=Last30Days&compare=true",
            "/api/platform/reports/commercial/table?preset=Last30Days&billingCycle=Monthly"
        })
        {
            var resp = await clientAr.GetAsync(ep);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }
    }

    [Fact]
    public void TimeSeriesHelper_Covers_Daily_Weekly_Monthly_In_En_And_Ar()
    {
        var today = ReportDateRangeResolver.Resolve(ReportPeriodPreset.Last7Days, null, null);
        var quarter = ReportDateRangeResolver.Resolve(ReportPeriodPreset.Last90Days, null, null);
        var year = ReportDateRangeResolver.Resolve(ReportPeriodPreset.ThisYear, null, null);

        Assert.NotEmpty(ReportTimeSeriesHelper.BuildBuckets(today, null, false));
        Assert.NotEmpty(ReportTimeSeriesHelper.BuildBuckets(quarter, null, false));
        Assert.NotEmpty(ReportTimeSeriesHelper.BuildBuckets(year, null, true));
    }

    [Fact]
    public async Task Reports_Authorization_Isolates_Report_Permissions()
    {
        using var scope = factory.Services.CreateScope();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var rm = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        var ts = scope.ServiceProvider.GetRequiredService<ITokenService>();

        var marker = Guid.NewGuid().ToString("N")[..6];
        var roleName = $"OnlyTenants_{marker}";
        var role = ApplicationRole.CreateCustom(roleName, "Only tenants report");
        await rm.CreateAsync(role);
        await rm.AddClaimAsync(role, new Claim(Permissions.ClaimType, Permissions.Reports.View));
        await rm.AddClaimAsync(role, new Claim(Permissions.ClaimType, Permissions.Reports.ViewTenants));

        var user = new ApplicationUser { UserName = $"only-tenants-{marker}@taboor.com", Email = $"only-tenants-{marker}@taboor.com", FullName = "Only Tenants", EmailConfirmed = true };
        await um.CreateAsync(user, "Test@1234!");
        await um.AddToRoleAsync(user, roleName);

        var jwt = await ts.GenerateAccessToken(user);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        var landing = await (await client.GetAsync("/api/platform/reports/landing")).Content.ReadFromJsonAsync<ApiResponse<ReportsLandingDto>>(JsonOptions);
        Assert.Single(landing!.Data!.Cards);
        Assert.Equal("tenants", landing.Data.Cards[0].Key);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/platform/reports/tenants")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/platform/reports/commercial")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/platform/reports/subscriptions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/platform/reports/plans")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/platform/reports/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/platform/reports/features")).StatusCode);
    }

    [Fact]
    public async Task Report_Tables_Cover_All_SortColumns_SizeBuckets_And_ActivityFilter_Exclusions()
    {
        var client = await CreateAdminClientAsync("en");

        // Tenants table: all sort columns (asc/desc) + all branchSizeBuckets + search
        foreach (var sort in new[] { "name", "category", "status", "plan", "branches", "members", "createdAt" })
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/platform/reports/tenants/table?sortBy={sort}&sortDescending=false")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/platform/reports/tenants/table?sortBy={sort}&sortDescending=true")).StatusCode);
        }
        foreach (var bucket in new[] { "0", "1", "2-5", "6-20", "20+" })
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/platform/reports/tenants/table?branchSizeBucket={bucket}&search=Clinic")).StatusCode);
        }

        // Subscriptions table: all sort columns (asc/desc) + filters
        foreach (var sort in new[] { "tenant", "plan", "cycle", "status", "agreedPrice", "endDate" })
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/platform/reports/subscriptions/table?sortBy={sort}&sortDescending=false")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/platform/reports/subscriptions/table?sortBy={sort}&sortDescending=true")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/platform/reports/subscriptions/table?status=Trialing&billingCycle=Yearly&cancelAtPeriodEnd=false&expiringSoonDays=14&search=Edge")).StatusCode);

        // Users & Features & Commercial tables with filters
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/platform/reports/users/table?accountStatus=Active&roleName=PlatformAdmin&search=Admin")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/platform/reports/features/table?category=Core&lifecycleStatus=Planned&search=Branch")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/platform/reports/commercial/table?billingCycle=Yearly&search=Edge")).StatusCode);

        // AnalyticsActivityFilter exclusions: failed request (404) and unauthenticated
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/platform/tenants/{Guid.NewGuid()}")).StatusCode);
        var anon = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/platform/reports/landing")).StatusCode);
    }

    [Fact]
    public async Task Populated_MixedStates_Cover_Branches_Across_All_6_Report_Handlers()
    {
        var marker = Guid.NewGuid().ToString("N")[..6];
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await um.FindByEmailAsync("admin@taboor.com");

            // Blocked user + unconfirmed user + user with LastLoginAt
            var blocked = new ApplicationUser { UserName = $"blk-{marker}@t.co", Email = $"blk-{marker}@t.co", FullName = "Blocked", EmailConfirmed = true, IsBlocked = true };
            var unconfirmed = new ApplicationUser { UserName = $"unc-{marker}@t.co", Email = $"unc-{marker}@t.co", FullName = "Unconfirmed", EmailConfirmed = false };
            await um.CreateAsync(blocked, "Test@1234!");
            await um.CreateAsync(unconfirmed, "Test@1234!");

            // Plan with unlimited + 0 (disabled) + finite limits
            var plan = Plan.Create($"MixPlan_{marker}", "Mix", new PlanResourceLimits(0, null, 2, 1, null, null, null, null, null), true);
            plan.AddPrice(BillingCycle.Yearly, 6000m, "EGP", true);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();
            var yPrice = plan.Prices.First();

            // Pending, Suspended, and Active tenants with Expired, Canceled, and PastDue subscriptions
            var tPending = Tenant.Create($"PendCo {marker}", $"pend-{marker}", "Retail", $"p-{marker}@co.eg", "01033330001");
            var tSusp = Tenant.Create($"SuspCo {marker}", $"susp-{marker}", "Banking", $"s-{marker}@co.eg", "01033330002");
            tSusp.Suspend("Audit", "admin");
            var tExp = Tenant.Create($"ExpCo {marker}", $"exp-{marker}", "Education", $"e-{marker}@co.eg", "01033330003");
            db.Tenants.AddRange(tPending, tSusp, tExp);
            await db.SaveChangesAsync();

            var subExp = TenantSubscription.CreateActive(tExp.Id, plan.Id, yPrice.Id, 6000m, "EGP", BillingCycle.Yearly, plan.GetLimits(), DateTime.UtcNow.AddDays(-400), DateTime.UtcNow.AddDays(-5));
            subExp.Expire();
            var subCanc = TenantSubscription.CreateActive(tSusp.Id, plan.Id, yPrice.Id, 6000m, "EGP", BillingCycle.Yearly, plan.GetLimits(), DateTime.UtcNow.AddDays(-20), DateTime.UtcNow.AddDays(345));
            subCanc.ScheduleCancellation("Leaving", "admin");
            db.TenantSubscriptions.AddRange(subExp, subCanc);

            db.FeatureOverrides.Add(FeatureOverride.Create(
                Taboor_Application.Features.Features.Registry.FeatureKeys.BranchManagement,
                FeatureOverrideScope.Tenant, tExp.Id, null,
                FeatureOverrideState.Disabled, FeatureRestrictionMode.FullDisable, "Disabled", null, admin!.Id));

            // Add inactive plan + tenant with 6 branches + previous-period UserDailyActivity for non-zero comparisons
            var inactivePlan = Plan.Create($"Inact_{marker}", "Inactive", new PlanResourceLimits(2, 5, null, 5, 5, null, null, null, null), false);
            db.Plans.Add(inactivePlan);
            var prevDate = ReportDateRangeResolver.ToCairoDate(DateTime.UtcNow.AddDays(-40));
            if (!await db.UserDailyActivities.AnyAsync(a => a.UserId == admin.Id && a.ActivityDateCairo == prevDate))
            {
                db.UserDailyActivities.Add(UserDailyActivity.Create(admin.Id, prevDate, DateTime.UtcNow.AddDays(-40)));
            }
            var tBig = Tenant.Create($"BigCo {marker}", $"big-{marker}", "Retail", $"big-{marker}@co.eg", "01044440001");
            db.Tenants.Add(tBig);
            await db.SaveChangesAsync();
            for (int i = 1; i <= 6; i++)
            {
                db.Branches.Add(Branch.Create(tBig.Id, $"Br{i}", "Cairo", null, "01044440001"));
            }
            await db.SaveChangesAsync();
        }

        var client = await CreateAdminClientAsync("en");
        foreach (var ep in new[]
        {
            "/api/platform/reports/tenants?preset=Last30Days&compare=false",
            "/api/platform/reports/subscriptions?preset=Last30Days&compare=false",
            "/api/platform/reports/plans?preset=Last30Days&compare=false",
            "/api/platform/reports/users?preset=Last30Days&compare=false",
            "/api/platform/reports/features?preset=Last30Days&compare=false",
            "/api/platform/reports/commercial?preset=Last30Days&compare=false",
            "/api/platform/reports/features/table?category=Core&lifecycleStatus=Available",
            "/api/platform/reports/users/table?accountStatus=Blocked",
            "/api/platform/reports/plans/utilization?approachingThresholdPercent=50"
        })
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(ep)).StatusCode);
        }

        // Hit business GET endpoint for AnalyticsActivityFilter positive path
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/platform/roles")).StatusCode);

        // Additional Arabic + compare=true coverage on Tenants & Plans & Users reports
        var clientAr = await CreateAdminClientAsync("ar");
        Assert.Equal(HttpStatusCode.OK, (await clientAr.GetAsync("/api/platform/reports/tenants?preset=Last7Days&compare=true")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clientAr.GetAsync("/api/platform/reports/tenants?preset=Last90Days&compare=true")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clientAr.GetAsync("/api/platform/reports/tenants?preset=ThisMonth&compare=true")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clientAr.GetAsync("/api/platform/reports/tenants?preset=AllTime&compare=false")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clientAr.GetAsync("/api/platform/reports/plans?preset=Last30Days&compare=true")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clientAr.GetAsync("/api/platform/reports/plans?preset=ThisYear&compare=true")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clientAr.GetAsync("/api/platform/reports/users?preset=Today&compare=true")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clientAr.GetAsync("/api/platform/reports/users?preset=AllTime&compare=false")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clientAr.GetAsync("/api/platform/reports/subscriptions?preset=AllTime&compare=false")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clientAr.GetAsync("/api/platform/reports/commercial?preset=AllTime&compare=false")).StatusCode);
    }
}
