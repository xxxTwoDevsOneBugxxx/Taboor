using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.ManualBilling.Commands.CreateOnlinePaymentLink;
using Taboor_Application.Features.Billing.Payments.Commands.InitiateBillingPayment;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services.Billing.Paymob;
using Xunit;

namespace Taboor.Tests;

public class BillingPaymobUnitTests
{
    [Fact]
    public void PaymobHmacVerifier_VerifiesValidSignature_AndRejectsTamperedFields()
    {
        const string secret = "test_hmac_secret_12345";
        var payloadJson = """
        {
          "type": "TRANSACTION",
          "obj": {
            "id": 998877,
            "pending": false,
            "amount_cents": 50000,
            "success": true,
            "is_auth": false,
            "is_capture": false,
            "is_standalone_payment": true,
            "is_voided": false,
            "is_refunded": false,
            "is_3d_secure": true,
            "integration_id": 6052506,
            "has_parent_transaction": false,
            "order": { "id": 554433 },
            "created_at": "2026-12-17T10:00:00.000000",
            "currency": "EGP",
            "error_occured": false,
            "owner": 1255704,
            "source_data": { "pan": "2346", "sub_type": "MasterCard", "type": "card" }
          }
        }
        """;

        using var doc = JsonDocument.Parse(payloadJson);
        var obj = doc.RootElement.GetProperty("obj");
        var concatenated = PaymobHmacVerifier.BuildTransactionConcatenatedString(obj);
        var expectedHmac = Convert.ToHexStringLower(
            HMACSHA512.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(concatenated)));

        Assert.True(PaymobHmacVerifier.VerifyTransactionCallback(obj, expectedHmac, secret));
        Assert.True(PaymobHmacVerifier.VerifyTransactionCallback(obj, expectedHmac.ToUpperInvariant(), secret));
        Assert.False(PaymobHmacVerifier.VerifyTransactionCallback(obj, "deadbeef", secret));
        Assert.False(PaymobHmacVerifier.VerifyTransactionCallback(obj, expectedHmac, "wrong_secret"));
    }
}

public class BillingPaymobIntegrationTests : IAsyncLifetime
{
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

            var roleName = $"PaymobRole-{Guid.NewGuid():N}"[..24];
            var role = new ApplicationRole { Name = roleName, Description = "Paymob test role" };
            await roleManager.CreateAsync(role);

            foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Paymob Test Admin",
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
    public async Task PaymobWebhook_VerifiesHmac_ConfirmsPaymentIdempotently_AndRejectsInvalidSignature()
    {
        const string hmacSecret = "sandbox_hmac_secret_test_only";
        Guid paymentId;
        Guid invoiceId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<IBillingCredentialProtector>();

            // Ensure Paymob Test gateway has an encrypted HMAC secret
            var gateway = await db.PaymentGateways.FirstOrDefaultAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
            if (gateway is null)
            {
                gateway = PaymentGateway.Create("paymob", "Paymob (Test Mode)", "باي موب", BillingEnvironment.Test,
                    isEnabled: true, isDefault: true, supportsCheckout: true, supportsPaymentLinks: true,
                    supportsWebhooks: true, supportsTokenization: false, supportsSavedCardCharge: false,
                    supportsRefunds: false, supportsReconciliation: true);
                db.PaymentGateways.Add(gateway);
                await db.SaveChangesAsync();
            }

            var cred = await db.PaymentGatewayCredentials
                .FirstOrDefaultAsync(c => c.PaymentGatewayId == gateway.Id && c.Environment == BillingEnvironment.Test);
            if (cred is null)
            {
                cred = PaymentGatewayCredential.Create(gateway.Id, BillingEnvironment.Test);
                db.PaymentGatewayCredentials.Add(cred);
            }
            cred.ApplySecretUpdates(
                encryptedApiKey: null, apiKeyLastFour: null, clearApiKey: false,
                encryptedSecretKey: null, secretKeyLastFour: null, clearSecretKey: false,
                encryptedHmacSecret: protector.Protect(hmacSecret), hmacSecretLastFour: "only", clearHmacSecret: false,
                updatedByUserId: "test-setup");

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"PaymobClinic {suffix}", $"pmclinic-{suffix}", $"pm-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                TenantId: tenant.Id,
                TenantSubscriptionId: null,
                WorkflowType: BillingWorkflowType.AutomaticOnline,
                Purpose: InvoicePurpose.ManualBilling,
                Currency: "EGP",
                BillingPeriodStartUtc: null,
                BillingPeriodEndUtc: null,
                DueAtUtc: DateTime.UtcNow.AddDays(7),
                Notes: "Paymob webhook test",
                InternalNotes: null,
                IdempotencyKey: $"pminv-{suffix}",
                LineItems: [new DraftInvoiceLineItemInput("Pro Plan", "الباقة الاحترافية", 1, 500m, 0m)]));

            var issued = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));
            invoiceId = issued.Id;

            var payment = BillingPayment.CreatePending(
                tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.AutomaticOnline,
                500m, "EGP", invoiceId: invoiceId, paymentGatewayId: gateway.Id);
            payment.SetExternalReferences(externalOrderId: "554433");
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();
            paymentId = payment.Id;
        }

        var payloadJson = $$"""
        {
          "type": "TRANSACTION",
          "obj": {
            "id": 998877,
            "pending": false,
            "amount_cents": 50000,
            "success": true,
            "is_auth": false,
            "is_capture": false,
            "is_standalone_payment": true,
            "is_voided": false,
            "is_refunded": false,
            "is_3d_secure": true,
            "is_live": false,
            "integration_id": 6052506,
            "has_parent_transaction": false,
            "order": { "id": 554433, "merchant_order_id": "{{paymentId:N}}" },
            "created_at": "2026-12-17T10:00:00.000000",
            "currency": "EGP",
            "error_occured": false,
            "owner": 1255704,
            "source_data": { "pan": "2346", "sub_type": "MasterCard", "type": "card" }
          }
        }
        """;

        using var doc = JsonDocument.Parse(payloadJson);
        var concatenated = PaymobHmacVerifier.BuildTransactionConcatenatedString(doc.RootElement.GetProperty("obj"));
        var validHmac = Convert.ToHexStringLower(
            HMACSHA512.HashData(Encoding.UTF8.GetBytes(hmacSecret), Encoding.UTF8.GetBytes(concatenated)));

        var anonClient = _factory.CreateClient();

        // 1. Invalid HMAC -> 401 Unauthorized
        var badResp = await anonClient.PostAsync(
            "/api/webhooks/paymob?hmac=invalid_signature",
            new StringContent(payloadJson, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Unauthorized, badResp.StatusCode);

        // 2. Valid HMAC -> 200 OK & payment confirmed
        var okResp = await anonClient.PostAsync(
            $"/api/webhooks/paymob?hmac={validHmac}",
            new StringContent(payloadJson, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);

        // 3. Duplicate webhook -> 200 OK idempotent duplicate
        var dupResp = await anonClient.PostAsync(
            $"/api/webhooks/paymob?hmac={validHmac}",
            new StringContent(payloadJson, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, dupResp.StatusCode);
        var dupJson = await dupResp.Content.ReadAsStringAsync();
        Assert.Contains("DuplicateIgnored", dupJson);

        // 4. Verify safe read-only result endpoint
        var adminClient = await CreateClientWithPermissionsAsync("paymob-admin@taboor.test", Permissions.Billing.View);
        var resultResp = await adminClient.GetAsync($"/api/platform/billing/payments/result?paymentId={paymentId}");
        Assert.Equal(HttpStatusCode.OK, resultResp.StatusCode);
        var resultText = await resultResp.Content.ReadAsStringAsync();
        Assert.Contains("Succeeded", resultText);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var receipts = await verifyDb.BillingReceipts.AsNoTracking().Where(r => r.PaymentId == paymentId).ToListAsync();
        Assert.Single(receipts);
    }

    [Fact]
    public async Task C2_And_H3_PaymentLinkPersistsPaymentBeforeCheckout_AndTimeoutMarksUnknownBlockingDuplicates()
    {
        var mockProvider = new FakeLinkCheckoutGatewayProvider();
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
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"LinkClinic {suffix}", $"link-{suffix}", $"link-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);

            var gw = PaymentGateway.Create(
                "mocklinkgw", "Mock Link GW", "بوابة روابط", BillingEnvironment.Test,
                isEnabled: true, isDefault: false, supportsCheckout: true, supportsPaymentLinks: true);
            db.PaymentGateways.Add(gw);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "Link test", null, $"lnk-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 250m, 0m)]));
            var issued = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));
            invoiceId = issued.Id;
        }

        using (var scope = customFactory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var linkDto = await sender.Send(new CreateOnlinePaymentLinkCommand(invoiceId, 48, "mocklinkgw"));
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var linkEntity = await db.OnlinePaymentLinks.AsNoTracking().FirstAsync(l => l.Id == linkDto.Id);
            Assert.NotNull(linkEntity.RelatedPaymentId);
            Assert.Equal(linkEntity.RelatedPaymentId, mockProvider.LastPaymentIdSeen);
            Assert.Equal("ORD-LINK-1", linkDto.ExternalOrderId);

            var persistedPayment = await db.BillingPayments
                .Include(p => p.Attempts)
                .FirstAsync(p => p.Id == linkEntity.RelatedPaymentId!.Value);
            Assert.Equal(PaymentStatus.Pending, persistedPayment.Status);
            Assert.Contains(persistedPayment.Attempts, a => a.Status == PaymentAttemptStatus.Initiated);
            Assert.Contains(persistedPayment.Attempts, a => a.Status == PaymentAttemptStatus.Pending);
        }

        // H3: Gateway throws HttpRequestException -> payment marked Unknown, subsequent initiation blocked
        mockProvider.ThrowOnNextCall = true;
        using (var scope = customFactory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var initResult = await sender.Send(new InitiateBillingPaymentCommand(invoiceId, "mocklinkgw"));
            Assert.Equal(PaymentStatus.Unknown, initResult.Status);

            await Assert.ThrowsAsync<AppException>(() =>
                sender.Send(new InitiateBillingPaymentCommand(invoiceId, "mocklinkgw")));
        }
    }

    [Fact]
    public async Task H2_PaymobWebhook_RejectsMismatchedAmountOrIntegrationId_WithoutConfirmingPayment()
    {
        const string hmacSecret = "test_hmac_secret_1234567890";
        Guid paymentId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<IBillingCredentialProtector>();

            var gateway = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
            gateway.SetEnabled(true, isDefault: true);
            gateway.UpdateConfiguration(
                gateway.DisplayNameEn, gateway.DisplayNameAr,
                merchantId: "999", integrationId: "6052506", iframeId: "1096362",
                publicKey: null, supportedPaymentMethodsCsv: "card");

            var cred = await db.PaymentGatewayCredentials
                .FirstOrDefaultAsync(c => c.PaymentGatewayId == gateway.Id && c.Environment == BillingEnvironment.Test);
            if (cred is null)
            {
                cred = PaymentGatewayCredential.Create(gateway.Id, BillingEnvironment.Test);
                db.PaymentGatewayCredentials.Add(cred);
            }
            cred.ApplySecretUpdates(
                encryptedApiKey: protector.Protect("test_api_key"), apiKeyLastFour: "_key", clearApiKey: false,
                encryptedSecretKey: null, secretKeyLastFour: null, clearSecretKey: false,
                encryptedHmacSecret: protector.Protect(hmacSecret), hmacSecretLastFour: "7890", clearHmacSecret: false,
                updatedByUserId: "test-setup");

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"H2Clinic {suffix}", $"h2-{suffix}", $"h2-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.AutomaticOnline, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "H2 test", null, $"h2inv-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 500m, 0m)]));
            var issued = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

            var payment = BillingPayment.CreatePending(
                tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.AutomaticOnline,
                500m, "EGP", invoiceId: issued.Id, paymentGatewayId: gateway.Id);
            payment.SetExternalReferences(externalOrderId: "778899");
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();
            paymentId = payment.Id;
        }

        // Amount mismatch (100.00 instead of 500.00) with valid HMAC
        var mismatchPayload = $$"""
        {
          "type": "TRANSACTION",
          "obj": {
            "id": 445566,
            "pending": false,
            "amount_cents": 10000,
            "success": true,
            "is_auth": false,
            "is_capture": false,
            "is_standalone_payment": true,
            "is_voided": false,
            "is_refunded": false,
            "is_3d_secure": true,
            "is_live": false,
            "integration_id": 6052506,
            "has_parent_transaction": false,
            "order": { "id": 778899, "merchant_order_id": "{{paymentId:N}}" },
            "created_at": "2026-12-17T10:00:00.000000",
            "currency": "EGP",
            "error_occured": false,
            "owner": 1255704,
            "source_data": { "pan": "2346", "sub_type": "MasterCard", "type": "card" }
          }
        }
        """;

        using var doc = JsonDocument.Parse(mismatchPayload);
        var concatenated = PaymobHmacVerifier.BuildTransactionConcatenatedString(doc.RootElement.GetProperty("obj"));
        var validHmac = Convert.ToHexStringLower(
            HMACSHA512.HashData(Encoding.UTF8.GetBytes(hmacSecret), Encoding.UTF8.GetBytes(concatenated)));

        var anonClient = _factory.CreateClient();
        var mismatchResp = await anonClient.PostAsync(
            $"/api/webhooks/paymob?hmac={validHmac}",
            new StringContent(mismatchPayload, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Conflict, mismatchResp.StatusCode);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var payDb = await verifyDb.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == paymentId);
        Assert.Equal(PaymentStatus.Pending, payDb.Status);
    }

    private sealed class FakeLinkCheckoutGatewayProvider : IPaymentGatewayProvider
    {
        public string ProviderKey => "mocklinkgw";
        public PaymentGatewayCapabilities Capabilities => new(true, true, true, false, false, false, false);
        public Guid? LastPaymentIdSeen { get; private set; }
        public bool ThrowOnNextCall { get; set; }

        public Task<GatewayCheckoutResult> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken ct = default)
        {
            if (ThrowOnNextCall)
            {
                ThrowOnNextCall = false;
                throw new HttpRequestException("Simulated Paymob timeout");
            }
            LastPaymentIdSeen = request.PaymentId;
            return Task.FromResult(new GatewayCheckoutResult(true, "ORD-LINK-1", "TOK-1", "https://accept.paymob.com/test/TOK-1"));
        }

        public Task<GatewayTransactionVerification> VerifyTransactionAsync(string externalTransactionId, BillingEnvironment environment, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
