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
using Taboor_Application.Features.Billing.Subscriptions.Commands.RecordAutoRenewConsent;
using Taboor_Application.Features.Subscriptions.Common;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class BillingSubscriptionLifecycleUnitTests
{
    [Fact]
    public void CalendarBilling_And_AccessPolicyMatrix_PreserveApprovedRules()
    {
        // Calendar boundaries
        Assert.Equal(new DateTime(2025, 2, 28, 12, 0, 0, DateTimeKind.Utc),
            TenantSubscription.AddBillingCycle(new DateTime(2025, 1, 31, 12, 0, 0, DateTimeKind.Utc), BillingCycle.Monthly));
        Assert.Equal(new DateTime(2024, 2, 29, 12, 0, 0, DateTimeKind.Utc),
            TenantSubscription.AddBillingCycle(new DateTime(2024, 1, 31, 12, 0, 0, DateTimeKind.Utc), BillingCycle.Monthly));
        Assert.Equal(new DateTime(2025, 2, 28, 12, 0, 0, DateTimeKind.Utc),
            TenantSubscription.AddBillingCycle(new DateTime(2024, 2, 29, 12, 0, 0, DateTimeKind.Utc), BillingCycle.Yearly));

        var limits = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
        var now = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        var sub = TenantSubscription.CreateActive(
            Guid.NewGuid(), 1, null, 500m, "EGP", BillingCycle.Monthly,
            limits, now.AddDays(-30), now.AddDays(-1), "Pro");

        // 1. Expired active -> Restricted
        Assert.Equal(SubscriptionAccessMode.Restricted, SubscriptionAccessPolicy.Evaluate(false, TenantStatus.Active, sub, now));

        // 2. PastDue within grace -> Normal
        sub.EnterPastDueGracePeriod(now.AddDays(3));
        Assert.Equal(SubscriptionAccessMode.Normal, SubscriptionAccessPolicy.Evaluate(false, TenantStatus.Active, sub, now));

        // 3. PastDue after grace -> Restricted
        Assert.Equal(SubscriptionAccessMode.Restricted, SubscriptionAccessPolicy.Evaluate(false, TenantStatus.Active, sub, now.AddDays(4)));

        // 4. Suspended tenant ALWAYS Denied even if subscription is in grace or active
        Assert.Equal(SubscriptionAccessMode.Denied, SubscriptionAccessPolicy.Evaluate(false, TenantStatus.Suspended, sub, now));
        Assert.Equal(SubscriptionAccessMode.Denied, SubscriptionAccessPolicy.Evaluate(true, TenantStatus.Active, sub, now));
    }
}

[Collection("SqlServerShard4")]
[Trait("RequiresSqlServer", "true")]
public class BillingSubscriptionLifecycleIntegrationTests : IAsyncLifetime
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

            var roleName = $"SubLifeRole-{Guid.NewGuid():N}"[..24];
            var role = new ApplicationRole { Name = roleName, Description = "Sub lifecycle test role" };
            await roleManager.CreateAsync(role);

            foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Sub Lifecycle Admin",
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
    public async Task RenewalBilling_GracePeriod_AndPaidExtension_AreIdempotent()
    {
        Guid tenantId;
        Guid subId;
        DateTime originalEndDate = new(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"LifeClinic {suffix}", $"life-{suffix}", $"life-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
            var plan = Plan.Create($"LifePlan {suffix}", "Plan", limits, isActive: true);
            db.Tenants.Add(tenant);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var sub = TenantSubscription.CreateActive(
                tenant.Id, plan.Id, null, 600m, "EGP", BillingCycle.Monthly,
                limits, originalEndDate.AddMonths(-1), originalEndDate, plan.Name);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
            subId = sub.Id;
        }

        var client = await CreateClientWithPermissionsAsync(
            "sublife@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Collect,
            Permissions.Billing.ManageInvoices);

        // 1. Issue renewal invoice (enters PastDue grace period since EndDate is in the past)
        var renResp1 = await client.PostAsync($"/api/platform/billing/subscriptions/{subId}/renewal-invoice", null);
        Assert.Equal(HttpStatusCode.OK, renResp1.StatusCode);
        var inv1 = (await renResp1.Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions))!.Data!;

        // 2. Duplicate renewal-invoice call returns same invoice idempotently
        var renResp2 = await client.PostAsync($"/api/platform/billing/subscriptions/{subId}/renewal-invoice", null);
        Assert.Equal(HttpStatusCode.OK, renResp2.StatusCode);
        var inv2 = (await renResp2.Content.ReadFromJsonAsync<ApiResponse<BillingInvoiceDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(inv1.Id, inv2.Id);

        // 3. Pay the renewal invoice -> restores Active, clears GracePeriodEndsAtUtc, extends EndDate by 1 month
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
                600m, "EGP", invoiceId: inv1.Id, tenantSubscriptionId: subId);
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();

            var confirmReq = new PaymentConfirmationRequest(
                payment.Id,
                ExternalPaymentId: "800101",
                ExternalOrderId: "900101",
                VerifiedAmount: 600m,
                VerifiedCurrency: "EGP",
                VerifiedMerchantOrderId: payment.Id.ToString("N"),
                VerifiedIntegrationId: integrationId,
                VerifiedEnvironment: BillingEnvironment.Test,
                VerifiedOutcome: PaymentAttemptStatus.Succeeded);

            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(confirmReq);
            // Repeat confirmation -> must NOT double-extend EndDate
            await processor.ConfirmPaymentAsync(confirmReq);

            var updatedSub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Active, updatedSub.Status);
            Assert.Null(updatedSub.GracePeriodEndsAtUtc);
            Assert.Equal(TenantSubscription.AddBillingCycle(originalEndDate, BillingCycle.Monthly), updatedSub.EndDate);
        }

        // 4. Record and revoke auto-renew consent
        var grantResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/subscriptions/{subId}/auto-renew-consent",
            new { GrantConsent = true, ConsentSource = "PlatformAdminTest" });
        Assert.Equal(HttpStatusCode.OK, grantResp.StatusCode);
        var grantBody = await grantResp.Content.ReadFromJsonAsync<ApiResponse<AutoRenewConsentDto>>(JsonOptions);
        Assert.True(grantBody!.Data!.IsConsented);
    }
}
