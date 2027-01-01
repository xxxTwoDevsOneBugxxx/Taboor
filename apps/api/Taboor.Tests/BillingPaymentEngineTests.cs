using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.Payments.DTOs;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services.Billing;
using Xunit;

namespace Taboor.Tests;

public class BillingPaymentEngineUnitTests
{
    private sealed class StubGatewayProvider(string key) : IPaymentGatewayProvider
    {
        public string ProviderKey => key;
        public PaymentGatewayCapabilities Capabilities => new(true, false, true, false, false, false, false);

        public Task<GatewayCheckoutResult> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken ct = default)
            => Task.FromResult(new GatewayCheckoutResult(true, "ORD-1", "SESS-1", "https://example.test/pay"));

        public Task<GatewayTransactionVerification> VerifyTransactionAsync(string externalTransactionId, BillingEnvironment environment, CancellationToken ct = default)
            => Task.FromResult(new GatewayTransactionVerification(PaymentAttemptStatus.Unknown, null, null, externalTransactionId, null));
    }

    [Fact]
    public void PaymentGatewayRegistry_ResolvesCaseInsensitively_AndReturnsNullForUnknown()
    {
        var registry = new PaymentGatewayRegistry([new StubGatewayProvider("Paymob")]);

        Assert.NotNull(registry.GetProvider("paymob"));
        Assert.NotNull(registry.GetProvider(" PAYMOB "));
        Assert.Null(registry.GetProvider("stripe"));
        Assert.Single(registry.GetAllProviders());
    }

    [Fact]
    public void WebhookEventLog_EnforcesRequiredFields_AndTracksLifecycleTransitions()
    {
        Assert.Throws<ArgumentException>(() =>
            WebhookEventLog.CreateReceived("", BillingEnvironment.Test, "evt-1", "TRANSACTION", "abc"));

        var log = WebhookEventLog.CreateReceived(
            "Paymob",
            BillingEnvironment.Test,
            "evt-123",
            "TRANSACTION",
            "ABCDEF0123",
            sanitizedPayloadSummary: "{\"success\":true}",
            externalTransactionId: "TX-1",
            externalOrderId: "ORD-1");

        Assert.Equal("paymob", log.ProviderKey);
        Assert.Equal(WebhookProcessingStatus.Received, log.Status);

        var paymentId = Guid.NewGuid();
        log.MarkProcessed(paymentId, "TX-1", "ORD-1");
        Assert.Equal(WebhookProcessingStatus.Processed, log.Status);
        Assert.Equal(paymentId, log.RelatedPaymentId);
        Assert.NotNull(log.ProcessedAtUtc);

        log.MarkFailed("Timeout");
        Assert.Equal(WebhookProcessingStatus.Failed, log.Status);
        Assert.Equal("Timeout", log.ErrorMessageSafe);
    }
}

