using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.Subscriptions.Commands.SchedulePlanDowngrade;
using Taboor_Application.Features.Billing.Subscriptions.Commands.SendPriceChangeNotice;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class BillingSubscriptionChangesUnitTests
{
    [Fact]
    public void PriceChangeNotice_EnforcesMinimum30DaysAdvanceNotice()
    {
        var now = new DateTime(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc);
        var notice = PriceChangeNotice.Create(
            Guid.NewGuid(), Guid.NewGuid(), null, 300m, 400m, "EGP", minimumNoticeDays: 10, notifiedAtUtc: now);

        Assert.Equal(now.AddDays(30), notice.EarliestEffectiveAtUtc);
    }
}

[Collection("SqlServerShard4")]
[Trait("RequiresSqlServer", "true")]
public class BillingSubscriptionChangesIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SqlServerLocalDbFactory _factory = new(4);

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private async Task<HttpClient> CreateClientWithPermissionsAsync(string email, params string[] permissions)
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

            var roleName = $"SubChgRole-{Guid.NewGuid():N}"[..24];
            var role = new ApplicationRole { Name = roleName, Description = "Sub changes test role" };
            await roleManager.CreateAsync(role);

            foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Sub Changes Admin",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            await userManager.CreateAsync(user, "Test@1234");
            await userManager.AddToRoleAsync(user, roleName);
        }

        return await _factory.CreateClientForEmailAsync(email);
    }

    [Fact]
    public async Task ScheduledDowngrade_PaidUpgradeWithOffer_AndPriceChangeNotice_WorkEndToEnd()
    {
        Guid tenantId;
        Guid subId;
        int basicPlanId;
        Guid basicPriceId;
        int proPlanId;
        Guid proPriceId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"ChgClinic {suffix}", $"chg-{suffix}", $"chg-{suffix}@taboor.test", "01012345678");
            tenant.Activate();

            var limitsBasic = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
            var limitsPro = new PlanResourceLimits(5, 20, 10, 20, 20, 20, 200, 500, 50);

            var basicPlan = Plan.Create($"Basic {suffix}", "Basic", limitsBasic, isActive: true);
            var proPlan = Plan.Create($"Pro {suffix}", "Pro", limitsPro, isActive: true);
            db.Tenants.Add(tenant);
            db.Plans.AddRange(basicPlan, proPlan);
            await db.SaveChangesAsync();

            var basicPrice = PlanPrice.Create(basicPlan.Id, BillingCycle.Monthly, 300m, "EGP");
            var proPrice = PlanPrice.Create(proPlan.Id, BillingCycle.Monthly, 600m, "EGP");
            db.PlanPrices.AddRange(basicPrice, proPrice);
            await db.SaveChangesAsync();

            var sub = TenantSubscription.CreateActive(
                tenant.Id, basicPlan.Id, basicPrice.Id, 300m, "EGP", BillingCycle.Monthly,
                limitsBasic, DateTime.UtcNow.AddDays(-15), DateTime.UtcNow.AddDays(15), basicPlan.Name);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            tenantId = tenant.Id;
            subId = sub.Id;
            basicPlanId = basicPlan.Id;
            basicPriceId = basicPrice.Id;
            proPlanId = proPlan.Id;
            proPriceId = proPrice.Id;
        }

        var client = await CreateClientWithPermissionsAsync(
            "subchg@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Collect,
            Permissions.Billing.ManageInvoices);

        // 1. Schedule downgrade -> Pending -> Cancel -> Re-schedule
        var schedResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/subscriptions/{subId}/schedule-downgrade",
            new { TargetPlanId = basicPlanId, TargetPlanPriceId = basicPriceId, Reason = "End of cycle" });
        Assert.Equal(HttpStatusCode.OK, schedResp.StatusCode);
        var schedBody = (await schedResp.Content.ReadFromJsonAsync<ApiResponse<ScheduledPlanChangeDto>>(JsonOptions))!.Data!;
        Assert.Equal(ScheduledPlanChangeStatus.Pending, schedBody.Status);

        var cancelResp = await client.PostAsync($"/api/platform/billing/subscriptions/{subId}/cancel-scheduled-downgrade", null);
        Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);

        var schedResp2 = await client.PostAsJsonAsync(
            $"/api/platform/billing/subscriptions/{subId}/schedule-downgrade",
            new { TargetPlanId = basicPlanId, TargetPlanPriceId = basicPriceId, Reason = "Re-scheduled" });
        Assert.Equal(HttpStatusCode.OK, schedResp2.StatusCode);

        // 2. Price change notice -> EarliestEffectiveAtUtc >= +30 days
        var noticeResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/subscriptions/{subId}/price-change-notice",
            new { NewPlanPriceId = proPriceId, NewAgreedPrice = 600m, Notes = "30d notice" });
        Assert.Equal(HttpStatusCode.OK, noticeResp.StatusCode);
        var noticeBody = (await noticeResp.Content.ReadFromJsonAsync<ApiResponse<PriceChangeNoticeDto>>(JsonOptions))!.Data!;
        Assert.True((noticeBody.EarliestEffectiveAtUtc - noticeBody.NotifiedAtUtc).TotalDays >= 30);

        // 3. Initiate paid upgrade with 300 EGP compensating offer (600 - 300 = 300 payable)
        var upgResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/subscriptions/{subId}/upgrade",
            new { TargetPlanId = proPlanId, TargetPlanPriceId = proPriceId, CompensatingOfferAmount = 300m, OfferCode = "SMART-UPG" });
        Assert.Equal(HttpStatusCode.OK, upgResp.StatusCode);
        var upgInv = (await upgResp.Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(300m, upgInv.Total);

        // 4. Confirm payment -> atomically upgrades subscription to Pro & supersedes pending scheduled downgrade
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var paymobGw = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
            if (string.IsNullOrWhiteSpace(paymobGw.IntegrationId))
            {
                paymobGw.UpdateConfiguration(paymobGw.DisplayNameEn, paymobGw.DisplayNameAr, "1255704", "6052506", "1096362", null, "card");
            }
            var integrationId = paymobGw.IntegrationId!;

            var payment = BillingPayment.CreatePending(
                tenantId, "paymob", BillingEnvironment.Test, BillingWorkflowType.AutomaticOnline,
                300m, "EGP", invoiceId: upgInv.Id, tenantSubscriptionId: subId);
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();

            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                payment.Id,
                ExternalPaymentId: "800201",
                ExternalOrderId: "900201",
                VerifiedAmount: 300m,
                VerifiedCurrency: "EGP",
                VerifiedMerchantOrderId: payment.Id.ToString("N"),
                VerifiedIntegrationId: integrationId,
                VerifiedEnvironment: BillingEnvironment.Test,
                VerifiedOutcome: PaymentAttemptStatus.Succeeded));

            var updatedSub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(proPlanId, updatedSub.PlanId);
            Assert.Equal(600m, updatedSub.AgreedPrice);

            var pendingLeft = await db.ScheduledPlanChanges.AsNoTracking()
                .CountAsync(s => s.TenantSubscriptionId == subId && s.Status == ScheduledPlanChangeStatus.Pending);
            Assert.Equal(0, pendingLeft);
        }
    }
}
