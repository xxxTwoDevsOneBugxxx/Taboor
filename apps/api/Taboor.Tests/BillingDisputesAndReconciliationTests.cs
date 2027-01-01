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
using Taboor_Application.Features.Billing.Disputes.DTOs;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation;
using Taboor_Application.Features.Billing.Reconciliation.DTOs;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class BillingDisputesAndReconciliationIntegrationTests : IAsyncLifetime
{
    private const string TestPaymobIntegrationId = "6052506";

    private static async Task ConfigureTestPaymobEvidenceAsync(ApplicationDbContext db)
    {
        var gateway = await db.PaymentGateways.FirstAsync(g =>
            g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
        gateway.UpdateConfiguration(gateway.DisplayNameEn, gateway.DisplayNameAr,
            "1255704", TestPaymobIntegrationId, "1096362", null, "card");
        await db.SaveChangesAsync();
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SqlServerLocalDbFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private async Task<HttpClient> CreateClientWithPermissionsAsync(string email, params string[] permissions)
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

            var roleName = $"DispRecRole-{Guid.NewGuid():N}"[..24];
            var role = new ApplicationRole { Name = roleName, Description = "Disputes & reconciliation test role" };
            await roleManager.CreateAsync(role);

            foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Disputes Admin",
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
    public async Task Disputes_PreserveAccessWhilePending_AndLostFullDisputeCancelsSubscription()
    {
        Guid subId;
        Guid paymentId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await ConfigureTestPaymobEvidenceAsync(db);
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"DispClinic {suffix}", $"disp-{suffix}", $"disp-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
            var plan = Plan.Create($"DispPlan {suffix}", "Plan", limits, isActive: true);
            db.Tenants.Add(tenant);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var sub = TenantSubscription.CreateActive(
                tenant.Id, plan.Id, null, 500m, "EGP", BillingCycle.Monthly,
                limits, DateTime.UtcNow, DateTime.UtcNow.AddMonths(1), plan.Name);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var draftInv = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.InitialSubscription, "EGP",
                sub.StartDate, sub.EndDate, DateTime.UtcNow.AddDays(7), "Disp Inv", null, $"d-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 500m, 0m)]));
            var issuedInv = await sender.Send(new IssueInvoiceCommand(draftInv.Id, draftInv.ConcurrencyStamp));

            var payment = BillingPayment.CreatePending(
                tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.AutomaticOnline,
                500m, "EGP", invoiceId: issuedInv.Id, tenantSubscriptionId: sub.Id);
            var orderId = Random.Shared.NextInt64(1, long.MaxValue).ToString();
            payment.SetExternalReferences(externalOrderId: orderId);
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();

            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                payment.Id, VerifiedAmount: 500m, VerifiedCurrency: "EGP",
                ExternalPaymentId: Random.Shared.NextInt64(1, long.MaxValue).ToString(),
                ExternalOrderId: orderId,
                VerifiedMerchantOrderId: payment.Id.ToString("N"),
                VerifiedEnvironment: BillingEnvironment.Test,
                VerifiedIntegrationId: TestPaymobIntegrationId,
                VerifiedOutcome: PaymentAttemptStatus.Succeeded));

            subId = sub.Id;
            paymentId = payment.Id;
        }

        var client = await CreateClientWithPermissionsAsync(
            "dispute-admin@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Reconcile);

        var openResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/payments/{paymentId}/disputes",
            new
            {
                ProviderDisputeId = "CB-1001",
                DisputedAmount = 500m,
                ChargebackFeeAmount = 50m,
                Reason = "Cardholder unrecognized transaction",
                AdminNotes = "Gathering evidence"
            });
        Assert.Equal(HttpStatusCode.OK, openResp.StatusCode);
        var dispute = (await openResp.Content.ReadFromJsonAsync<ApiResponse<PaymentDisputeDto>>(JsonOptions))!.Data!;
        Assert.Equal(DisputeStatus.Opened, dispute.Status);
        Assert.Equal(50m, dispute.ChargebackFeeAmount);

        // Pending dispute preserves Active subscription
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Active, sub.Status);
        }

        // Lost full chargeback cancels subscription
        var loseResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/disputes/{dispute.Id}/resolve",
            new { Won = false, AdminNotes = "Bank ruled in cardholder favor" });
        Assert.Equal(HttpStatusCode.OK, loseResp.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Canceled, sub.Status);
        }

        // H4: Duplicate dispute resolution returns 409 Conflict
        var dupResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/disputes/{dispute.Id}/resolve",
            new { Won = true, AdminNotes = "Duplicate resolve attempt" });
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);
    }

    [Fact]
    public async Task H4_HistoricalLostChargeback_OnEarlierPeriodPayment_DoesNotCancelNewerRenewedSubscription()
    {
        Guid subId;
        Guid janPaymentId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await ConfigureTestPaymobEvidenceAsync(db);
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"HistDisp {suffix}", $"hdisp-{suffix}", $"hdisp-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
            var plan = Plan.Create($"HistDispPlan {suffix}", "Plan", limits, isActive: true);
            db.Tenants.Add(tenant);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var janStart = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var janEnd = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);
            var febEnd = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

            var sub = TenantSubscription.CreateActive(
                tenant.Id, plan.Id, null, 500m, "EGP", BillingCycle.Monthly,
                limits, janStart, febEnd, plan.Name);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var janDraft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.InitialSubscription, "EGP",
                janStart, janEnd, janStart.AddDays(7), "Jan Inv", null, $"djan-{suffix}",
                [new DraftInvoiceLineItemInput("Jan", "يناير", 1, 500m, 0m)]));
            var janInv = await sender.Send(new IssueInvoiceCommand(janDraft.Id, janDraft.ConcurrencyStamp));

            var janPayment = BillingPayment.CreatePending(
                tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.OnlinePaymentLink,
                500m, "EGP", invoiceId: janInv.Id, tenantSubscriptionId: sub.Id);
            var orderId = Random.Shared.NextInt64(1, long.MaxValue).ToString();
            janPayment.SetExternalReferences(externalOrderId: orderId);
            db.BillingPayments.Add(janPayment);
            await db.SaveChangesAsync();

            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                janPayment.Id, VerifiedAmount: 500m, VerifiedCurrency: "EGP",
                ExternalPaymentId: Random.Shared.NextInt64(1, long.MaxValue).ToString(),
                ExternalOrderId: orderId,
                VerifiedMerchantOrderId: janPayment.Id.ToString("N"),
                VerifiedEnvironment: BillingEnvironment.Test,
                VerifiedIntegrationId: TestPaymobIntegrationId,
                VerifiedOutcome: PaymentAttemptStatus.Succeeded));

            var febDraft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.SubscriptionRenewal, "EGP",
                janEnd, febEnd, janEnd.AddDays(7), "Feb Inv", null, $"dfeb-{suffix}",
                [new DraftInvoiceLineItemInput("Feb", "فبراير", 1, 500m, 0m)]));
            var febInv = await sender.Send(new IssueInvoiceCommand(febDraft.Id, febDraft.ConcurrencyStamp));

            var febPayment = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                500m, "EGP", invoiceId: febInv.Id, tenantSubscriptionId: sub.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            db.BillingPayments.Add(febPayment);
            await db.SaveChangesAsync();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(febPayment.Id, VerifiedAmount: 500m, VerifiedCurrency: "EGP"));

            subId = sub.Id;
            janPaymentId = janPayment.Id;
        }

        var client = await CreateClientWithPermissionsAsync(
            "h4-hist@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Reconcile);

        var openResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/payments/{janPaymentId}/disputes",
            new
            {
                ProviderDisputeId = $"CB-HIST-{Guid.NewGuid():N}",
                DisputedAmount = 500m,
                ChargebackFeeAmount = 25m,
                Reason = "Historical dispute on Jan payment"
            });
        Assert.Equal(HttpStatusCode.OK, openResp.StatusCode);
        var dispute = (await openResp.Content.ReadFromJsonAsync<ApiResponse<PaymentDisputeDto>>(JsonOptions))!.Data!;

        var loseResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/disputes/{dispute.Id}/resolve",
            new { Won = false, AdminNotes = "Lost historical chargeback" });
        Assert.Equal(HttpStatusCode.OK, loseResp.StatusCode);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var subDb = await verifyDb.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, subDb.Status);
    }

    [Fact]
    public async Task Reconciliation_DetectsUnknownPaymentOnce_AndResolvesWithAudit()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"RecClinic {suffix}", $"rec-{suffix}", $"rec-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var unknownPay = BillingPayment.CreatePending(
                tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.AutomaticOnline, 250m, "EGP");
            unknownPay.MarkUnknown();
            db.BillingPayments.Add(unknownPay);
            await db.SaveChangesAsync();
        }

        var client = await CreateClientWithPermissionsAsync(
            "rec-admin@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Reconcile);

        var run1Resp = await client.PostAsJsonAsync("/api/platform/billing/reconciliation/run", new { ProviderKey = "paymob" });
        Assert.Equal(HttpStatusCode.OK, run1Resp.StatusCode);
        var run1 = (await run1Resp.Content.ReadFromJsonAsync<ApiResponse<ReconciliationRunDto>>(JsonOptions))!.Data!;
        Assert.True(run1.DiscrepanciesFound >= 1);

        // Second run must NOT duplicate already open discrepancies
        var run2Resp = await client.PostAsJsonAsync("/api/platform/billing/reconciliation/run", new { ProviderKey = "paymob" });
        Assert.Equal(HttpStatusCode.OK, run2Resp.StatusCode);
        var run2 = (await run2Resp.Content.ReadFromJsonAsync<ApiResponse<ReconciliationRunDto>>(JsonOptions))!.Data!;
        Assert.Equal(0, run2.DiscrepanciesFound);

        var discId = run1.Discrepancies[0].Id;
        var resResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/reconciliation/discrepancies/{discId}/resolve",
            new { Dismiss = false, ResolutionNotes = "Verified manually with Paymob portal" });
        Assert.Equal(HttpStatusCode.OK, resResp.StatusCode);
        var resBody = (await resResp.Content.ReadFromJsonAsync<ApiResponse<ReconciliationDiscrepancyDto>>(JsonOptions))!.Data!;
        Assert.Equal(ReconciliationDiscrepancyStatus.Resolved, resBody.Status);
    }

    [Fact]
    public async Task M4_RunReconciliation_SupportsBoundedCursorPagination_AndDisclosesListingCapability()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"M4Clinic {suffix}", $"m4-{suffix}", $"m4-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            for (var i = 0; i < 3; i++)
            {
                var p = BillingPayment.CreatePending(
                    tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.AutomaticOnline, 100m + i, "EGP");
                db.BillingPayments.Add(p);
            }
            await db.SaveChangesAsync();
        }

        using var recScope = _factory.Services.CreateScope();
        var sender = recScope.ServiceProvider.GetRequiredService<MediatR.ISender>();

        var page1 = await sender.Send(new RunReconciliationCommand(ProviderKey: "paymob", PageSize: 2, Currency: "EGP"));
        Assert.Equal(2, page1.TotalChecked);
        Assert.True(page1.HasMore);
        Assert.NotNull(page1.NextCursorPaymentId);
        Assert.False(page1.ProviderListingSupported);

        var page2 = await sender.Send(new RunReconciliationCommand(
            ProviderKey: "paymob", PageSize: 2, AfterPaymentId: page1.NextCursorPaymentId, Currency: "EGP"));
        Assert.True(page2.TotalChecked >= 1);
    }
}
