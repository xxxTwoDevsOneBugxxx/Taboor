using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;
using Taboor_Application.Features.Billing.Payments.Commands.InitiateBillingPayment;
using Taboor_Application.Features.Billing.Payments.Commands.VerifyBillingPayment;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerShard4")]
[Trait("RequiresSqlServer", "true")]
public sealed class BillingPaymobInquiryEvidenceTests : IAsyncLifetime
{
    private readonly SqlServerLocalDbFactory _factory = new(4);
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    [Theory]
    [InlineData("all-missing")]
    [InlineData("amount-missing")]
    [InlineData("currency-missing")]
    [InlineData("order-missing")]
    [InlineData("merchant-order-missing")]
    [InlineData("integration-missing")]
    [InlineData("amount-wrong")]
    [InlineData("currency-wrong")]
    [InlineData("environment-wrong")]
    [InlineData("payment-wrong")]
    [InlineData("transaction-malformed")]
    [InlineData("order-malformed")]
    [InlineData("integration-malformed")]
    [InlineData("failed-payment-wrong")]
    public async Task InvalidInquiryEvidence_RemainsUncertain_AndCannotFundInvoice(string defect)
    {
        var http = new InquiryHandler();
        using var app = CreateApp(http);
        var (paymentId, invoiceId) = await SeedAsync(app.Services);
        http.Payload = InquiryJson(paymentId, defect);

        using (var scope = app.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            try { await sender.Send(new VerifyBillingPaymentCommand(paymentId)); }
            catch (AppException) { /* Invalid bindings deliberately return conflict. */ }
        }

        await AssertUnfundedAsync(app.Services, paymentId, invoiceId);
        using var duplicateScope = app.Services.CreateScope();
        var duplicateSender = duplicateScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        await Assert.ThrowsAsync<AppException>(() => duplicateSender.Send(
            new InitiateBillingPaymentCommand(invoiceId, "paymob", IdempotencyKey: $"duplicate-{defect}")));
    }

    [Fact]
    public async Task CompleteInquiry_ConfirmsOnce_AndRepeatedInquiryDoesNotDuplicateFunding()
    {
        var http = new InquiryHandler();
        using var app = CreateApp(http);
        var (paymentId, invoiceId) = await SeedAsync(app.Services);
        http.Payload = InquiryJson(paymentId);

        using (var scope = app.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            Assert.Equal(PaymentStatus.Succeeded, (await sender.Send(new VerifyBillingPaymentCommand(paymentId))).Status);
            Assert.Equal(PaymentStatus.Succeeded, (await sender.Send(new VerifyBillingPaymentCommand(paymentId))).Status);
        }
        await AssertFundedOnceAsync(app.Services, paymentId, invoiceId);
        Assert.Equal(1, http.Inquiries);
    }

    [Fact]
    public async Task TimeoutAfterPossibleExternalSuccess_PreservesReservation_ThenValidRetryConfirms()
    {
        var http = new InquiryHandler { TimeoutNextInquiry = true };
        using var app = CreateApp(http);
        var (paymentId, invoiceId) = await SeedAsync(app.Services);
        http.Payload = InquiryJson(paymentId);
        using (var scope = app.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            await sender.Send(new VerifyBillingPaymentCommand(paymentId));
        }
        await AssertUnfundedAsync(app.Services, paymentId, invoiceId);
        using (var scope = app.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            await sender.Send(new VerifyBillingPaymentCommand(paymentId));
        }
        await AssertFundedOnceAsync(app.Services, paymentId, invoiceId);
    }

    [Fact]
    public async Task ConcurrentConfirmation_AndConflictingReplay_CannotDuplicateOrRewriteFunding()
    {
        using var app = CreateApp(new InquiryHandler());
        var (paymentId, invoiceId) = await SeedAsync(app.Services);
        PaymentConfirmationRequest Valid(string transaction) => new(
            paymentId, transaction, "778899", 500m, "EGP", DateTime.UtcNow,
            VerifiedMerchantOrderId: paymentId.ToString("N"),
            VerifiedEnvironment: BillingEnvironment.Test,
            VerifiedIntegrationId: "6052506",
            VerifiedOutcome: PaymentAttemptStatus.Succeeded);

        async Task ConfirmAsync()
        {
            using var scope = app.Services.CreateScope();
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(Valid("998877"));
        }

        await Task.WhenAll(ConfirmAsync(), ConfirmAsync());
        await AssertFundedOnceAsync(app.Services, paymentId, invoiceId);
        using (var scope = app.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await Assert.ThrowsAsync<AppException>(() => processor.ConfirmPaymentAsync(Valid("998878")));
            await Assert.ThrowsAsync<AppException>(() => processor.ConfirmPaymentAsync(Valid("998877") with { VerifiedAmount = null }));
        }
        await AssertFundedOnceAsync(app.Services, paymentId, invoiceId);
    }

    private WebApplicationFactory<Program> CreateApp(InquiryHandler http) => _factory.WithWebHostBuilder(builder =>
        builder.ConfigureServices(services => services.AddSingleton<IHttpClientFactory>(new InquiryClientFactory(http))));

