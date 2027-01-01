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
using Taboor_Application.Features.Billing.ManualBilling.DTOs;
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

[Collection("SqlServerLocalDb")]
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
            gateway.UpdateConfiguration(
                gateway.DisplayNameEn, gateway.DisplayNameAr,
                merchantId: gateway.MerchantId ?? "1255704",
                integrationId: "6052506",
                iframeId: gateway.IframeId ?? "1096362",
                publicKey: gateway.PublicKey,
                supportedPaymentMethodsCsv: gateway.SupportedPaymentMethodsCsv ?? "card");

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
        Guid invoice2Id;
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

            var draft2 = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.AutomaticOnline, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "Timeout test", null, $"lnk2-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 250m, 0m)]));
            var issued2 = await sender.Send(new IssueInvoiceCommand(draft2.Id, draft2.ConcurrencyStamp));
            invoice2Id = issued2.Id;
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
            var initResult = await sender.Send(new InitiateBillingPaymentCommand(invoice2Id, "mocklinkgw"));
            Assert.Equal(PaymentStatus.Unknown, initResult.Status);

            await Assert.ThrowsAsync<AppException>(() =>
                sender.Send(new InitiateBillingPaymentCommand(invoice2Id, "mocklinkgw")));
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

    [Fact]
    public async Task Batch03_C2_PaymentLink_Idempotency_FingerprintMismatch_DefaultGateway_AndDuplicateGuards()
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
            var existingDefaults = await db.PaymentGateways
                .Where(g => g.Environment == BillingEnvironment.Test && g.IsDefault)
                .ToListAsync();
            foreach (var d in existingDefaults) d.SetEnabled(d.IsEnabled, isDefault: false);

            var gw = PaymentGateway.Create(
                "mocklinkgw", "Mock Link Default", "بوابة افتراضية", BillingEnvironment.Test,
                isEnabled: true, isDefault: true, supportsCheckout: true, supportsPaymentLinks: true);
            db.PaymentGateways.Add(gw);

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"C2Idem {suffix}", $"c2i-{suffix}", $"c2i-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "C2 Idem test", null, $"c2inv-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 300m, 0m)]));
            var issued = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));
            invoiceId = issued.Id;
        }

        // 1. Default gateway resolved when GatewayKey is null -> RelatedPaymentId MUST be populated (no orphan link)
        OnlinePaymentLinkDto firstLink;
        using (var scope = customFactory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            firstLink = await sender.Send(new CreateOnlinePaymentLinkCommand(
                invoiceId, ExpiresInHours: 24, GatewayKey: null, ReturnUrl: "https://taboor.test/return", IdempotencyKey: "link-idem-1"));
            Assert.NotNull(firstLink.RelatedPaymentId);
            Assert.Equal("mocklinkgw", firstLink.GatewayKey);
            Assert.Equal(1, mockProvider.CallCount);
        }

        // 2. Same idempotency key + same params -> returns exact same link, no second gateway call
        using (var scope = customFactory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var replay = await sender.Send(new CreateOnlinePaymentLinkCommand(
                invoiceId, ExpiresInHours: 24, GatewayKey: null, ReturnUrl: "https://taboor.test/return", IdempotencyKey: "link-idem-1"));
            Assert.Equal(firstLink.Id, replay.Id);
            Assert.Equal(firstLink.RelatedPaymentId, replay.RelatedPaymentId);
            Assert.Equal(1, mockProvider.CallCount);
        }

        // 3. Same idempotency key + different params -> Conflict
        using (var scope = customFactory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            await Assert.ThrowsAsync<AppException>(() =>
                sender.Send(new CreateOnlinePaymentLinkCommand(
                    invoiceId, ExpiresInHours: 48, GatewayKey: null, ReturnUrl: "https://taboor.test/return", IdempotencyKey: "link-idem-1")));
        }

        // 4. Different idempotency key while active link exists -> Conflict
        using (var scope = customFactory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            await Assert.ThrowsAsync<AppException>(() =>
                sender.Send(new CreateOnlinePaymentLinkCommand(
                    invoiceId, ExpiresInHours: 24, GatewayKey: "mocklinkgw", IdempotencyKey: "link-idem-2")));
        }

        // 5. InitiateBillingPayment blocked while active payment link exists -> Conflict
        using (var scope = customFactory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            await Assert.ThrowsAsync<AppException>(() =>
                sender.Send(new InitiateBillingPaymentCommand(invoiceId, "mocklinkgw", IdempotencyKey: "chk-1")));
        }

        // 6. Confirming the payment marks the OnlinePaymentLink as Used and blocks conflicting external order ID
        using (var scope = customFactory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await Assert.ThrowsAsync<AppException>(() =>
                processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                    PaymentId: firstLink.RelatedPaymentId!.Value,
                    ExternalPaymentId: "TX-WRONG",
                    ExternalOrderId: "ORD-WRONG-999",
                    VerifiedAmount: 300m,
                    VerifiedCurrency: "EGP",
                    PaidAtUtc: DateTime.UtcNow)));

            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                PaymentId: firstLink.RelatedPaymentId!.Value,
                ExternalPaymentId: "TX-OK-1",
                ExternalOrderId: firstLink.ExternalOrderId,
                VerifiedAmount: 300m,
                VerifiedCurrency: "EGP",
                PaidAtUtc: DateTime.UtcNow));

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var linkDb = await db.OnlinePaymentLinks.AsNoTracking().FirstAsync(l => l.Id == firstLink.Id);
            Assert.Equal(OnlinePaymentLinkStatus.Used, linkDb.Status);
            Assert.NotNull(linkDb.UsedAtUtc);
            Assert.Equal(firstLink.RelatedPaymentId, linkDb.RelatedPaymentId);
        }
    }

    [Fact]
    public async Task Batch03_C2_And_H3_ConcurrentPaymentLinks_AndPartialUnknownOutcomePreservesOrderId()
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
        Guid invoice2Id;
        using (var scope = customFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var gw = PaymentGateway.Create(
                "mocklinkgw", "Mock Link GW", "بوابة روابط", BillingEnvironment.Test,
                isEnabled: true, isDefault: false, supportsCheckout: true, supportsPaymentLinks: true);
            db.PaymentGateways.Add(gw);

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"ConcLink {suffix}", $"cl-{suffix}", $"cl-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var d1 = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "Concurrent link test", null, $"cl1-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 400m, 0m)]));
            invoiceId = (await sender.Send(new IssueInvoiceCommand(d1.Id, d1.ConcurrencyStamp))).Id;

            var d2 = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "Unknown order test", null, $"cl2-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 400m, 0m)]));
            invoice2Id = (await sender.Send(new IssueInvoiceCommand(d2.Id, d2.ConcurrencyStamp))).Id;
        }

        // 1. Two concurrent link creations with distinct keys -> exactly 1 succeeds, 1 conflicts
        async Task<bool> TryCreateAsync(string key)
        {
            using var scope = customFactory.Services.CreateScope();
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            try
            {
                await sender.Send(new CreateOnlinePaymentLinkCommand(invoiceId, 24, "mocklinkgw", IdempotencyKey: key));
                return true;
            }
            catch (AppException ex) when (ex.ErrorType == ErrorType.Conflict)
            {
                return false;
            }
        }

        var results = await Task.WhenAll(TryCreateAsync("race-key-a"), TryCreateAsync("race-key-b"));
        Assert.Equal(1, results.Count(r => r));
        Assert.Equal(1, results.Count(r => !r));

        using (var verifyScope = customFactory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(1, await db.BillingPayments.CountAsync(p => p.InvoiceId == invoiceId));
            Assert.Equal(1, await db.OnlinePaymentLinks.CountAsync(l => l.InvoiceId == invoiceId));
        }

        // 2. Partial timeout returning ExternalOrderId + IsOutcomeUnknown=true preserves ExternalOrderId & logs Unknown
        mockProvider.NextResultOverride = new GatewayCheckoutResult(
            Succeeded: false,
            ExternalOrderId: "ORD-PARTIAL-99",
            ExternalSessionId: null,
            RedirectUrl: null,
            FailureCode: "PAYMENT_KEY_TIMEOUT",
            FailureMessageSafe: "Timed out after order creation.",
            IsOutcomeUnknown: true);

        using (var scope = customFactory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            await Assert.ThrowsAsync<AppException>(() =>
                sender.Send(new CreateOnlinePaymentLinkCommand(invoice2Id, 24, "mocklinkgw", IdempotencyKey: "unk-link-1")));

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var unkPayment = await db.BillingPayments.Include(p => p.Attempts).FirstAsync(p => p.InvoiceId == invoice2Id);
            Assert.Equal(PaymentStatus.Unknown, unkPayment.Status);
            Assert.Equal("ORD-PARTIAL-99", unkPayment.ExternalOrderId);
            Assert.Contains(unkPayment.Attempts, a => a.Status == PaymentAttemptStatus.Unknown && a.ExternalAttemptId == "ORD-PARTIAL-99");

            // Retry must be blocked
            await Assert.ThrowsAsync<AppException>(() =>
                sender.Send(new CreateOnlinePaymentLinkCommand(invoice2Id, 24, "mocklinkgw", IdempotencyKey: "unk-link-2")));
        }
    }

    [Fact]
    public async Task Batch03_H2_PaymobWebhook_ConcurrentDuplicates_OutOfOrder_AndStrictBinding()
    {
        const string hmacSecret = "strict_h2_hmac_secret_987654";
        Guid paymentId;
        Guid noOrderPaymentId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<IBillingCredentialProtector>();

            var gateway = await db.PaymentGateways.FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
            gateway.SetEnabled(true, isDefault: true);
            gateway.UpdateConfiguration(
                gateway.DisplayNameEn, gateway.DisplayNameAr,
                merchantId: "1255704", integrationId: "6052506", iframeId: "1096362",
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
                encryptedHmacSecret: protector.Protect(hmacSecret), hmacSecretLastFour: "7654", clearHmacSecret: false,
                updatedByUserId: "test-setup");

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"H2Strict {suffix}", $"h2s-{suffix}", $"h2s-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var d1 = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.AutomaticOnline, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "H2 strict test", null, $"h2s1-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 600m, 0m)]));
            var i1 = await sender.Send(new IssueInvoiceCommand(d1.Id, d1.ConcurrencyStamp));

            var p1 = BillingPayment.CreatePending(
                tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.AutomaticOnline,
                600m, "EGP", invoiceId: i1.Id, paymentGatewayId: gateway.Id);
            p1.SetExternalReferences(externalOrderId: "909090");
            db.BillingPayments.Add(p1);

            var p2 = BillingPayment.CreatePending(
                tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.AutomaticOnline,
                600m, "EGP", invoiceId: i1.Id, paymentGatewayId: gateway.Id);
            db.BillingPayments.Add(p2);

            await db.SaveChangesAsync();
            paymentId = p1.Id;
            noOrderPaymentId = p2.Id;
        }

        string SignPayload(string json)
        {
            using var d = JsonDocument.Parse(json);
            var concat = PaymobHmacVerifier.BuildTransactionConcatenatedString(d.RootElement.GetProperty("obj"));
            return Convert.ToHexStringLower(
                HMACSHA512.HashData(Encoding.UTF8.GetBytes(hmacSecret), Encoding.UTF8.GetBytes(concat)));
        }

        var anonClient = _factory.CreateClient();

        // 1. Mismatched merchant_order_id (points to p2 while order.id belongs to p1) -> 409 Conflict
        var mismatchMoJson = $$"""
        {
          "type": "TRANSACTION",
          "obj": {
            "id": 700001, "pending": false, "amount_cents": 60000, "success": true,
            "is_auth": false, "is_capture": false, "is_standalone_payment": true,
            "is_voided": false, "is_refunded": false, "is_3d_secure": true, "is_live": false,
            "integration_id": 6052506, "has_parent_transaction": false,
            "order": { "id": 909090, "merchant_order_id": "{{noOrderPaymentId:N}}" },
            "created_at": "2026-12-28T10:00:00.000000", "currency": "EGP", "error_occured": false,
            "owner": 1255704, "source_data": { "pan": "2346", "sub_type": "MasterCard", "type": "card" }
          }
        }
        """;
        var mismatchMoResp = await anonClient.PostAsync(
            $"/api/webhooks/paymob?hmac={SignPayload(mismatchMoJson)}",
            new StringContent(mismatchMoJson, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Conflict, mismatchMoResp.StatusCode);

        // 2. Concurrent duplicate success webhooks -> no HTTP 500, single receipt
        var okJson = $$"""
        {
          "type": "TRANSACTION",
          "obj": {
            "id": 700002, "pending": false, "amount_cents": 60000, "success": true,
            "is_auth": false, "is_capture": false, "is_standalone_payment": true,
            "is_voided": false, "is_refunded": false, "is_3d_secure": true, "is_live": false,
            "integration_id": 6052506, "has_parent_transaction": false,
            "order": { "id": 909090, "merchant_order_id": "{{paymentId:N}}" },
            "created_at": "2026-12-28T10:00:00.000000", "currency": "EGP", "error_occured": false,
            "owner": 1255704, "source_data": { "pan": "2346", "sub_type": "MasterCard", "type": "card" }
          }
        }
        """;
        var okHmac = SignPayload(okJson);
        var dupTasks = await Task.WhenAll(
            anonClient.PostAsync($"/api/webhooks/paymob?hmac={okHmac}", new StringContent(okJson, Encoding.UTF8, "application/json")),
            anonClient.PostAsync($"/api/webhooks/paymob?hmac={okHmac}", new StringContent(okJson, Encoding.UTF8, "application/json")));
        Assert.All(dupTasks, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        // 3. Out-of-order Failed webhook after Succeeded -> payment remains Succeeded
        var lateFailJson = $$"""
        {
          "type": "TRANSACTION",
          "obj": {
            "id": 700002, "pending": false, "amount_cents": 60000, "success": false,
            "is_auth": false, "is_capture": false, "is_standalone_payment": true,
            "is_voided": false, "is_refunded": false, "is_3d_secure": true, "is_live": false,
            "integration_id": 6052506, "has_parent_transaction": false,
            "order": { "id": 909090, "merchant_order_id": "{{paymentId:N}}" },
            "created_at": "2026-12-28T09:59:00.000000", "currency": "EGP", "error_occured": true,
            "owner": 1255704, "source_data": { "pan": "2346", "sub_type": "MasterCard", "type": "card" }
          }
        }
        """;
        var lateFailResp = await anonClient.PostAsync(
            $"/api/webhooks/paymob?hmac={SignPayload(lateFailJson)}",
            new StringContent(lateFailJson, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, lateFailResp.StatusCode);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var p1Final = await verifyDb.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == paymentId);
        Assert.Equal(PaymentStatus.Succeeded, p1Final.Status);
        Assert.Equal(1, await verifyDb.BillingReceipts.CountAsync(r => r.PaymentId == paymentId));
    }

    private sealed class FakeLinkCheckoutGatewayProvider : IPaymentGatewayProvider
    {
        public string ProviderKey => "mocklinkgw";
        public PaymentGatewayCapabilities Capabilities => new(true, true, true, false, false, false, false);
        public Guid? LastPaymentIdSeen { get; private set; }
        public int CallCount { get; private set; }
        public bool ThrowOnNextCall { get; set; }
        public GatewayCheckoutResult? NextResultOverride { get; set; }

        public Task<GatewayCheckoutResult> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken ct = default)
        {
            CallCount++;
            if (NextResultOverride is not null)
            {
                var overrideResult = NextResultOverride;
                NextResultOverride = null;
                return Task.FromResult(overrideResult);
            }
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
