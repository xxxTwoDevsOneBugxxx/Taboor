using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Reports.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class ReportsAnalyticsTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public ReportsAnalyticsTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void ReportDateRangeResolver_HandlesPresets_CairoDst_AllTime_And_ZeroDenominators()
    {
        var utcSpring = new DateTime(2026, 4, 24, 22, 30, 0, DateTimeKind.Utc); // Cairo DST transition day
        var today = ReportDateRangeResolver.Resolve(ReportPeriodPreset.Today, null, null, utcSpring);
        Assert.True(today.CanCompare);
        Assert.Equal(ReportGranularity.Daily, today.Granularity);

        var last7 = ReportDateRangeResolver.Resolve(ReportPeriodPreset.Last7Days, null, null, utcSpring);
        Assert.Equal(6, last7.EndDateCairo.DayNumber - last7.StartDateCairo!.Value.DayNumber);

        var last30 = ReportDateRangeResolver.Resolve(ReportPeriodPreset.Last30Days, null, null, utcSpring);
        Assert.Equal(29, last30.EndDateCairo.DayNumber - last30.StartDateCairo!.Value.DayNumber);

        var last90 = ReportDateRangeResolver.Resolve(ReportPeriodPreset.Last90Days, null, null, utcSpring);
        Assert.Equal(ReportGranularity.Weekly, last90.Granularity);

        var thisMonth = ReportDateRangeResolver.Resolve(ReportPeriodPreset.ThisMonth, null, null, utcSpring);
        Assert.Equal(1, thisMonth.StartDateCairo!.Value.Day);

        var lastMonth = ReportDateRangeResolver.Resolve(ReportPeriodPreset.LastMonth, null, null, utcSpring);
        Assert.Equal(1, lastMonth.StartDateCairo!.Value.Day);

        var thisYear = ReportDateRangeResolver.Resolve(ReportPeriodPreset.ThisYear, null, null, utcSpring);
        Assert.Equal(1, thisYear.StartDateCairo!.Value.Month);

        var allTime = ReportDateRangeResolver.Resolve(ReportPeriodPreset.AllTime, null, null, utcSpring);
        Assert.False(allTime.CanCompare);
        Assert.Null(allTime.StartUtc);
        Assert.Equal(ReportGranularity.Monthly, allTime.Granularity);

        Assert.Null(ReportDateRangeResolver.ComputeGrowthPercent(10, 0));
        Assert.Equal(50m, ReportDateRangeResolver.ComputeGrowthPercent(15, 10));
        Assert.Null(ReportDateRangeResolver.ComputeRatePercent(5, 0));
        Assert.Equal(50m, ReportDateRangeResolver.ComputeRatePercent(5, 10));

        Assert.ThrowsAny<Exception>(() => ReportDateRangeResolver.Resolve(ReportPeriodPreset.Custom, null, null));
        Assert.ThrowsAny<Exception>(() => ReportDateRangeResolver.Resolve(
            ReportPeriodPreset.Custom, new DateOnly(2026, 5, 10), new DateOnly(2026, 5, 1)));
        Assert.ThrowsAny<Exception>(() => ReportDateRangeResolver.Resolve(
            ReportPeriodPreset.Custom, new DateOnly(2020, 1, 1), new DateOnly(2026, 5, 1)));
    }

    [Fact]
    public async Task ReportsEndpoints_EnforcePermissions_And_ComputeAllSixReportsAccurately()
    {
        var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var marker = Guid.NewGuid().ToString("N")[..6];

        // Create restricted custom role user with ONLY Platform.Reports.View + Platform.Reports.ViewTenants
        var limitedUser = await CreateCustomRoleUserAsync($"rpt-limited-{marker}@t.test", [Permissions.Reports.View, Permissions.Reports.ViewTenants]);
        var limitedClient = await CreateClientForUserAsync(limitedUser);

        var limitedLanding = await (await limitedClient.GetAsync("/api/platform/reports/landing"))
            .Content.ReadFromJsonAsync<ApiResponse<ReportsLandingDto>>(JsonOptions);
        var onlyCard = Assert.Single(limitedLanding!.Data!.Cards);
        Assert.Equal("tenants", onlyCard.Key);
        Assert.Equal(HttpStatusCode.Forbidden, (await limitedClient.GetAsync("/api/platform/reports/commercial")).StatusCode);

        // Seed representative commercial, subscription, plan, branch, user, and analytics data
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var analytics = scope.ServiceProvider.GetRequiredService<IAnalyticsInstrumentationService>();

            var plan = Plan.Create($"RptPlan {marker}", "Desc", new PlanResourceLimits(2, 5, null, 10, 5, null, null, null, null), true);
            plan.AddPrice(BillingCycle.Monthly, 1200m, "EGP", true);
            plan.AddPrice(BillingCycle.Yearly, 12000m, "EGP", true);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var monthlyPrice = plan.Prices.First(p => p.BillingCycle == BillingCycle.Monthly);
            var yearlyPrice = plan.Prices.First(p => p.BillingCycle == BillingCycle.Yearly);

            var t1 = Tenant.Create($"RptCo1 {marker}", $"rpt1-{marker}", "Retail", $"r1-{marker}@co.eg", "01011110001");
            var t2 = Tenant.Create($"RptCo2 {marker}", $"rpt2-{marker}", "Healthcare", $"r2-{marker}@co.eg", "01011110002");
            var t3 = Tenant.Create($"RptCo3 {marker}", $"rpt3-{marker}", "Banking", $"r3-{marker}@co.eg", "01011110003");
            t3.Suspend("Policy hold", "admin");
            db.Tenants.AddRange(t1, t2, t3);
            await db.SaveChangesAsync();

            var b1 = Branch.Create(t1.Id, "Main", "Cairo", null, "01011110001");
            var b2 = Branch.Create(t1.Id, "Second", "Giza", null, "01011110001");
            db.Branches.AddRange(b1, b2);
            await db.SaveChangesAsync();

            var sub1 = TenantSubscription.CreateActive(t1.Id, plan.Id, monthlyPrice.Id, 1200m, "EGP", BillingCycle.Monthly, plan.GetLimits(), DateTime.UtcNow.AddDays(-10), DateTime.UtcNow.AddDays(20));
            sub1.ScheduleCancellation("Switching provider", "admin"); // Still Active until EndDate!
            var sub2 = TenantSubscription.CreateActive(t2.Id, plan.Id, yearlyPrice.Id, 12000m, "EGP", BillingCycle.Yearly, plan.GetLimits(), DateTime.UtcNow.AddDays(-5), DateTime.UtcNow.AddDays(360));
            var sub3 = TenantSubscription.CreateTrial(t3.Id, plan.Id, null, 0m, "EGP", BillingCycle.Monthly, plan.GetLimits(), 14);
            db.TenantSubscriptions.AddRange(sub1, sub2, sub3);
            await db.SaveChangesAsync();

            db.TenantSubscriptionTermHistories.Add(TenantSubscriptionTermHistory.FromSubscription(sub1, SubscriptionTermChangeTypes.PlanUpgraded, "admin"));
            db.TenantSubscriptionTermHistories.Add(TenantSubscriptionTermHistory.FromSubscription(sub2, SubscriptionTermChangeTypes.TrialConverted, "admin"));
            await db.SaveChangesAsync();

            await analytics.RecordUserActivityAsync(limitedUser.Id);
            await analytics.RecordFeatureUsageAsync(FeatureKeys.BranchManagement, t1.Id, b1.Id);
        }

        // Full landing
        var adminLanding = await (await admin.GetAsync("/api/platform/reports/landing"))
            .Content.ReadFromJsonAsync<ApiResponse<ReportsLandingDto>>(JsonOptions);
        Assert.Equal(7, adminLanding!.Data!.Cards.Count);

        // Tenants report + table
        var tenantsRpt = await (await admin.GetAsync("/api/platform/reports/tenants?preset=Last30Days"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantsReportDto>>(JsonOptions);
        Assert.True(tenantsRpt!.Data!.Kpis.First(k => k.Key == "totalCompanies").NumericValue >= 3);
        var tenantsTbl = await admin.GetAsync($"/api/platform/reports/tenants/table?search={marker}");
        Assert.Equal(HttpStatusCode.OK, tenantsTbl.StatusCode);

        // Subscriptions report + table (respects scheduled cancellation & sensitive reason)
        var subsRpt = await (await admin.GetAsync("/api/platform/reports/subscriptions?preset=Last30Days"))
            .Content.ReadFromJsonAsync<ApiResponse<SubscriptionsReportDto>>(JsonOptions);
        Assert.True(subsRpt!.Data!.Kpis.First(k => k.Key == "activeSubscriptions").NumericValue >= 2);
        var subsTbl = await admin.GetAsync($"/api/platform/reports/subscriptions/table?search={marker}");
        Assert.Equal(HttpStatusCode.OK, subsTbl.StatusCode);

        // Plans report + utilization (MaxBranches 2/2 = Exceeded/Approaching, MaxCounters = Unavailable)
        var plansRpt = await (await admin.GetAsync("/api/platform/reports/plans?preset=Last30Days"))
            .Content.ReadFromJsonAsync<ApiResponse<PlansReportDto>>(JsonOptions);
        Assert.True(plansRpt!.Data!.Kpis.First(k => k.Key == "upgrades").NumericValue >= 1);
        var utilJson = await (await admin.GetAsync($"/api/platform/reports/plans/utilization?search=RptCo1")).Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var utilRow = utilJson.GetProperty("data").EnumerateArray().First();
        var limits = utilRow.GetProperty("limits").EnumerateArray().ToList();
        Assert.Contains(limits, l => l.GetProperty("limitKey").GetString() == "MaxBranches" && l.GetProperty("state").GetString() == "Approaching");
        Assert.Contains(limits, l => l.GetProperty("limitKey").GetString() == "MaxCounters" && l.GetProperty("state").GetString() == "Unavailable");

        // Users report + engagement DAU >= 1 + table
        var usersRpt = await (await admin.GetAsync("/api/platform/reports/users?preset=Last30Days"))
            .Content.ReadFromJsonAsync<ApiResponse<UsersReportDto>>(JsonOptions);
        Assert.True(usersRpt!.Data!.EngagementKpis.First(k => k.Key == "dau").NumericValue >= 1);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/platform/reports/users/table")).StatusCode);

        // Features report + table
        var featRpt = await (await admin.GetAsync("/api/platform/reports/features?preset=Last30Days"))
            .Content.ReadFromJsonAsync<ApiResponse<FeaturesReportDto>>(JsonOptions);
        Assert.True(featRpt!.Data!.Kpis.First(k => k.Key == "totalFeatures").NumericValue >= 12);
        var featTbl = await admin.GetAsync("/api/platform/reports/features/table");
        Assert.Equal(HttpStatusCode.OK, featTbl.StatusCode);

        // Commercial report: sub1 (1200/mo) + sub2 (12000/12 = 1000/mo) = >= 2200 EGP (sub3 trial excluded)
        var commRpt = await (await admin.GetAsync("/api/platform/reports/commercial?preset=Last30Days"))
            .Content.ReadFromJsonAsync<ApiResponse<CommercialReportDto>>(JsonOptions);
        var mrcv = commRpt!.Data!.Kpis.First(k => k.Key == "mrcv").NumericValue!.Value;
        var arcv = commRpt.Data.Kpis.First(k => k.Key == "arcv").NumericValue!.Value;
        Assert.True(mrcv >= 2200m);
        Assert.Equal(Math.Round(mrcv * 12m, 2), arcv);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/platform/reports/commercial/table?search={marker}")).StatusCode);

        // Intentional view tracking for Reports
        var viewResp = await admin.PostAsJsonAsync("/api/platform/history/views", new
        {
            moduleKey = "reports",
            entityType = "Reports",
            entityId = "landing",
            resourceName = "Platform Reports",
            interactionId = $"rpt-view-{marker}"
        });
        Assert.Equal(HttpStatusCode.OK, viewResp.StatusCode);
    }

    private async Task<HttpClient> CreateClientForEmailAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByEmailAsync(email);
        Assert.NotNull(user);
        return await CreateClientForUserAsync(user!);
    }

    private async Task<HttpClient> CreateClientForUserAsync(ApplicationUser user)
    {
        using var scope = _factory.Services.CreateScope();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var jwt = await tokenService.GenerateAccessToken(user);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    private async Task<ApplicationUser> CreateCustomRoleUserAsync(string email, IEnumerable<string> permissions)
    {
        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var roleName = $"CustomRpt_{Guid.NewGuid():N}"[..18];
        var role = ApplicationRole.CreateCustom(roleName, "Custom test role");
        await roleManager.CreateAsync(role);
        foreach (var p in permissions)
        {
            await roleManager.AddClaimAsync(role, new System.Security.Claims.Claim(Permissions.ClaimType, p));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = roleName,
            PhoneNumber = $"010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true,
            CreatedAt = DateTime.UtcNow
        };
        await userManager.CreateAsync(user, "Test@12345");
        await userManager.AddToRoleAsync(user, roleName);
        return user;
    }
}