    private static async Task<(Guid PaymentId, Guid InvoiceId)> SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var protector = scope.ServiceProvider.GetRequiredService<IBillingCredentialProtector>();
        var gateway = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
        gateway.SetEnabled(true, isDefault: true);
        gateway.UpdateConfiguration(gateway.DisplayNameEn, gateway.DisplayNameAr, "1255704", "6052506", "1096362", null, "card");
        var credential = await db.PaymentGatewayCredentials.FirstOrDefaultAsync(c => c.PaymentGatewayId == gateway.Id && c.Environment == BillingEnvironment.Test);
        if (credential is null)
        {
            credential = PaymentGatewayCredential.Create(gateway.Id, BillingEnvironment.Test);
            db.PaymentGatewayCredentials.Add(credential);
        }
        credential.ApplySecretUpdates(protector.Protect("test_api_key"), "_key", false, null, null, false, null, null, false, "test");

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"Inquiry {suffix}", $"inq-{suffix}", $"inq-{suffix}@taboor.test", "01012345678");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var draft = await sender.Send(new CreateDraftInvoiceCommand(
            tenant.Id, null, BillingWorkflowType.AutomaticOnline, InvoicePurpose.ManualBilling, "EGP",
            null, null, DateTime.UtcNow.AddDays(7), "Inquiry evidence test", null, $"inq-{suffix}",
            [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 500m, 0m)]));
        var invoice = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));
        var payment = BillingPayment.CreatePending(tenant.Id, "paymob", BillingEnvironment.Test,
            BillingWorkflowType.AutomaticOnline, 500m, "EGP", invoiceId: invoice.Id, paymentGatewayId: gateway.Id);
        payment.SetExternalReferences(externalOrderId: "778899");
        db.BillingPayments.Add(payment);
        await db.SaveChangesAsync();
        return (payment.Id, invoice.Id);
    }

    private static string InquiryJson(Guid paymentId, string? defect = null)
    {
        var root = new JsonObject
        {
            ["id"] = 998877,
            ["success"] = true,
            ["pending"] = false,
            ["is_voided"] = false,
            ["is_refunded"] = false,
            ["amount_cents"] = 50000,
            ["currency"] = "EGP",
            ["is_live"] = false,
            ["integration_id"] = 6052506,
            ["order"] = new JsonObject { ["id"] = 778899, ["merchant_order_id"] = paymentId.ToString("N") }
        };
        switch (defect)
        {
            case "all-missing": return """{"success":true,"pending":false,"is_voided":false,"is_refunded":false}""";
            case "amount-missing": root.Remove("amount_cents"); break;
            case "currency-missing": root.Remove("currency"); break;
            case "order-missing": ((JsonObject)root["order"]!).Remove("id"); break;
            case "merchant-order-missing": ((JsonObject)root["order"]!).Remove("merchant_order_id"); break;
            case "integration-missing": root.Remove("integration_id"); break;
            case "amount-wrong": root["amount_cents"] = 40000; break;
            case "currency-wrong": root["currency"] = "USD"; break;
            case "environment-wrong": root["is_live"] = true; break;
            case "payment-wrong": ((JsonObject)root["order"]!)["merchant_order_id"] = Guid.NewGuid().ToString("N"); break;
            case "transaction-malformed": root["id"] = "not-a-provider-id"; break;
            case "order-malformed": ((JsonObject)root["order"]!)["id"] = -10; break;
            case "integration-malformed": root["integration_id"] = "invalid"; break;
            case "failed-payment-wrong":
                root["success"] = false;
                ((JsonObject)root["order"]!)["merchant_order_id"] = Guid.NewGuid().ToString("N");
                break;
        }
        return root.ToJsonString();
    }

    private static async Task AssertUnfundedAsync(IServiceProvider services, Guid paymentId, Guid invoiceId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var payment = await db.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == paymentId);
        var invoice = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invoiceId);
        Assert.Equal(PaymentStatus.Unknown, payment.Status);
        Assert.Equal(0m, invoice.AmountPaid);
        Assert.Equal(500m, invoice.OutstandingBalance);
        Assert.Equal(0, await db.BillingPaymentAllocations.CountAsync(a => a.PaymentId == paymentId));
        Assert.Equal(0, await db.BillingReceipts.CountAsync(r => r.PaymentId == paymentId));
    }

    private static async Task AssertFundedOnceAsync(IServiceProvider services, Guid paymentId, Guid invoiceId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var payment = await db.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == paymentId);
        var invoice = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invoiceId);
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal("998877", payment.ExternalPaymentId);
        Assert.Equal(500m, invoice.AmountPaid);
        Assert.Equal(0m, invoice.OutstandingBalance);
        Assert.Equal(1, await db.BillingPaymentAllocations.CountAsync(a => a.PaymentId == paymentId));
        Assert.Equal(1, await db.BillingReceipts.CountAsync(r => r.PaymentId == paymentId));
    }

    private sealed class InquiryClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://accept.paymob.com/api/")
        };
    }

    private sealed class InquiryHandler : HttpMessageHandler
    {
        public string Payload { get; set; } = "{}";
        public bool TimeoutNextInquiry { get; set; }
        public int Inquiries { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                Inquiries++;
                if (TimeoutNextInquiry)
                {
                    TimeoutNextInquiry = false;
                    throw new TaskCanceledException("Simulated timeout after possible external success");
                }
                return Task.FromResult(Json(Payload));
            }
            return Task.FromResult(Json("""{"token":"test-token"}"""));
        }

        private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
    }
}