[Collection("SqlServerShard4")]
[Trait("RequiresSqlServer", "true")]
public class BillingPaymentEngineIntegrationTests : IAsyncLifetime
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

            var roleName = $"BillingPayRole-{Guid.NewGuid():N}"[..24];
            var role = new ApplicationRole { Name = roleName, Description = "Billing payment test role" };
            await roleManager.CreateAsync(role);

            foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Billing Payment Admin",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            await userManager.CreateAsync(user, "Test@1234");
            await userManager.AddToRoleAsync(user, roleName);
        }

        return await _factory.CreateClientForEmailAsync(email);
    }

    private async Task<(Guid TenantId, BillingInvoiceDetailDto Invoice)> CreateIssuedInvoiceAsync(decimal amount = 500m)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var gateway = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
        gateway.UpdateConfiguration(gateway.DisplayNameEn, gateway.DisplayNameAr,
            "1255704", "6052506", "1096362", null, "card");
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"PayClinic {suffix}", $"payclinic-{suffix}", $"pay-{suffix}@taboor.test", "01012345678");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var draft = await sender.Send(new CreateDraftInvoiceCommand(
            TenantId: tenant.Id,
            TenantSubscriptionId: null,
            WorkflowType: BillingWorkflowType.Manual,
            Purpose: InvoicePurpose.ManualBilling,
            Currency: "EGP",
            BillingPeriodStartUtc: null,
            BillingPeriodEndUtc: null,
            DueAtUtc: DateTime.UtcNow.AddDays(7),
            Notes: "Payment engine test",
            InternalNotes: null,
            IdempotencyKey: $"inv-{suffix}",
            LineItems:
            [
                new DraftInvoiceLineItemInput("Monthly Plan", "الباقة الشهرية", 1, amount, 0m)
            ]));

        var issued = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));
        return (tenant.Id, issued);
    }

    private static PaymentConfirmationRequest CompletePaymobEvidence(
        Guid paymentId, decimal amount, string transactionId, string orderId) => new(
            PaymentId: paymentId, ExternalPaymentId: transactionId, ExternalOrderId: orderId,
            VerifiedAmount: amount, VerifiedCurrency: "EGP", ExternalAttemptId: transactionId,
            VerifiedMerchantOrderId: paymentId.ToString("N"),
            VerifiedEnvironment: BillingEnvironment.Test, VerifiedIntegrationId: "6052506",
            VerifiedOutcome: PaymentAttemptStatus.Succeeded);

    [Fact]
    public async Task ConfirmPayment_AllocatesToInvoice_IssuesSingleReceipt_AndIsIdempotentUnderConcurrency()
    {
        var (tenantId, invoice) = await CreateIssuedInvoiceAsync(750m);

        Guid paymentId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var payment = BillingPayment.CreatePending(
                tenantId: tenantId,
                gatewayKey: "paymob",
                environment: BillingEnvironment.Test,
                workflowType: BillingWorkflowType.AutomaticOnline,
                amount: 750m,
                currency: "EGP",
                invoiceId: invoice.Id);
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();
            paymentId = payment.Id;
        }

        // Fire 4 concurrent confirmation calls simulating duplicate webhooks + verify race.
        var tasks = Enumerable.Range(0, 4).Select(async idx =>
        {
            using var scope = _factory.Services.CreateScope();
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            return await processor.ConfirmPaymentAsync(CompletePaymobEvidence(
                paymentId, 750m, "887701", "887702") with
            { ExternalAttemptId = $"ATT-{idx}", Source = "ConcurrencyTest" });
        });

        var results = await Task.WhenAll(tasks);

        Assert.All(results, r => Assert.Equal(PaymentStatus.Succeeded, r.Status));
        Assert.Equal(1, results.Count(r => !r.AlreadyConfirmed));
        Assert.Equal(3, results.Count(r => r.AlreadyConfirmed));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var persistedPayment = await db.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == paymentId);
            var persistedInvoice = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invoice.Id);
            var allocations = await db.BillingPaymentAllocations.AsNoTracking().Where(a => a.PaymentId == paymentId).ToListAsync();
            var receipts = await db.BillingReceipts.AsNoTracking().Where(r => r.PaymentId == paymentId).ToListAsync();

            Assert.Equal(PaymentStatus.Succeeded, persistedPayment.Status);
            Assert.Equal(InvoiceStatus.Paid, persistedInvoice.Status);
            Assert.Equal(0m, persistedInvoice.OutstandingBalance);
            Assert.Single(allocations);
            Assert.Equal(750m, allocations[0].AllocatedAmount);
            Assert.Single(receipts);
            Assert.Equal(750m, receipts[0].Amount);
        }
    }

    [Fact]
    public async Task ConfirmPayment_RejectsAmountOrCurrencyMismatch_AndNonSuccessNeverMarksSucceeded()
    {
        var (tenantId, invoice) = await CreateIssuedInvoiceAsync(500m);

        Guid paymentId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var payment = BillingPayment.CreatePending(
                tenantId: tenantId,
                gatewayKey: "paymob",
                environment: BillingEnvironment.Test,
                workflowType: BillingWorkflowType.AutomaticOnline,
                amount: 500m,
                currency: "EGP",
                invoiceId: invoice.Id);
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();
            paymentId = payment.Id;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();

            await Assert.ThrowsAsync<AppException>(() => processor.ConfirmPaymentAsync(
                CompletePaymobEvidence(paymentId, 499m, "887703", "887704")));

            await Assert.ThrowsAsync<AppException>(() => processor.ConfirmPaymentAsync(
                CompletePaymobEvidence(paymentId, 500m, "887703", "887704") with { VerifiedCurrency = "USD" }));

            var unknownStatus = await processor.RecordNonSuccessOutcomeAsync(
                new PaymentOutcomeRequest(paymentId, PaymentAttemptStatus.Unknown, FailureCode: "TIMEOUT", FailureMessageSafe: "Gateway timeout"));
            Assert.Equal(PaymentStatus.Unknown, unknownStatus);

            var failedStatus = await processor.RecordNonSuccessOutcomeAsync(
                new PaymentOutcomeRequest(paymentId, PaymentAttemptStatus.Failed, FailureCode: "DECLINED", FailureMessageSafe: "Card declined"));
            Assert.Equal(PaymentStatus.Failed, failedStatus);

            // Confirming succeeded now works, and subsequent failed signal cannot downgrade Succeeded.
            var confirmed = await processor.ConfirmPaymentAsync(
                CompletePaymobEvidence(paymentId, 500m, "887703", "887704"));
            Assert.Equal(PaymentStatus.Succeeded, confirmed.Status);

            var postConfirmStatus = await processor.RecordNonSuccessOutcomeAsync(
                new PaymentOutcomeRequest(paymentId, PaymentAttemptStatus.Failed, FailureCode: "STALE"));
            Assert.Equal(PaymentStatus.Succeeded, postConfirmStatus);
        }
    }

    [Fact]
    public async Task WebhookEventLog_UniqueIndex_PreventsDuplicateExternalEvent()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var first = WebhookEventLog.CreateReceived("paymob", BillingEnvironment.Test, "EVT-DUP-1", "TRANSACTION", "hash1");
        db.WebhookEventLogs.Add(first);
        await db.SaveChangesAsync();

        var duplicate = WebhookEventLog.CreateReceived("paymob", BillingEnvironment.Test, "EVT-DUP-1", "TRANSACTION", "hash1");
        db.WebhookEventLogs.Add(duplicate);
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.True(BillingSqlExceptionClassifier.IsUniqueConstraintViolation(ex));
    }

    [Fact]
    public async Task PaymentsEndpoints_ListAndDetail_EnforcePermissionsAndReturnConfirmedPayment()
    {
        var (tenantId, invoice) = await CreateIssuedInvoiceAsync(300m);

        Guid paymentId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var payment = BillingPayment.CreatePending(
                tenantId: tenantId,
                gatewayKey: "paymob",
                environment: BillingEnvironment.Test,
                workflowType: BillingWorkflowType.AutomaticOnline,
                amount: 300m,
                currency: "EGP",
                invoiceId: invoice.Id);
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();
            paymentId = payment.Id;

            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(CompletePaymobEvidence(
                paymentId, 300m, "887705", "887706"));
        }

        var viewerClient = await CreateClientWithPermissionsAsync("pay-viewer@taboor.test", Permissions.Billing.View);
        var listResp = await viewerClient.GetAsync($"/api/platform/billing/payments?invoiceId={invoice.Id}");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);

        var detailResp = await viewerClient.GetAsync($"/api/platform/billing/payments/{paymentId}");
        Assert.Equal(HttpStatusCode.OK, detailResp.StatusCode);
        var detailBody = await detailResp.Content.ReadFromJsonAsync<ApiResponse<BillingPaymentDetailDto>>(JsonOptions);
        Assert.NotNull(detailBody?.Data);
        Assert.Equal(PaymentStatus.Succeeded, detailBody!.Data!.Status);
        Assert.Single(detailBody.Data.Allocations);
        Assert.NotNull(detailBody.Data.ReceiptNumber);

        // Viewer without Collect cannot initiate or verify payments.
        var verifyForbidden = await viewerClient.PostAsync($"/api/platform/billing/payments/{paymentId}/verify", null);
        Assert.Equal(HttpStatusCode.Forbidden, verifyForbidden.StatusCode);
    }
}
