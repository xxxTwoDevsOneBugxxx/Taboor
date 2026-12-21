using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.ManualBilling.Commands.CreateOnlinePaymentLink;
using Taboor_Application.Features.Billing.Payments.Commands.InitiateBillingPayment;
using Taboor_Application.Features.Billing.Payments.Commands.VerifyBillingPayment;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services.Billing.Paymob;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class BillingBatch03SelfAuditIntegrationTests : IAsyncLifetime
{
    private readonly SqlServerLocalDbFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Scenario01_And_12_PaymobProvider_PreservesOrderIdOnPostOrderTimeout_AndTreatsHttp408Or429AsUnknown()
    {
        var handler = new ScriptedHttpMessageHandler();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IHttpClientFactory>(new SingleHandlerHttpClientFactory(handler));
            });
        });

        using var scope = customFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var protector = scope.ServiceProvider.GetRequiredService<IBillingCredentialProtector>();

        var gw = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
        gw.SetEnabled(true, isDefault: true);
        gw.UpdateConfiguration(gw.DisplayNameEn, gw.DisplayNameAr, "1255704", "6052506", "1096362", null, "card");
        var cred = await db.PaymentGatewayCredentials
            .FirstOrDefaultAsync(c => c.PaymentGatewayId == gw.Id && c.Environment == BillingEnvironment.Test);
        if (cred is null)
        {
            cred = PaymentGatewayCredential.Create(gw.Id, BillingEnvironment.Test);
            db.PaymentGatewayCredentials.Add(cred);
        }
        cred.ApplySecretUpdates(protector.Protect("dummy_key"), "_key", false, null, null, false,
            protector.Protect("dummy_hmac"), "hmac", false, "test");
        await db.SaveChangesAsync();

        var provider = new PaymobPaymentGatewayProvider(
            scope.ServiceProvider.GetRequiredService<IHttpClientFactory>(),
            db,
            protector);

        // Scenario 12: auth OK -> order created (987654) -> payment_keys throws TaskCanceledException (timeout)
        handler.EnqueueJson(HttpStatusCode.OK, """{"token":"tok_abc"}""");
        handler.EnqueueJson(HttpStatusCode.OK, """{"id":987654}""");
        handler.EnqueueException(new TaskCanceledException("Simulated timeout after order creation"));

        var timeoutResult = await provider.CreateCheckoutAsync(new GatewayCheckoutRequest(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 250m, "EGP",
            BillingEnvironment.Test, "t@taboor.test", "Test Tenant"));

        Assert.False(timeoutResult.Succeeded);
        Assert.True(timeoutResult.IsOutcomeUnknown);
        Assert.Equal("987654", timeoutResult.ExternalOrderId);

        // HTTP 429 on order registration -> IsOutcomeUnknown = true
        handler.EnqueueJson(HttpStatusCode.OK, """{"token":"tok_abc"}""");
        handler.EnqueueJson(HttpStatusCode.TooManyRequests, """{"detail":"rate limited"}""");
        var rateLimitResult = await provider.CreateCheckoutAsync(new GatewayCheckoutRequest(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 250m, "EGP",
            BillingEnvironment.Test, "t@taboor.test", "Test Tenant"));
        Assert.False(rateLimitResult.Succeeded);
        Assert.True(rateLimitResult.IsOutcomeUnknown);

        // HTTP 408 on order registration -> IsOutcomeUnknown = true
        handler.EnqueueJson(HttpStatusCode.OK, """{"token":"tok_abc"}""");
        handler.EnqueueJson(HttpStatusCode.RequestTimeout, """{"detail":"timeout"}""");
        var http408Result = await provider.CreateCheckoutAsync(new GatewayCheckoutRequest(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 250m, "EGP",
            BillingEnvironment.Test, "t@taboor.test", "Test Tenant"));
        Assert.False(http408Result.Succeeded);
        Assert.True(http408Result.IsOutcomeUnknown);
    }

    [Fact]
    public async Task Scenario02_ProviderSucceeds_LocalDbPersistenceFails_LeavesDurablePaymentBlockingDuplicates()
    {
        var mockProvider = new ConfigurableGatewayProvider("auditgw02");
        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IPaymentGatewayProvider>(mockProvider);
            });
        });

        Guid invoiceId;
        using (var scope = customFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var gw = PaymentGateway.Create(
                "auditgw02", "Audit GW 02", "بوابة تدقيق 2", BillingEnvironment.Test,
                isEnabled: true, isDefault: false, supportsCheckout: true, supportsPaymentLinks: true);
            db.PaymentGateways.Add(gw);

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"AuditS2 {suffix}", $"as2-{suffix}", $"as2-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var d = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "S2 test", null, $"s2-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 350m, 0m)]));
            invoiceId = (await sender.Send(new IssueInvoiceCommand(d.Id, d.ConcurrencyStamp))).Id;

            // Install real SQL Server AFTER INSERT trigger to force DB failure in Phase 3 (link persistence)
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER TR_Test_FailOnlinePaymentLinkInsert
                ON OnlinePaymentLinks
                AFTER INSERT
                AS
                BEGIN
                    THROW 51099, 'Simulated Phase 3 OnlinePaymentLink DB failure', 1;
                END
                """);
        }

        try
        {
            using (var scope = customFactory.Services.CreateScope())
            {
                var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
                await Assert.ThrowsAsync<DbUpdateException>(() =>
                    sender.Send(new CreateOnlinePaymentLinkCommand(invoiceId, 24, "auditgw02", IdempotencyKey: "s2-key-1")));
            }

            // Fresh DI scope (simulates restart after Phase 3 DB failure)
            using (var verifyScope = customFactory.Services.CreateScope())
            {
                var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var payments = await db.BillingPayments.AsNoTracking().Where(p => p.InvoiceId == invoiceId).ToListAsync();
                Assert.Single(payments);
                Assert.Equal(PaymentStatus.Pending, payments[0].Status);
                Assert.Equal(0, await db.OnlinePaymentLinks.CountAsync(l => l.InvoiceId == invoiceId));
                Assert.Equal(1, mockProvider.CheckoutCalls);

                // Retry with same OR different key MUST be blocked without calling gateway again
                var sender = verifyScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
                await Assert.ThrowsAsync<AppException>(() =>
                    sender.Send(new CreateOnlinePaymentLinkCommand(invoiceId, 24, "auditgw02", IdempotencyKey: "s2-key-1")));
                await Assert.ThrowsAsync<AppException>(() =>
                    sender.Send(new CreateOnlinePaymentLinkCommand(invoiceId, 24, "auditgw02", IdempotencyKey: "s2-key-2")));
                Assert.Equal(1, mockProvider.CheckoutCalls);
            }
        }
        finally
        {
            using var cleanupScope = customFactory.Services.CreateScope();
            var db = cleanupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync("IF OBJECT_ID('TR_Test_FailOnlinePaymentLinkInsert', 'TR') IS NOT NULL DROP TRIGGER TR_Test_FailOnlinePaymentLinkInsert;");
        }
    }

    [Fact]
    public async Task Scenario07_09_10_11_EnvironmentIsolation_RestartUnknown_VerifyBinding_AndDuplicateChargeProtection()
    {
        var mockProvider = new ConfigurableGatewayProvider("auditgw03");
        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IPaymentGatewayProvider>(mockProvider);
            });
        });

        Guid tenantId;
        Guid invoiceId;
        Guid paymentId;
        Guid expiredLinkId;
        using (var scope = customFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var gw = PaymentGateway.Create(
                "auditgw03", "Audit GW 03", "بوابة تدقيق 3", BillingEnvironment.Test,
                isEnabled: true, isDefault: false, supportsCheckout: true, supportsPaymentLinks: true);
            gw.UpdateConfiguration(gw.DisplayNameEn, gw.DisplayNameAr, "1255704", "6052506", "1096362", null, "card");
            db.PaymentGateways.Add(gw);

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"AuditS7 {suffix}", $"as7-{suffix}", $"as7-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var d = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.AutomaticOnline, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "S7-11 test", null, $"s7-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 500m, 0m)]));
            invoiceId = (await sender.Send(new IssueInvoiceCommand(d.Id, d.ConcurrencyStamp))).Id;

            // Create a payment in Unknown status with persisted ExternalOrderId
            var payment = BillingPayment.CreatePending(
                tenant.Id, "auditgw03", BillingEnvironment.Test, BillingWorkflowType.OnlinePaymentLink,
                500m, "EGP", invoiceId: invoiceId, paymentGatewayId: gw.Id, idempotencyKey: "unk-s10");
            payment.SetExternalReferences(externalOrderId: "ORD-S10-1");
            payment.MarkUnknown();
            db.BillingPayments.Add(payment);

            // Scenario 9: stale active link (created with future expiry, then moved into past via SQL)
            var staleLink = OnlinePaymentLink.Create(
                tenant.Id, invoiceId, BillingEnvironment.Test, "EGP", 500m,
                $"tok-{suffix}", DateTime.UtcNow.AddHours(1),
                gatewayKey: "auditgw03", externalOrderId: "ORD-S10-1", relatedPaymentId: payment.Id);
            db.OnlinePaymentLinks.Add(staleLink);
            await db.SaveChangesAsync();

            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE OnlinePaymentLinks SET ExpiresAtUtc = {DateTime.UtcNow.AddMinutes(-5)} WHERE Id = {staleLink.Id}");

            paymentId = payment.Id;
            expiredLinkId = staleLink.Id;
        }

        // Scenario 10: After restart (fresh scope), Unknown payment blocks new initiation & link creation,
        // and stale link is auto-expired.
        using (var scope = customFactory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            await Assert.ThrowsAsync<AppException>(() =>
                sender.Send(new CreateOnlinePaymentLinkCommand(invoiceId, 24, "auditgw03", IdempotencyKey: "retry-after-unk")));
            await Assert.ThrowsAsync<AppException>(() =>
                sender.Send(new InitiateBillingPaymentCommand(invoiceId, "auditgw03", IdempotencyKey: "init-after-unk")));

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var linkDb = await db.OnlinePaymentLinks.AsNoTracking().FirstAsync(l => l.Id == expiredLinkId);
            Assert.Equal(OnlinePaymentLinkStatus.Expired, linkDb.Status);
        }

        // Scenario 7 + VerifyBinding: VerifyTransactionAsync returns mismatched Live env / IntegrationId / MerchantOrderId
        // -> must stay Unknown and throw Conflict without confirming!
        mockProvider.NextVerification = new GatewayTransactionVerification(
            PaymentAttemptStatus.Succeeded, 500m, "EGP", "TX-BAD-ENV", "ORD-S10-1",
            VerifiedMerchantOrderId: paymentId.ToString("N"),
            VerifiedEnvironment: BillingEnvironment.Live,
            VerifiedIntegrationId: "6052506");

        using (var scope = customFactory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            await Assert.ThrowsAsync<AppException>(() => sender.Send(new VerifyBillingPaymentCommand(paymentId)));

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(PaymentStatus.Unknown, (await db.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == paymentId)).Status);
            Assert.Equal(0, await db.BillingReceipts.CountAsync(r => r.PaymentId == paymentId));
        }

        // Verify with matching Test binding -> confirms cleanly
        mockProvider.NextVerification = new GatewayTransactionVerification(
            PaymentAttemptStatus.Succeeded, 500m, "EGP", "TX-OK-S10", "ORD-S10-1",
            VerifiedMerchantOrderId: paymentId.ToString("N"),
            VerifiedEnvironment: BillingEnvironment.Test,
            VerifiedIntegrationId: "6052506");

        using (var scope = customFactory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var detail = await sender.Send(new VerifyBillingPaymentCommand(paymentId));
            Assert.Equal(PaymentStatus.Succeeded, detail.Status);

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(1, await db.BillingReceipts.CountAsync(r => r.PaymentId == paymentId));
        }

        // Scenario 11: Submitting confirmation again with SAME ExternalPaymentId is idempotent;
        // submitting with DIFFERENT ExternalPaymentId (duplicate charge anomaly) throws Conflict!
        using (var scope = customFactory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            var replaySame = await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                paymentId, "TX-OK-S10", "ORD-S10-1", 500m, "EGP", DateTime.UtcNow));
            Assert.True(replaySame.AlreadyConfirmed);

            await Assert.ThrowsAsync<AppException>(() => processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                paymentId, "TX-DOUBLE-CHARGE-999", "ORD-S10-1", 500m, "EGP", DateTime.UtcNow)));

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(1, await db.BillingReceipts.CountAsync(r => r.PaymentId == paymentId));
            var inv = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invoiceId);
            Assert.Equal(500m, inv.AmountPaid);
            Assert.Equal(0m, inv.OutstandingBalance);
        }
    }

    [Fact]
    public async Task SelfAudit_Phase3_WhenConcurrentWebhookConfirmsDuringGatewayTimeout_DoesNotThrowOrDowngrade()
    {
        var mockProvider = new ConfigurableGatewayProvider("auditgw04");
        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IPaymentGatewayProvider>(mockProvider);
            });
        });

        Guid invoiceId;
        using (var scope = customFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var gw = PaymentGateway.Create(
                "auditgw04", "Audit GW 04", "بوابة تدقيق 4", BillingEnvironment.Test,
                isEnabled: true, isDefault: false, supportsCheckout: true, supportsPaymentLinks: true);
            db.PaymentGateways.Add(gw);

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"AuditRace {suffix}", $"ar-{suffix}", $"ar-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var d = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.AutomaticOnline, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "Race test", null, $"ar-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 200m, 0m)]));
            invoiceId = (await sender.Send(new IssueInvoiceCommand(d.Id, d.ConcurrencyStamp))).Id;
        }

        // Simulate webhook confirming the payment DURING provider.CreateCheckoutAsync before timeout returns
        mockProvider.OnCreateCheckout = async (req, _) =>
        {
            using var hookScope = customFactory.Services.CreateScope();
            var processor = hookScope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                req.PaymentId, "TX-FAST-WEBHOOK", "ORD-FAST-1", req.Amount, req.Currency, DateTime.UtcNow, Source: "FastWebhook"));

            return new GatewayCheckoutResult(false, "ORD-FAST-1", null, null, "TIMEOUT", "Timed out after webhook.", IsOutcomeUnknown: true);
        };

        using (var scope = customFactory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var res = await sender.Send(new InitiateBillingPaymentCommand(invoiceId, "auditgw04", IdempotencyKey: "race-init-1"));
            Assert.Equal(PaymentStatus.Succeeded, res.Status);
            Assert.Null(res.RedirectUrl);

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var p = await db.BillingPayments.AsNoTracking().FirstAsync(x => x.Id == res.PaymentId);
            Assert.Equal(PaymentStatus.Succeeded, p.Status);
        }
    }

    private sealed class ConfigurableGatewayProvider(string key) : IPaymentGatewayProvider
    {
        public string ProviderKey => key;
        public PaymentGatewayCapabilities Capabilities => new(true, true, true, false, false, false, false);
        public int CheckoutCalls { get; private set; }
        public GatewayTransactionVerification? NextVerification { get; set; }
        public Func<GatewayCheckoutRequest, CancellationToken, Task<GatewayCheckoutResult>>? OnCreateCheckout { get; set; }

        public Task<GatewayCheckoutResult> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken ct = default)
        {
            CheckoutCalls++;
            if (OnCreateCheckout is not null)
                return OnCreateCheckout(request, ct);

            return Task.FromResult(new GatewayCheckoutResult(
                true, $"ORD-{CheckoutCalls}", $"TOK-{CheckoutCalls}", $"https://accept.paymob.com/test/TOK-{CheckoutCalls}"));
        }

        public Task<GatewayTransactionVerification> VerifyTransactionAsync(string externalTransactionId, BillingEnvironment environment, CancellationToken ct = default)
            => Task.FromResult(NextVerification ?? throw new InvalidOperationException("NextVerification not configured."));
    }

    private sealed class SingleHandlerHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://accept.paymob.com/api/")
        };
    }

    private sealed class ScriptedHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<Func<Task<HttpResponseMessage>>> _responses = new();

        public void EnqueueJson(HttpStatusCode statusCode, string json)
        {
            _responses.Enqueue(() => Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            }));
        }

        public void EnqueueException(Exception ex)
        {
            _responses.Enqueue(() => Task.FromException<HttpResponseMessage>(ex));
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_responses.Count == 0)
                throw new InvalidOperationException($"No scripted HTTP response left for {request.Method} {request.RequestUri}");
            return _responses.Dequeue()();
        }
    }
}
