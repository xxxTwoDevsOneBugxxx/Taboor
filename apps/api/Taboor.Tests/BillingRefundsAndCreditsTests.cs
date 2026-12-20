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
using Taboor_Application.Features.Billing.Credits.Commands.AdjustAccountCredit;
using Taboor_Application.Features.Billing.Credits.Commands.ApplyAccountCreditsToInvoice;
using Taboor_Application.Features.Billing.Credits.Commands.AutoApplyAccountCreditsToInvoice;
using Taboor_Application.Features.Billing.Credits.DTOs;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.Refunds.Commands.ConfirmRefund;
using Taboor_Application.Features.Billing.Refunds.Commands.ExecuteRefund;
using Taboor_Application.Features.Billing.Refunds.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor_Application.Features.Billing.Common;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class BillingRefundsAndCreditsIntegrationTests : IAsyncLifetime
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

            var roleName = $"RefCredRole-{Guid.NewGuid():N}"[..24];
            var role = new ApplicationRole { Name = roleName, Description = "Refunds & credits test role" };
            await roleManager.CreateAsync(role);

            foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Refunds Admin",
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
    public async Task S01_MED_002_Refund_EnforcesAllocationProvenance_AggregateLimit_AndPd03EntitlementTermination()
    {
        Guid tenantId;
        Guid subId;
        Guid invAId;
        Guid invBId;
        Guid paymentId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"RefClinic {suffix}", $"ref-{suffix}", $"ref-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
            var plan = Plan.Create($"RefPlan {suffix}", "Plan", limits, isActive: true);
            db.Tenants.Add(tenant);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var sub = TenantSubscription.CreateActive(
                tenant.Id, plan.Id, null, 500m, "EGP", BillingCycle.Monthly,
                limits, DateTime.UtcNow, DateTime.UtcNow.AddMonths(1), plan.Name);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var draftA = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.SubscriptionRenewal, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "Inv A", null, $"inva-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 500m, 0m)]));
            var invA = await sender.Send(new IssueInvoiceCommand(draftA.Id, draftA.ConcurrencyStamp));

            var draftB = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.Manual, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "Inv B", null, $"invb-{suffix}",
                [new DraftInvoiceLineItemInput("Setup", "إعداد", 1, 200m, 0m)]));
            var invB = await sender.Send(new IssueInvoiceCommand(draftB.Id, draftB.ConcurrencyStamp));

            var payment = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                500m, "EGP", invoiceId: invA.Id, tenantSubscriptionId: sub.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();

            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(payment.Id, VerifiedAmount: 500m, VerifiedCurrency: "EGP"));

            tenantId = tenant.Id;
            subId = sub.Id;
            invAId = invA.Id;
            invBId = invB.Id;
            paymentId = payment.Id;
        }

        var client = await CreateClientWithPermissionsAsync(
            "refund-exec@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Refund);

        // 1. S01-MED-002: Reject refund against unrelated same-tenant invoice B
        var unrelatedResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/payments/{paymentId}/refunds",
            new { Amount = 100m, Reason = "Wrong invoice test", InvoiceId = invBId });
        Assert.Equal(HttpStatusCode.Conflict, unrelatedResp.StatusCode);

        // 2. Partial refund (200 EGP) -> Confirmed + Credit Note + Subscription stays Active
        var partResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/payments/{paymentId}/refunds",
            new { Amount = 200m, Reason = "Partial service credit refund", InvoiceId = invAId });
        Assert.Equal(HttpStatusCode.OK, partResp.StatusCode);
        var partBody = (await partResp.Content.ReadFromJsonAsync<ApiResponse<BillingRefundDto>>(JsonOptions))!.Data!;
        Assert.Equal(RefundStatus.Confirmed, partBody.Status);
        Assert.NotNull(partBody.CreditNoteNumber);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Active, sub.Status);
        }

        // 3. Over-refund (350 EGP when 300 remains) -> Rejected
        var overResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/payments/{paymentId}/refunds",
            new { Amount = 350m, Reason = "Over refund attempt", InvoiceId = invAId });
        Assert.Equal(HttpStatusCode.Conflict, overResp.StatusCode);

        // 4. Remaining 300 EGP full refund -> Payment Refunded & PD-03 cancels associated subscription
        var fullResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/payments/{paymentId}/refunds",
            new { Amount = 300m, Reason = "Final full refund", InvoiceId = invAId });
        Assert.Equal(HttpStatusCode.OK, fullResp.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            var pay = await db.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == paymentId);
            Assert.Equal(PaymentStatus.Refunded, pay.Status);
            Assert.Equal(SubscriptionStatus.Canceled, sub.Status);
            Assert.False(sub.AutoRenew);
        }
    }

    [Fact]
    public async Task AccountCredits_ConcurrentApplication_NeverGoesNegative_AndCreatesNoExternalPayment()
    {
        Guid tenantId;
        Guid invoiceId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"CredClinic {suffix}", $"cred-{suffix}", $"cred-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.Manual, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "Credit test", null, $"credinv-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 500m, 0m)]));
            var inv = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

            tenantId = tenant.Id;
            invoiceId = inv.Id;
        }

        var adminClient = await CreateClientWithPermissionsAsync(
            "credit-admin@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Override,
            Permissions.Billing.Collect);

        // Adjust +400 EGP credit
        var adjResp = await adminClient.PostAsJsonAsync(
            $"/api/platform/billing/tenants/{tenantId}/credits/adjust",
            new { Amount = 400m, SourceType = AccountCreditSourceType.AdminCompensation, Reason = "Service SLA compensation" });
        Assert.Equal(HttpStatusCode.OK, adjResp.StatusCode);

        // Fire 3 concurrent applications of 250 EGP each -> only 1 can succeed (leaving 150 EGP) or 2nd capped
        var tasks = Enumerable.Range(0, 3).Select(async _ =>
        {
            using var scope = _factory.Services.CreateScope();
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            try
            {
                await sender.Send(new ApplyAccountCreditsToInvoiceCommand(invoiceId, 250m));
                return true;
            }
            catch
            {
                return false;
            }
        });

        var outcomes = await Task.WhenAll(tasks);
        Assert.Contains(true, outcomes);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var bal = await verifyDb.TenantAccountCreditBalances.AsNoTracking()
            .FirstAsync(b => b.TenantId == tenantId && b.Environment == BillingEnvironment.Test);
        var invDb = await verifyDb.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invoiceId);
        var paymentsCount = await verifyDb.BillingPayments.AsNoTracking().CountAsync(p => p.InvoiceId == invoiceId);

        Assert.True(bal.Balance >= 0m);
        Assert.Equal(400m - invDb.AmountPaid, bal.Balance);
        Assert.Equal(0, paymentsCount); // Credits never create external cash payments!
    }

    [Fact]
    public async Task C1_OnlineRefund_WhenGatewayLacksVerifiedRefundCapability_RejectsWithoutMutation()
    {
        Guid subId;
        Guid invId;
        Guid paymentId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"PaymobNoRef {suffix}", $"pmnr-{suffix}", $"pmnr-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
            var plan = Plan.Create($"Plan {suffix}", "Plan", limits, isActive: true);
            db.Tenants.Add(tenant);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var sub = TenantSubscription.CreateActive(
                tenant.Id, plan.Id, null, 500m, "EGP", BillingCycle.Monthly,
                limits, DateTime.UtcNow, DateTime.UtcNow.AddMonths(1), plan.Name);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.InitialSubscription, "EGP",
                sub.StartDate, sub.EndDate, DateTime.UtcNow.AddDays(7), "Online Inv", null, $"onl-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 500m, 0m)]));
            var inv = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

            var paymobGw = await db.PaymentGateways.FirstAsync(
                g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
            var testIntegrationId = string.IsNullOrWhiteSpace(paymobGw.IntegrationId) ? "6052506" : paymobGw.IntegrationId;
            if (string.IsNullOrWhiteSpace(paymobGw.IntegrationId))
            {
                paymobGw.UpdateConfiguration(
                    paymobGw.DisplayNameEn, paymobGw.DisplayNameAr,
                    paymobGw.MerchantId ?? "1255704", testIntegrationId, paymobGw.IframeId ?? "1096362",
                    paymobGw.PublicKey, paymobGw.SupportedPaymentMethodsCsv ?? "card");
            }

            var payment = BillingPayment.CreatePending(
                tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.OnlinePaymentLink,
                500m, "EGP", invoiceId: inv.Id, tenantSubscriptionId: sub.Id);
            payment.SetExternalReferences(externalOrderId: "777500");
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();

            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                PaymentId: payment.Id,
                ExternalPaymentId: "999500",
                ExternalOrderId: "777500",
                VerifiedAmount: 500m,
                VerifiedCurrency: "EGP",
                VerifiedMerchantOrderId: payment.Id.ToString("N"),
                VerifiedEnvironment: BillingEnvironment.Test,
                VerifiedIntegrationId: testIntegrationId,
                VerifiedOutcome: PaymentAttemptStatus.Succeeded));

            subId = sub.Id;
            invId = inv.Id;
            paymentId = payment.Id;
        }

        var client = await CreateClientWithPermissionsAsync(
            "c1-noref@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Refund);

        var resp = await client.PostAsJsonAsync(
            $"/api/platform/billing/payments/{paymentId}/refunds",
            new { Amount = 500m, Reason = "Unsupported online refund attempt", InvoiceId = invId, IdempotencyKey = $"key-{paymentId}" });
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await verifyDb.BillingRefunds.CountAsync(r => r.PaymentId == paymentId));
        Assert.Equal(0, await verifyDb.BillingCreditNotes.CountAsync(cn => cn.InvoiceId == invId));
        var payDb = await verifyDb.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == paymentId);
        var subDb = await verifyDb.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(PaymentStatus.Succeeded, payDb.Status);
        Assert.Equal(SubscriptionStatus.Active, subDb.Status);
    }

    [Fact]
    public async Task C3_HistoricalFullRefund_OnEarlierPeriodInvoice_DoesNotCancelNewerRenewedSubscription()
    {
        Guid subId;
        Guid janInvId;
        Guid janPaymentId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"HistRef {suffix}", $"href-{suffix}", $"href-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
            var plan = Plan.Create($"HistPlan {suffix}", "Plan", limits, isActive: true);
            db.Tenants.Add(tenant);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var janStart = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var janEnd = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);
            var febEnd = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

            // Subscription has already been renewed into February
            var sub = TenantSubscription.CreateActive(
                tenant.Id, plan.Id, null, 500m, "EGP", BillingCycle.Monthly,
                limits, janStart, febEnd, plan.Name);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var janDraft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.InitialSubscription, "EGP",
                janStart, janEnd, janStart.AddDays(7), "Jan Inv", null, $"jan-{suffix}",
                [new DraftInvoiceLineItemInput("Jan", "يناير", 1, 500m, 0m)]));
            var janInv = await sender.Send(new IssueInvoiceCommand(janDraft.Id, janDraft.ConcurrencyStamp));

            var janPayment = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                500m, "EGP", invoiceId: janInv.Id, tenantSubscriptionId: sub.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            db.BillingPayments.Add(janPayment);
            await db.SaveChangesAsync();

            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(janPayment.Id, VerifiedAmount: 500m, VerifiedCurrency: "EGP"));

            var febDraft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.SubscriptionRenewal, "EGP",
                janEnd, febEnd, janEnd.AddDays(7), "Feb Inv", null, $"feb-{suffix}",
                [new DraftInvoiceLineItemInput("Feb", "فبراير", 1, 500m, 0m)]));
            var febInv = await sender.Send(new IssueInvoiceCommand(febDraft.Id, febDraft.ConcurrencyStamp));

            var febPayment = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                500m, "EGP", invoiceId: febInv.Id, tenantSubscriptionId: sub.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            db.BillingPayments.Add(febPayment);
            await db.SaveChangesAsync();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(febPayment.Id, VerifiedAmount: 500m, VerifiedCurrency: "EGP"));

            subId = sub.Id;
            janInvId = janInv.Id;
            janPaymentId = janPayment.Id;
        }

        var client = await CreateClientWithPermissionsAsync(
            "c3-hist@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Refund);

        var resp = await client.PostAsJsonAsync(
            $"/api/platform/billing/payments/{janPaymentId}/refunds",
            new { Amount = 500m, Reason = "Refund January billing error", InvoiceId = janInvId, IdempotencyKey = $"c3-{janPaymentId}" });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        // Idempotent replay returns same refund without double-refunding
        var replayResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/payments/{janPaymentId}/refunds",
            new { Amount = 500m, Reason = "Refund January billing error", InvoiceId = janInvId, IdempotencyKey = $"c3-{janPaymentId}" });
        Assert.Equal(HttpStatusCode.OK, replayResp.StatusCode);

        // Conflicting payload with same idempotency key returns 409 Conflict
        var conflictResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/payments/{janPaymentId}/refunds",
            new { Amount = 250m, Reason = "Refund January billing error", InvoiceId = janInvId, IdempotencyKey = $"c3-{janPaymentId}" });
        Assert.Equal(HttpStatusCode.Conflict, conflictResp.StatusCode);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var payDb = await verifyDb.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == janPaymentId);
        var subDb = await verifyDb.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(PaymentStatus.Refunded, payDb.Status);
        Assert.Equal(SubscriptionStatus.Active, subDb.Status);
    }

    [Fact]
    public async Task C1_M1_OnlineRefund_WithCapableMockProvider_EnforcesPendingUnknownFailedAndConfirmFlow()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IPaymentGatewayProvider>(mockProvider);
            });
        });

        Guid subId;
        Guid invId;
        Guid paymentId;
        string extPayId;

        using (var scope = customFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"MockRef {suffix}", $"mref-{suffix}", $"mref-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
            var plan = Plan.Create($"MockPlan {suffix}", "Plan", limits, isActive: true);
            db.Tenants.Add(tenant);
            db.Plans.Add(plan);

            var gw = PaymentGateway.Create(
                "mockrefundgw", "Mock Refund GW", "بوابة تجريبية", BillingEnvironment.Test,
                isEnabled: true, isDefault: false, supportsCheckout: true, supportsRefunds: true);
            gw.UpdateConfiguration("Mock Refund GW", "بوابة تجريبية", "MERCH-01", null, null, null, null);
            db.PaymentGateways.Add(gw);
            await db.SaveChangesAsync();

            var sub = TenantSubscription.CreateActive(
                tenant.Id, plan.Id, null, 300m, "EGP", BillingCycle.Monthly,
                limits, DateTime.UtcNow, DateTime.UtcNow.AddMonths(1), plan.Name);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.InitialSubscription, "EGP",
                sub.StartDate, sub.EndDate, DateTime.UtcNow.AddDays(7), "Mock Inv", null, $"minv-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 300m, 0m)]));
            var inv = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

            var payment = BillingPayment.CreatePending(
                tenant.Id, "mockrefundgw", BillingEnvironment.Test, BillingWorkflowType.OnlinePaymentLink,
                300m, "EGP", invoiceId: inv.Id, tenantSubscriptionId: sub.Id, paymentGatewayId: gw.Id);
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();

            extPayId = $"EXT-PAY-{suffix}";
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                payment.Id, VerifiedAmount: 300m, VerifiedCurrency: "EGP", ExternalPaymentId: extPayId));

            subId = sub.Id;
            invId = inv.Id;
            paymentId = payment.Id;
        }

        using var execScope = customFactory.Services.CreateScope();
        var execSender = execScope.ServiceProvider.GetRequiredService<MediatR.ISender>();

        // 1. Authoritatively verified Failed online refund -> releases reservation, no credit note
        mockProvider.NextExecuteResult = new GatewayRefundResult(
            RefundStatus.Failed, null, "DECLINED", "Gateway declined",
            extPayId, 100m, "EGP", BillingEnvironment.Test, "MERCH-01",
            VerifiedIdempotencyKey: "k-fail");
        var failedDto = await execSender.Send(new ExecuteRefundCommand(paymentId, 100m, "Failed attempt", invId, IdempotencyKey: "k-fail"));
        Assert.Equal(RefundStatus.Failed, failedDto.Status);
        Assert.Null(failedDto.CreditNoteId);

        // 2. Pending online refund (200 EGP) -> reserves balance, no credit note yet
        mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Pending, "EXT-REF-PEND-1");
        var pendingDto = await execSender.Send(new ExecuteRefundCommand(paymentId, 200m, "Pending attempt", invId, IdempotencyKey: "k-pend"));
        Assert.Equal(RefundStatus.Pending, pendingDto.Status);
        Assert.Null(pendingDto.CreditNoteId);

        // 3. Unknown outcome for 150 EGP exceeds remaining 100 EGP (since 200 is reserved!) -> Conflict
        await Assert.ThrowsAsync<AppException>(() =>
            execSender.Send(new ExecuteRefundCommand(paymentId, 150m, "Over reserved", invId, IdempotencyKey: "k-over")));

        // 4. Confirm the Pending refund via authoritative provider verification -> Confirmed + CreditNote issued
        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Confirmed,
            "EXT-REF-PEND-1",
            null,
            null,
            extPayId,
            200m,
            "EGP",
            BillingEnvironment.Test,
            "MERCH-01",
            pendingDto.Id.ToString("D"),
            "k-pend");
        var confirmedDto = await execSender.Send(new ConfirmRefundCommand(pendingDto.Id));
        Assert.Equal(RefundStatus.Confirmed, confirmedDto.Status);
        Assert.NotNull(confirmedDto.CreditNoteNumber);
    }

    private sealed class FakeRefundCapableGatewayProvider : IRefundCapablePaymentGatewayProvider
    {
        private int _executeCount;
        private int _verifyCount;

        public string ProviderKey => "mockrefundgw";
        public PaymentGatewayCapabilities Capabilities => new(true, true, true, false, false, true, false);
        public GatewayRefundResult NextExecuteResult { get; set; } = new(RefundStatus.Confirmed, "EXT-REF-1");
        public GatewayRefundResult NextVerifyResult { get; set; } = new(RefundStatus.Confirmed, "EXT-REF-1");
        public Func<GatewayRefundRequest, int, Task<GatewayRefundResult>>? OnExecuteAsync { get; set; }
        public Func<GatewayRefundVerificationRequest, int, Task<GatewayRefundResult>>? OnVerifyAsync { get; set; }

        public int ExecuteCount => Volatile.Read(ref _executeCount);
        public int VerifyCount => Volatile.Read(ref _verifyCount);

        public Task<GatewayCheckoutResult> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<GatewayTransactionVerification> VerifyTransactionAsync(string externalTransactionId, BillingEnvironment environment, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<GatewayRefundResult> ExecuteRefundAsync(GatewayRefundRequest request, CancellationToken ct = default)
        {
            var count = Interlocked.Increment(ref _executeCount);
            return OnExecuteAsync is not null
                ? OnExecuteAsync(request, count)
                : Task.FromResult(NextExecuteResult);
        }

        public Task<GatewayRefundResult> VerifyRefundAsync(GatewayRefundVerificationRequest request, CancellationToken ct = default)
        {
            var count = Interlocked.Increment(ref _verifyCount);
            return OnVerifyAsync is not null
                ? OnVerifyAsync(request, count)
                : Task.FromResult(NextVerifyResult);
        }
    }

    private sealed class FaultingAuditLogService(IAuditLogService inner, Func<bool> shouldThrow) : IAuditLogService
    {
        public Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default)
        {
            if (shouldThrow())
                throw new InvalidOperationException("Simulated audit log persistence failure.");
            return inner.WriteAsync(entry, saveChanges, ct);
        }

        public Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default)
            => inner.WriteViewIfAbsentAsync(entry, ct);
    }

    private async Task<HttpClient> CreateClientWithPermissionsOnFactoryAsync(
        SqlServerLocalDbFactory baseFactory,
        WebApplicationFactory<Program> hostFactory,
        string email,
        params string[] permissions)
    {
        using (var scope = hostFactory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

            var roleName = $"CustomRefRole-{Guid.NewGuid():N}"[..24];
            var role = new ApplicationRole { Name = roleName, Description = "Refunds custom factory test role" };
            await roleManager.CreateAsync(role);

            foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Refunds Admin",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            await userManager.CreateAsync(user, "Test@1234");
            await userManager.AddToRoleAsync(user, roleName);
        }

        using var tokenScope = hostFactory.Services.CreateScope();
        var um = tokenScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var ts = tokenScope.ServiceProvider.GetRequiredService<ITokenService>();
        var foundUser = await um.FindByEmailAsync(email) ?? throw new InvalidOperationException();
        var jwt = await ts.GenerateAccessToken(foundUser);

        var client = hostFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    private async Task<(Guid TenantId, Guid SubId, Guid InvoiceId, Guid PaymentId, string ExternalPaymentId)> SeedOnlinePaidInvoiceAsync(
        WebApplicationFactory<Program> factory,
        string gatewayKey = "mockrefundgw",
        string merchantId = "MERCH-01",
        decimal amount = 400m,
        string currency = "EGP")
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"RefInt {suffix}", $"ri-{suffix}", $"ri-{suffix}@taboor.test", "01012345678");
        tenant.Activate();
        var limits = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
        var plan = Plan.Create($"RefIntPlan {suffix}", "Plan", limits, isActive: true);
        db.Tenants.Add(tenant);
        db.Plans.Add(plan);

        var gw = await db.PaymentGateways.FirstOrDefaultAsync(g => g.Key == gatewayKey && g.Environment == BillingEnvironment.Test);
        if (gw is null)
        {
            gw = PaymentGateway.Create(
                gatewayKey, "Mock Refund GW", "بوابة تجريبية", BillingEnvironment.Test,
                isEnabled: true, isDefault: false, supportsCheckout: true, supportsRefunds: true);
            gw.UpdateConfiguration("Mock Refund GW", "بوابة تجريبية", merchantId, null, null, null, null);
            db.PaymentGateways.Add(gw);
        }
        await db.SaveChangesAsync();

        var sub = TenantSubscription.CreateActive(
            tenant.Id, plan.Id, null, amount, currency, BillingCycle.Monthly,
            limits, DateTime.UtcNow, DateTime.UtcNow.AddMonths(1), plan.Name);
        db.TenantSubscriptions.Add(sub);
        await db.SaveChangesAsync();

        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var draft = await sender.Send(new CreateDraftInvoiceCommand(
            tenant.Id, sub.Id, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.InitialSubscription, currency,
            sub.StartDate, sub.EndDate, DateTime.UtcNow.AddDays(7), "Online Inv", null, $"onl-{suffix}",
            [new DraftInvoiceLineItemInput("Plan", "باقة", 1, amount, 0m)]));
        var inv = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

        var payment = BillingPayment.CreatePending(
            tenant.Id, gatewayKey, BillingEnvironment.Test, BillingWorkflowType.OnlinePaymentLink,
            amount, currency, invoiceId: inv.Id, tenantSubscriptionId: sub.Id, paymentGatewayId: gw.Id);
        db.BillingPayments.Add(payment);
        await db.SaveChangesAsync();

        var extPayId = $"EXT-PAY-{suffix}";
        var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
        await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
            payment.Id, VerifiedAmount: amount, VerifiedCurrency: currency, ExternalPaymentId: extPayId));

        return (tenant.Id, sub.Id, inv.Id, payment.Id, extPayId);
    }

    [Fact]
    public async Task T02_T03_T04_T05_T06_T07_AuthoritativeEvidenceAndStateGuards_BlockInvalidConfirmations()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (_, _, invId, paymentId, extPayId) = await SeedOnlinePaidInvoiceAsync(customFactory);

        using var scope = customFactory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();

        // Create Pending refund with recorded external reference EXT-REF-AUTH-1
        mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Pending, "EXT-REF-AUTH-1");
        var pending = await sender.Send(new ExecuteRefundCommand(paymentId, 150m, "Authoritative test", invId, IdempotencyKey: "k-auth-1"));
        Assert.Equal(RefundStatus.Pending, pending.Status);

        // T02: Substituting a different ExternalRefundId on confirm is rejected
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ConfirmRefundCommand(pending.Id, ExternalRefundId: "ARBITRARY-REF-999")));

        // T07: Pending outcome from provider cannot confirm prematurely
        mockProvider.NextVerifyResult = new GatewayRefundResult(RefundStatus.Pending, "EXT-REF-AUTH-1");
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pending.Id)));

        // T03: Original provider payment mismatch rejected & marks refund Unknown (no credit note)
        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Confirmed, "EXT-REF-AUTH-1", null, null, "WRONG-PAY-ID", 150m, "EGP", BillingEnvironment.Test, "MERCH-01");
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pending.Id)));

        // T04: Refund amount mismatch rejected
        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Confirmed, "EXT-REF-AUTH-1", null, null, extPayId, 99m, "EGP", BillingEnvironment.Test, "MERCH-01");
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pending.Id)));

        // T05: Currency mismatch rejected
        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Confirmed, "EXT-REF-AUTH-1", null, null, extPayId, 150m, "USD", BillingEnvironment.Test, "MERCH-01");
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pending.Id)));

        // T06: Merchant or environment mismatch rejected
        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Confirmed, "EXT-REF-AUTH-1", null, null, extPayId, 150m, "EGP", BillingEnvironment.Live, "MERCH-01");
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pending.Id)));

        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Confirmed, "EXT-REF-AUTH-1", null, null, extPayId, 150m, "EGP", BillingEnvironment.Test, "WRONG-MERCH");
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pending.Id)));

        using (var verifyScope = customFactory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rDb = await verifyDb.BillingRefunds.AsNoTracking().FirstAsync(r => r.Id == pending.Id);
            Assert.Equal(RefundStatus.Unknown, rDb.Status);
            Assert.Equal(0, await verifyDb.BillingCreditNotes.CountAsync(c => c.RefundId == pending.Id));
        }

        // Valid authoritative evidence confirms and issues exactly 1 credit note
        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Confirmed, "EXT-REF-AUTH-1", null, null, extPayId, 150m, "EGP", BillingEnvironment.Test, "MERCH-01",
            pending.Id.ToString("D"), "k-auth-1");
        var confirmed = await sender.Send(new ConfirmRefundCommand(pending.Id));
        Assert.Equal(RefundStatus.Confirmed, confirmed.Status);
        Assert.NotNull(confirmed.CreditNoteNumber);
    }

    [Fact]
    public async Task T08_T09_T10_T11_T16_T17_T19_RefundIdempotency_Permissions_AndCreditNoteInvariants()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (_, subId, invId, paymentId, extPayId) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 400m);

        // T16: Permission enforcement on confirm endpoint (Billing.View-only -> 403)
        var viewOnlyClient = await CreateClientWithPermissionsOnFactoryAsync(_factory, customFactory, "t16-view@taboor.test", Permissions.Billing.View);
        var forbiddenResp = await viewOnlyClient.PostAsJsonAsync($"/api/platform/billing/refunds/{Guid.NewGuid()}/confirm", new { });
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        var refundClient = await CreateClientWithPermissionsOnFactoryAsync(_factory, customFactory, "t16-ref@taboor.test", Permissions.Billing.View, Permissions.Billing.Refund);

        // T08: Unknown outcome preserves reservation
        mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Unknown, null, "TIMEOUT", "Timed out");
        var unkReq = new HttpRequestMessage(HttpMethod.Post, $"/api/platform/billing/payments/{paymentId}/refunds")
        {
            Content = JsonContent.Create(new { Amount = 250m, Reason = "Timeout unknown test", InvoiceId = invId })
        };
        unkReq.Headers.Add("Idempotency-Key", "hdr-unk-1");
        var unkResp = await refundClient.SendAsync(unkReq);
        Assert.Equal(HttpStatusCode.OK, unkResp.StatusCode);
        var unkDto = (await unkResp.Content.ReadFromJsonAsync<ApiResponse<BillingRefundDto>>(JsonOptions))!.Data!;
        Assert.Equal(RefundStatus.Unknown, unkDto.Status);
        Assert.Null(unkDto.CreditNoteId);

        // Remaining is 150 -> attempting 200 fails with 409 because Unknown reserves 250
        var overResp = await refundClient.PostAsJsonAsync(
            $"/api/platform/billing/payments/{paymentId}/refunds",
            new { Amount = 200m, Reason = "Over reserved check", InvoiceId = invId, IdempotencyKey = "k-over-2" });
        Assert.Equal(HttpStatusCode.Conflict, overResp.StatusCode);

        // T10 + T11: Idempotency header replay returns existing Unknown refund without re-calling provider; conflicting payload -> 409
        var callsBeforeReplay = mockProvider.ExecuteCount;
        var replayReq = new HttpRequestMessage(HttpMethod.Post, $"/api/platform/billing/payments/{paymentId}/refunds")
        {
            Content = JsonContent.Create(new { Amount = 250m, Reason = "Timeout unknown test", InvoiceId = invId })
        };
        replayReq.Headers.Add("Idempotency-Key", "hdr-unk-1");
        var replayResp = await refundClient.SendAsync(replayReq);
        Assert.Equal(HttpStatusCode.OK, replayResp.StatusCode);
        Assert.Equal(callsBeforeReplay, mockProvider.ExecuteCount);

        var conflictResp = await refundClient.PostAsJsonAsync(
            $"/api/platform/billing/payments/{paymentId}/refunds",
            new { Amount = 100m, Reason = "Timeout unknown test", InvoiceId = invId, IdempotencyKey = "hdr-unk-1" });
        Assert.Equal(HttpStatusCode.Conflict, conflictResp.StatusCode);

        // T09 + T16 + T19: Confirm Unknown refund via HTTP endpoint -> 1 credit note, repeated confirm idempotent, partial preserves Active
        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Confirmed, "EXT-REF-UNK-RESOLVED", null, null, extPayId, 250m, "EGP", BillingEnvironment.Test, "MERCH-01",
            unkDto.Id.ToString("D"), "hdr-unk-1");
        var confirm1 = await refundClient.PostAsJsonAsync($"/api/platform/billing/refunds/{unkDto.Id}/confirm", new { });
        Assert.Equal(HttpStatusCode.OK, confirm1.StatusCode);
        var confirm1Dto = (await confirm1.Content.ReadFromJsonAsync<ApiResponse<BillingRefundDto>>(JsonOptions))!.Data!;
        Assert.Equal(RefundStatus.Confirmed, confirm1Dto.Status);
        Assert.NotNull(confirm1Dto.CreditNoteNumber);

        var confirm2 = await refundClient.PostAsJsonAsync($"/api/platform/billing/refunds/{unkDto.Id}/confirm", new { });
        Assert.Equal(HttpStatusCode.OK, confirm2.StatusCode);

        using (var verifyScope = customFactory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(1, await verifyDb.BillingCreditNotes.CountAsync(c => c.RefundId == unkDto.Id));
            var subDb = await verifyDb.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Active, subDb.Status);
        }

        // T17: Cross-tenant & cross-environment rejected
        var (_, _, otherInvId, _, _) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 100m);
        var crossTenantResp = await refundClient.PostAsJsonAsync(
            $"/api/platform/billing/payments/{paymentId}/refunds",
            new { Amount = 50m, Reason = "Cross tenant attempt", InvoiceId = otherInvId, IdempotencyKey = "k-cross" });
        Assert.Equal(HttpStatusCode.Conflict, crossTenantResp.StatusCode);
    }

    [Fact]
    public async Task T12_T13_ConcurrentDuplicateAndDistinctRefunds_PreventDoubleExternalExecutionAndOverRefund()
    {
        var enteredExecute = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseExecute = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (_, _, invId, paymentId, extPayId) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 300m);

        mockProvider.OnExecuteAsync = async (req, _) =>
        {
            enteredExecute.TrySetResult();
            await releaseExecute.Task;
            return new GatewayRefundResult(
                RefundStatus.Confirmed, $"EXT-CONC-{req.RefundId:N}"[..24], null, null,
                extPayId, req.Amount, "EGP", BillingEnvironment.Test, "MERCH-01",
                req.RefundId.ToString("D"), req.IdempotencyKey);
        };

        // T12: Two concurrent requests with the SAME idempotency key synchronized via deterministic barrier -> 1 external execution
        var dupTask1 = Task.Run(async () =>
        {
            using var s = customFactory.Services.CreateScope();
            var snd = s.ServiceProvider.GetRequiredService<MediatR.ISender>();
            return await snd.Send(new ExecuteRefundCommand(paymentId, 150m, "Concurrent dup", invId, IdempotencyKey: "dup-conc-1"));
        });
        await enteredExecute.Task;

        var dupTask2 = Task.Run(async () =>
        {
            using var s = customFactory.Services.CreateScope();
            var snd = s.ServiceProvider.GetRequiredService<MediatR.ISender>();
            return await snd.Send(new ExecuteRefundCommand(paymentId, 150m, "Concurrent dup", invId, IdempotencyKey: "dup-conc-1"));
        });
        releaseExecute.TrySetResult();

        var dupResults = await Task.WhenAll(dupTask1, dupTask2);
        Assert.All(dupResults, r => Assert.Equal(dupResults[0].Id, r.Id));
        Assert.Equal(1, mockProvider.ExecuteCount);

        // T13: Two concurrent requests with DISTINCT keys each asking for remaining 150 -> only 1 succeeds
        var startBarrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var distinctReady = new CountdownEvent(2);
        var distinctTasks = new[] { "dist-1", "dist-2" }.Select(key => Task.Run(async () =>
        {
            distinctReady.Signal();
            await startBarrier.Task;
            using var s = customFactory.Services.CreateScope();
            var snd = s.ServiceProvider.GetRequiredService<MediatR.ISender>();
            try
            {
                await snd.Send(new ExecuteRefundCommand(paymentId, 150m, "Concurrent distinct", invId, IdempotencyKey: key));
                return true;
            }
            catch
            {
                return false;
            }
        })).ToArray();
        distinctReady.Wait();
        startBarrier.SetResult();

        var outcomes = await Task.WhenAll(distinctTasks);
        Assert.Equal(1, outcomes.Count(x => x));

        using var verifyScope = customFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var payDb = await verifyDb.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == paymentId);
        Assert.Equal(300m, payDb.RefundedAmount);
        Assert.Equal(PaymentStatus.Refunded, payDb.Status);
    }

    [Fact]
    public async Task T14_T15_T18_ProviderSuccessThenAuditFailure_RollsBackAtomicLocalState_AndRecoversWithoutDuplicateExecution()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        var shouldThrowFault = false;

        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IPaymentGatewayProvider>(mockProvider);
                var descriptor = services.Single(d => d.ServiceType == typeof(IAuditLogService));
                services.Remove(descriptor);
                services.AddScoped<IAuditLogService>(sp =>
                {
                    var inner = (IAuditLogService)ActivatorUtilities.CreateInstance(sp, descriptor.ImplementationType!);
                    return new FaultingAuditLogService(inner, () => shouldThrowFault);
                });
            });
        });

        var (_, _, invId, paymentId, extPayId) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 250m);

        // T14 + T18: Provider executes refund successfully, but AuditLogService fails in Tx 2 -> Tx 2 rolls back
        mockProvider.OnExecuteAsync = (req, _) =>
        {
            shouldThrowFault = true;
            return Task.FromResult(new GatewayRefundResult(
                RefundStatus.Confirmed, "EXT-REF-T14", null, null,
                extPayId, 250m, "EGP", BillingEnvironment.Test, "MERCH-01",
                req.RefundId.ToString("D"), req.IdempotencyKey));
        };

        using (var scope = customFactory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                sender.Send(new ExecuteRefundCommand(paymentId, 250m, "Audit rollback test", invId, IdempotencyKey: "k-t14-1")));
        }

        Guid persistedRefundId;
        using (var verifyScope = customFactory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rDb = await verifyDb.BillingRefunds.AsNoTracking().FirstAsync(r => r.PaymentId == paymentId);
            var pDb = await verifyDb.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == paymentId);
            persistedRefundId = rDb.Id;
            Assert.Equal(RefundStatus.Requested, rDb.Status);
            Assert.Equal(0m, pDb.RefundedAmount);
            Assert.Equal(0, await verifyDb.BillingCreditNotes.CountAsync(c => c.RefundId == rDb.Id));
        }

        // T15: Simulate restart/retry with the same IdempotencyKey -> MUST NOT call ExecuteRefundAsync again
        shouldThrowFault = false;
        using (var retryScope = customFactory.Services.CreateScope())
        {
            var retrySender = retryScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var replayDto = await retrySender.Send(
                new ExecuteRefundCommand(paymentId, 250m, "Audit rollback test", invId, IdempotencyKey: "k-t14-1"));
            Assert.Equal(persistedRefundId, replayDto.Id);
            Assert.Equal(1, mockProvider.ExecuteCount);

            // Recover via ConfirmRefund using stable RefundId / IdempotencyKey
            mockProvider.NextVerifyResult = new GatewayRefundResult(
                RefundStatus.Confirmed, "EXT-REF-T14", null, null,
                extPayId, 250m, "EGP", BillingEnvironment.Test, "MERCH-01",
                persistedRefundId.ToString("D"), "k-t14-1");
            var recovered = await retrySender.Send(new ConfirmRefundCommand(persistedRefundId));
            Assert.Equal(RefundStatus.Confirmed, recovered.Status);
            Assert.NotNull(recovered.CreditNoteNumber);
            Assert.Equal(1, mockProvider.ExecuteCount);
        }
    }

    [Fact]
    public async Task M2_M3_AccountCredits_SupportSignedAdjustments_Idempotency_AndAutoApplyBeforeExternalCharge()
    {
        Guid tenantId;
        Guid invoiceId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"M23Clinic {suffix}", $"m23-{suffix}", $"m23-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, null, BillingWorkflowType.Manual, InvoicePurpose.ManualBilling, "EGP",
                null, null, DateTime.UtcNow.AddDays(7), "Auto-apply test", null, $"m23inv-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 300m, 0m)]));
            var issued = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

            tenantId = tenant.Id;
            invoiceId = issued.Id;
        }

        using var execScope = _factory.Services.CreateScope();
        var execSender = execScope.ServiceProvider.GetRequiredService<MediatR.ISender>();

        // 1. Positive adjustment +500 with idempotency key + replay + conflicting payload
        var adj1 = await execSender.Send(new AdjustAccountCreditCommand(
            tenantId, 500m, AccountCreditSourceType.AdminCompensation, "Initial credit", IdempotencyKey: "adj-k1"));
        Assert.Equal(500m, adj1.Balance);

        var adj1Replay = await execSender.Send(new AdjustAccountCreditCommand(
            tenantId, 500m, AccountCreditSourceType.AdminCompensation, "Initial credit", IdempotencyKey: "adj-k1"));
        Assert.Equal(500m, adj1Replay.Balance);

        await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
            execSender.Send(new AdjustAccountCreditCommand(
                tenantId, 200m, AccountCreditSourceType.AdminCompensation, "Initial credit", IdempotencyKey: "adj-k1")));

        // 2. Signed negative adjustment -100 -> 400; over-debit -600 -> rejected
        var adjNeg = await execSender.Send(new AdjustAccountCreditCommand(
            tenantId, -100m, AccountCreditSourceType.ApprovedAdjustment, "Correction debit", IdempotencyKey: "adj-neg1"));
        Assert.Equal(400m, adjNeg.Balance);

        await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
            execSender.Send(new AdjustAccountCreditCommand(
                tenantId, -600m, AccountCreditSourceType.ApprovedAdjustment, "Excessive debit")));

        // 3. Auto-apply credits settles 300 EGP invoice completely with 0 external payments
        var autoResult = await execSender.Send(new AutoApplyAccountCreditsToInvoiceCommand(invoiceId));
        Assert.True(autoResult.FullySettledByCredits);
        Assert.Equal(300m, autoResult.AppliedAmount);
        Assert.Equal(0m, autoResult.RemainingInvoiceBalance);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var bal = await verifyDb.TenantAccountCreditBalances.AsNoTracking()
            .FirstAsync(b => b.TenantId == tenantId && b.Environment == BillingEnvironment.Test);
        var inv = await verifyDb.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invoiceId);
        Assert.Equal(100m, bal.Balance);
        Assert.Equal(InvoiceStatus.Paid, inv.Status);
        Assert.Equal(0, await verifyDb.BillingPayments.CountAsync(p => p.InvoiceId == invoiceId));
    }

    [Fact]
    public async Task Round2_High01_MerchantIdentity_MissingConfigured_MissingVerified_OrMismatched_BlocksConfirmation()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        // #1: Gateway with empty MerchantId blocks ExecuteRefund and ConfirmRefund
        var (_, _, inv1Id, pay1Id, extPay1Id) = await SeedOnlinePaidInvoiceAsync(customFactory, gatewayKey: "mockrefundgw", merchantId: "");
        using (var fixScope = customFactory.Services.CreateScope())
        {
            var db = fixScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var gw = await db.PaymentGateways.FirstAsync(g => g.Key == "mockrefundgw" && g.Environment == BillingEnvironment.Test);
            gw.UpdateConfiguration(gw.DisplayNameEn, gw.DisplayNameAr, merchantId: null, null, null, null, null);
            await db.SaveChangesAsync();
        }

        using (var s1 = customFactory.Services.CreateScope())
        {
            var sender = s1.ServiceProvider.GetRequiredService<MediatR.ISender>();
            await Assert.ThrowsAsync<AppException>(() =>
                sender.Send(new ExecuteRefundCommand(pay1Id, 100m, "Missing merchant config", inv1Id, IdempotencyKey: "r2-h01-1")));
            Assert.Equal(0, mockProvider.ExecuteCount);
        }

        // Now configure MerchantId = "MERCH-01"
        using (var fixScope = customFactory.Services.CreateScope())
        {
            var db = fixScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var gw = await db.PaymentGateways.FirstAsync(g => g.Key == "mockrefundgw" && g.Environment == BillingEnvironment.Test);
            gw.UpdateConfiguration(gw.DisplayNameEn, gw.DisplayNameAr, merchantId: "MERCH-01", null, null, null, null);
            await db.SaveChangesAsync();
        }

        // #2 & #3: Missing VerifiedMerchantId or mismatched VerifiedMerchantId blocks confirmation, marks Unknown, preserves reservation
        mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Pending, "EXT-H01-PEND");
        Guid pendingId;
        using (var s2 = customFactory.Services.CreateScope())
        {
            var sender = s2.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var dto = await sender.Send(new ExecuteRefundCommand(pay1Id, 100m, "Merchant verify test", inv1Id, IdempotencyKey: "r2-h01-2"));
            pendingId = dto.Id;

            // Missing VerifiedMerchantId
            mockProvider.NextVerifyResult = new GatewayRefundResult(
                RefundStatus.Confirmed, "EXT-H01-PEND", null, null, extPay1Id, 100m, "EGP", BillingEnvironment.Test, null,
                pendingId.ToString("D"), "r2-h01-2");
            await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pendingId)));

            // Mismatched VerifiedMerchantId
            mockProvider.NextVerifyResult = new GatewayRefundResult(
                RefundStatus.Confirmed, "EXT-H01-PEND", null, null, extPay1Id, 100m, "EGP", BillingEnvironment.Test, "OTHER-MERCH",
                pendingId.ToString("D"), "r2-h01-2");
            await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pendingId)));
        }

        using var verifyScope = customFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rDb = await verifyDb.BillingRefunds.AsNoTracking().FirstAsync(r => r.Id == pendingId);
        Assert.Equal(RefundStatus.Unknown, rDb.Status);
        Assert.Equal(0, await verifyDb.BillingCreditNotes.CountAsync(c => c.RefundId == pendingId));
    }

    [Fact]
    public async Task Round2_High02_InternalOperationBinding_RejectsUnrelatedExternalRefundAndMissingCorrelation()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (_, _, invId, payId, extPayId) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 400m);

        // Refund A (confirmed) = 100 EGP, EXT-REF-A
        mockProvider.OnExecuteAsync = (req, _) => Task.FromResult(new GatewayRefundResult(
            RefundStatus.Confirmed, "EXT-REF-A", null, null, extPayId, 100m, "EGP", BillingEnvironment.Test, "MERCH-01",
            req.RefundId.ToString("D"), req.IdempotencyKey));

        Guid refundBId;
        using (var s = customFactory.Services.CreateScope())
        {
            var sender = s.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var rA = await sender.Send(new ExecuteRefundCommand(payId, 100m, "Refund A", invId, IdempotencyKey: "k-ref-a"));
            Assert.Equal(RefundStatus.Confirmed, rA.Status);

            // Refund B = 100 EGP (same payment, amount, currency, merchant) with NO recorded ExternalRefundId (Pending without external id)
            mockProvider.OnExecuteAsync = null;
            mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Pending, null);
            var rB = await sender.Send(new ExecuteRefundCommand(payId, 100m, "Refund B", invId, IdempotencyKey: "k-ref-b"));
            refundBId = rB.Id;
            Assert.Null(rB.ExternalRefundId);

            // #4: Unrecorded external refund belonging to another operation (VerifiedInternalRefundId == rA.Id) -> REJECTED!
            mockProvider.NextVerifyResult = new GatewayRefundResult(
                RefundStatus.Confirmed, "EXT-REF-OTHER-OP", null, null, extPayId, 100m, "EGP", BillingEnvironment.Test, "MERCH-01",
                rA.Id.ToString("D"), "k-ref-a");
            await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(refundBId)));

            // #5: Missing both VerifiedInternalRefundId and VerifiedIdempotencyKey when no ExternalRefundId was recorded -> REJECTED!
            mockProvider.NextVerifyResult = new GatewayRefundResult(
                RefundStatus.Confirmed, "EXT-REF-NO-CORR", null, null, extPayId, 100m, "EGP", BillingEnvironment.Test, "MERCH-01",
                null, null);
            await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(refundBId)));
        }

        using var verifyScope = customFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rBDb = await verifyDb.BillingRefunds.AsNoTracking().FirstAsync(r => r.Id == refundBId);
        Assert.Equal(RefundStatus.Unknown, rBDb.Status);
        Assert.Equal(0, await verifyDb.BillingCreditNotes.CountAsync(c => c.RefundId == refundBId));
    }

    [Fact]
    public async Task Round2_Medium01_CanonicalFingerprint_PreventsDelimiterCollision_AndPreservesLegacyV1Replay()
    {
        // #6: Delimiter injection test
        var fp1 = BillingEntitlementTerminationHelper.ComputeRequestFingerprint(Guid.Empty, Guid.Empty, 100m, "a|b", "c", true);
        var fp2 = BillingEntitlementTerminationHelper.ComputeRequestFingerprint(Guid.Empty, Guid.Empty, 100m, "a", "b|c", true);
        Assert.StartsWith("v2:", fp1, StringComparison.Ordinal);
        Assert.NotEqual(fp1, fp2);

        // #7: Historical v1 fingerprint replay safety
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (tenantId, _, invId, payId, _) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 300m);

        var legacyV1Fp = BillingEntitlementTerminationHelper.ComputeLegacyV1RequestFingerprint(
            payId, invId, 100m, "Legacy v1 reason", null, true);

        Guid legacyRefundId;
        using (var seedScope = customFactory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pay = await db.BillingPayments.FirstAsync(p => p.Id == payId);
            var legacyRefund = BillingRefund.CreateRequest(pay, 100m, "Legacy v1 reason", "admin", invId, "legacy-v1-key", legacyV1Fp);
            legacyRefund.MarkPending("admin", "EXT-LEGACY-V1");
            db.BillingRefunds.Add(legacyRefund);
            await db.SaveChangesAsync();
            legacyRefundId = legacyRefund.Id;
        }

        using var execScope = customFactory.Services.CreateScope();
        var sender = execScope.ServiceProvider.GetRequiredService<MediatR.ISender>();

        // Replay matching legacy v1 fingerprint succeeds without re-executing provider
        var replay = await sender.Send(new ExecuteRefundCommand(payId, 100m, "Legacy v1 reason", invId, IdempotencyKey: "legacy-v1-key"));
        Assert.Equal(legacyRefundId, replay.Id);
        Assert.Equal(0, mockProvider.ExecuteCount);

        // Conflicting payload with legacy v1 key throws 409 Conflict
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ExecuteRefundCommand(payId, 150m, "Legacy v1 reason", invId, IdempotencyKey: "legacy-v1-key")));
    }

    [Fact]
    public async Task Round2_Medium03_ConcurrentConfirmations_IssueExactlyOneCreditNote()
    {
        var enteredVerify = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseVerify = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (_, _, invId, payId, extPayId) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 300m);

        mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Pending, "EXT-CONC-CONF");
        Guid refundId;
        using (var s = customFactory.Services.CreateScope())
        {
            var sender = s.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var pending = await sender.Send(new ExecuteRefundCommand(payId, 150m, "Concurrent confirm", invId, IdempotencyKey: "conc-conf-1"));
            refundId = pending.Id;
        }

        var verifyEnteredCount = 0;
        mockProvider.OnVerifyAsync = async (req, _) =>
        {
            if (Interlocked.Increment(ref verifyEnteredCount) == 1)
                enteredVerify.TrySetResult();
            await releaseVerify.Task;
            return new GatewayRefundResult(
                RefundStatus.Confirmed, "EXT-CONC-CONF", null, null,
                extPayId, 150m, "EGP", BillingEnvironment.Test, "MERCH-01",
                req.RefundId.ToString("D"), req.IdempotencyKey);
        };

        var t1 = Task.Run(async () =>
        {
            using var s = customFactory.Services.CreateScope();
            return await s.ServiceProvider.GetRequiredService<MediatR.ISender>().Send(new ConfirmRefundCommand(refundId));
        });
        await enteredVerify.Task;
        var t2 = Task.Run(async () =>
        {
            using var s = customFactory.Services.CreateScope();
            return await s.ServiceProvider.GetRequiredService<MediatR.ISender>().Send(new ConfirmRefundCommand(refundId));
        });
        releaseVerify.TrySetResult();

        var results = await Task.WhenAll(t1, t2);
        Assert.All(results, r => Assert.Equal(RefundStatus.Confirmed, r.Status));

        using var verifyScope = customFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await verifyDb.BillingCreditNotes.CountAsync(c => c.RefundId == refundId));
        var payDb = await verifyDb.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == payId);
        Assert.Equal(150m, payDb.RefundedAmount);
    }

    [Fact]
    public async Task Round2_Medium03_HostRecreationAndDurableRecovery_CoversCrashTimeoutCancellationAndReplay()
    {
        // Simulated external provider durable ledger shared across recreated hosts (not real Paymob).
        var simulatedExternalStore = new System.Collections.Concurrent.ConcurrentDictionary<string, GatewayRefundResult>();
        var externalExecutions = 0;

        WebApplicationFactory<Program> CreateHost(string connStr, Func<GatewayRefundRequest, CancellationToken, Task<GatewayRefundResult>> execBehavior)
        {
            return _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, cfg) =>
                {
                    cfg.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:DefaultConnection"] = connStr
                    });
                });
                builder.ConfigureServices(services =>
                {
                    services.AddSingleton<IPaymentGatewayProvider>(new SimulatedExternalStoreProvider(
                        simulatedExternalStore,
                        () => Interlocked.Increment(ref externalExecutions),
                        execBehavior));
                });
            });
        }

        Guid invId;
        Guid payId;
        string extPayId;
        var sharedConnStr = _factory.ConnectionString;

        // Host 1: Seed + execute where provider succeeds externally, then throws simulated transport/IO failure before Tx 2 persistence
        using (var host1 = CreateHost(sharedConnStr, async (req, _) =>
        {
            var res = new GatewayRefundResult(
                RefundStatus.Confirmed, $"EXT-REC-{req.RefundId:N}"[..20], null, null,
                req.ExternalTransactionId, req.Amount, req.Currency, req.Environment, "MERCH-01",
                req.RefundId.ToString("D"), req.IdempotencyKey);
            simulatedExternalStore[req.IdempotencyKey ?? req.RefundId.ToString("D")] = res;
            throw new IOException("Simulated transport/IO failure right after provider committed refund.");
        }))
        {
            (_, _, invId, payId, extPayId) = await SeedOnlinePaidInvoiceAsync(host1, amount: 400m);

            using var s1 = host1.Services.CreateScope();
            var sender1 = s1.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var unkDto = await sender1.Send(new ExecuteRefundCommand(payId, 150m, "Crash recovery test", invId, IdempotencyKey: "rec-crash-1"));
            Assert.Equal(RefundStatus.Unknown, unkDto.Status);
            Assert.Equal(1, externalExecutions);

            // Also test Cancellation during provider call -> durably saves Unknown
            using var cts = new CancellationTokenSource();
            using var host1Cancel = CreateHost(sharedConnStr, (_, _) =>
            {
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            });
            using var sCancel = host1Cancel.Services.CreateScope();
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                sCancel.ServiceProvider.GetRequiredService<MediatR.ISender>().Send(
                    new ExecuteRefundCommand(payId, 100m, "Cancel recovery test", invId, IdempotencyKey: "rec-cancel-1"), cts.Token));
        }

        var executionsBeforeRestart = externalExecutions;
        Assert.Equal(2, executionsBeforeRestart);

        // Host 2 (recreated host, fresh DI & services against same LocalDB):
        using (var host2 = CreateHost(sharedConnStr, (req, _) => Task.FromResult(new GatewayRefundResult(RefundStatus.Unknown))))
        {
            using var s2 = host2.Services.CreateScope();
            var sender2 = s2.ServiceProvider.GetRequiredService<MediatR.ISender>();

            // Retrying ExecuteRefund with same IdempotencyKey does NOT re-execute provider
            var replayAfterRestart = await sender2.Send(
                new ExecuteRefundCommand(payId, 150m, "Crash recovery test", invId, IdempotencyKey: "rec-crash-1"));
            Assert.Equal(RefundStatus.Unknown, replayAfterRestart.Status);
            Assert.Equal(executionsBeforeRestart, externalExecutions);

            // Recover via ConfirmRefund querying simulated external store by stable IdempotencyKey
            var recovered = await sender2.Send(new ConfirmRefundCommand(replayAfterRestart.Id));
            Assert.Equal(RefundStatus.Confirmed, recovered.Status);
            Assert.NotNull(recovered.CreditNoteNumber);

            // Repeated recovery call is idempotent
            var recoveredAgain = await sender2.Send(new ConfirmRefundCommand(replayAfterRestart.Id));
            Assert.Equal(recovered.CreditNoteNumber, recoveredAgain.CreditNoteNumber);

            // Verify cancelled refund was durably persisted as Unknown (reservation intact)
            var db2 = s2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var cancelRow = await db2.BillingRefunds.AsNoTracking().FirstAsync(r => r.IdempotencyKey == "rec-cancel-1");
            Assert.Equal(RefundStatus.Unknown, cancelRow.Status);
            Assert.Equal(1, await db2.BillingCreditNotes.CountAsync(c => c.RefundId == replayAfterRestart.Id));
        }
    }

    private sealed class SimulatedExternalStoreProvider(
        System.Collections.Concurrent.ConcurrentDictionary<string, GatewayRefundResult> store,
        Action onExecute,
        Func<GatewayRefundRequest, CancellationToken, Task<GatewayRefundResult>> execBehavior)
        : IRefundCapablePaymentGatewayProvider
    {
        public string ProviderKey => "mockrefundgw";
        public PaymentGatewayCapabilities Capabilities => new(true, true, true, false, false, true, false);
        public Task<GatewayCheckoutResult> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<GatewayTransactionVerification> VerifyTransactionAsync(string externalTransactionId, BillingEnvironment environment, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<GatewayRefundResult> ExecuteRefundAsync(GatewayRefundRequest request, CancellationToken ct = default)
        {
            onExecute();
            return execBehavior(request, ct);
        }

        public Task<GatewayRefundResult> VerifyRefundAsync(GatewayRefundVerificationRequest request, CancellationToken ct = default)
        {
            if (request.IdempotencyKey is not null && store.TryGetValue(request.IdempotencyKey, out var found))
                return Task.FromResult(found);
            return Task.FromResult(new GatewayRefundResult(RefundStatus.Unknown, request.ExternalRefundId));
        }
    }

    [Fact]
    public async Task Round2_Medium03_ActualSqlPersistenceFailure_RollsBackAtomically()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (_, subId, invId, payId, extPayId) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 250m);

        using (var ddlScope = customFactory.Services.CreateScope())
        {
            var ddlDb = ddlScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await ddlDb.Database.ExecuteSqlRawAsync(
                @"IF OBJECT_ID(N'[dbo].[TR_TestFailCreditNote_Round2]', N'TR') IS NOT NULL DROP TRIGGER [dbo].[TR_TestFailCreditNote_Round2];");
            await ddlDb.Database.ExecuteSqlRawAsync(
                @"CREATE TRIGGER [dbo].[TR_TestFailCreditNote_Round2] ON [dbo].[BillingCreditNotes]
                   AFTER INSERT AS
                   BEGIN
                       THROW 51099, 'Genuine SQL Server trigger failure in Tx 2.', 1;
                   END");
        }

        try
        {
            mockProvider.OnExecuteAsync = (req, _) => Task.FromResult(new GatewayRefundResult(
                RefundStatus.Confirmed, "EXT-SQL-FAIL-1", null, null,
                extPayId, 250m, "EGP", BillingEnvironment.Test, "MERCH-01",
                req.RefundId.ToString("D"), req.IdempotencyKey));

            using (var scope = customFactory.Services.CreateScope())
            {
                var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
                var dbEx = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    sender.Send(new ExecuteRefundCommand(payId, 250m, "SQL failure rollback", invId, IdempotencyKey: "sql-fail-1")));
                var sqlEx = Assert.IsType<Microsoft.Data.SqlClient.SqlException>(dbEx.InnerException);
                Assert.Equal(51099, sqlEx.Number);
            }
        }
        finally
        {
            using var dropScope = customFactory.Services.CreateScope();
            var dropDb = dropScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await dropDb.Database.ExecuteSqlRawAsync(
                "IF OBJECT_ID(N'[dbo].[TR_TestFailCreditNote_Round2]', N'TR') IS NOT NULL DROP TRIGGER [dbo].[TR_TestFailCreditNote_Round2];");
        }

        using var verifyScope = customFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rDb = await verifyDb.BillingRefunds.AsNoTracking().FirstAsync(r => r.IdempotencyKey == "sql-fail-1");
        var pDb = await verifyDb.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == payId);
        var subDb = await verifyDb.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(RefundStatus.Requested, rDb.Status);
        Assert.Equal(0m, pDb.RefundedAmount);
        Assert.Equal(0, await verifyDb.BillingCreditNotes.CountAsync(c => c.RefundId == rDb.Id));
        Assert.Equal(0, await verifyDb.AuditLogs.CountAsync(a => a.EntityId == rDb.Id.ToString()));
        Assert.Equal(SubscriptionStatus.Active, subDb.Status);
    }

    [Fact]
    public async Task Round2_ValidationAndClassification_CoversMissingOnlineKey_HeaderBodyConflict_CrossEnv_AndLegacyMismatch()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (tenantId, _, invId, payId, _) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 300m);
        var client = await CreateClientWithPermissionsOnFactoryAsync(_factory, customFactory, "r2-val@taboor.test", Permissions.Billing.View, Permissions.Billing.Refund);

        // #13: Missing online IdempotencyKey via HTTP -> 400
        var missingKeyResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/payments/{payId}/refunds",
            new { Amount = 50m, Reason = "Missing online key", InvoiceId = invId });
        Assert.Equal(HttpStatusCode.BadRequest, missingKeyResp.StatusCode);

        // #14: Conflicting Idempotency-Key header and body -> 400
        var conflictHdrReq = new HttpRequestMessage(HttpMethod.Post, $"/api/platform/billing/payments/{payId}/refunds")
        {
            Content = JsonContent.Create(new { Amount = 50m, Reason = "Header conflict", InvoiceId = invId, IdempotencyKey = "body-k1" })
        };
        conflictHdrReq.Headers.Add("Idempotency-Key", "hdr-k2");
        var conflictHdrResp = await client.SendAsync(conflictHdrReq);
        Assert.Equal(HttpStatusCode.BadRequest, conflictHdrResp.StatusCode);

        // #16: Inconsistent legacy classification (WorkflowType = AutomaticOnline with GatewayKey = "manual") -> 409
        Guid badPayId;
        using (var s = customFactory.Services.CreateScope())
        {
            var db = s.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var badPay = BillingPayment.CreatePending(tenantId, "manual", BillingEnvironment.Test, BillingWorkflowType.AutomaticOnline, 50m, "EGP", invoiceId: invId);
            badPay.MarkSucceeded("EXT-BAD-CLASS");
            db.BillingPayments.Add(badPay);
            await db.SaveChangesAsync();
            badPayId = badPay.Id;
        }
        var badClassResp = await client.PostAsJsonAsync(
            $"/api/platform/billing/payments/{badPayId}/refunds",
            new { Amount = 50m, Reason = "Bad legacy classification", InvoiceId = invId, IdempotencyKey = "k-bad-class" });
        Assert.Equal(HttpStatusCode.Conflict, badClassResp.StatusCode);
    }

    [Fact]
    public async Task Round3_High_RefundOperationBinding_EnforcesAuthoritativeCorrelationAcrossAllStates()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (_, _, invId, payId, extPayId) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 500m);

        using var scope = customFactory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // #1: Pending refund with stored unverified ExternalRefundId -> rejected without VerifiedInternalRefundId/VerifiedIdempotencyKey
        mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Pending, "EXT-PEND-UNVER");
        var pendingRefund = await sender.Send(new ExecuteRefundCommand(payId, 100m, "Pending stored ext", invId, IdempotencyKey: "r3-pend-1"));
        Assert.Equal(RefundStatus.Pending, pendingRefund.Status);

        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Confirmed, "EXT-PEND-UNVER", null, null, extPayId, 100m, "EGP", BillingEnvironment.Test, "MERCH-01",
            VerifiedInternalRefundId: null, VerifiedIdempotencyKey: null);
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pendingRefund.Id)));

        // #2: Unknown refund with stored unverified ExternalRefundId -> rejected without authoritative correlation
        mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Unknown, "EXT-UNK-UNVER", "TIMEOUT", "Timed out");
        var unknownRefund = await sender.Send(new ExecuteRefundCommand(payId, 100m, "Unknown stored ext", invId, IdempotencyKey: "r3-unk-1"));
        Assert.Equal(RefundStatus.Unknown, unknownRefund.Status);

        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Confirmed, "EXT-UNK-UNVER", null, null, extPayId, 100m, "EGP", BillingEnvironment.Test, "MERCH-01",
            VerifiedInternalRefundId: null, VerifiedIdempotencyKey: null);
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(unknownRefund.Id)));

        // #3: Caller-supplied ExternalRefundId after failed verification MUST NOT be promoted into BillingRefund.ExternalRefundId
        mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Pending, null);
        var noExtRefund = await sender.Send(new ExecuteRefundCommand(payId, 100m, "No ext ref", invId, IdempotencyKey: "r3-noext-1"));
        mockProvider.OnVerifyAsync = (_, _) => throw new HttpRequestException("Simulated verification failure");
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ConfirmRefundCommand(noExtRefund.Id, ExternalRefundId: "CALLER-FORGED-REF")));
        mockProvider.OnVerifyAsync = null;

        var noExtDb = await db.BillingRefunds.AsNoTracking().FirstAsync(r => r.Id == noExtRefund.Id);
        Assert.Null(noExtDb.ExternalRefundId);
        Assert.Equal(RefundStatus.Unknown, noExtDb.Status);

        // #4: Unrelated external refund with identical financial attributes (and even matching ExternalRefundId) rejected
        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Confirmed, "EXT-PEND-UNVER", null, null, extPayId, 100m, "EGP", BillingEnvironment.Test, "MERCH-01",
            VerifiedInternalRefundId: unknownRefund.Id.ToString("D"), VerifiedIdempotencyKey: "r3-unk-1");
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pendingRefund.Id)));

        // #5: Valid authoritative operation correlation confirms with exactly 1 credit note
        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Confirmed, "EXT-PEND-UNVER", null, null, extPayId, 100m, "EGP", BillingEnvironment.Test, "MERCH-01",
            VerifiedInternalRefundId: pendingRefund.Id.ToString("D"), VerifiedIdempotencyKey: "r3-pend-1");
        var confirmed = await sender.Send(new ConfirmRefundCommand(pendingRefund.Id));
        Assert.Equal(RefundStatus.Confirmed, confirmed.Status);
        Assert.NotNull(confirmed.CreditNoteNumber);
        Assert.Equal(1, await db.BillingCreditNotes.CountAsync(c => c.RefundId == pendingRefund.Id));
    }

    [Fact]
    public async Task Round3_Medium_LegacyV1Fingerprint_RejectsCollisionsAndAllowsSafeHistoricalReplay()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (tenantId, _, invId, payId, _) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 400m);

        using var scope = customFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();

        // #8a: Legacy v1 delimiter collision on ExecuteRefundCommand ("a|b", "c") vs ("a", "b|c")
        var v1RefundCollisionFp = BillingEntitlementTerminationHelper.ComputeLegacyV1RequestFingerprint(
            payId, invId, 100m, "a|b", "c", true);
        var pay = await db.BillingPayments.FirstAsync(p => p.Id == payId);
        var legacyRefundCollision = BillingRefund.CreateRequest(
            pay, 100m, "a|b", "admin", invId, "v1-ref-coll", v1RefundCollisionFp);
        legacyRefundCollision.MarkPending("admin", "c");
        db.BillingRefunds.Add(legacyRefundCollision);

        // #9: Safe historical v1 refund replay
        var v1RefundSafeFp = BillingEntitlementTerminationHelper.ComputeLegacyV1RequestFingerprint(
            payId, invId, 80m, "Historical safe refund", null, true);
        var legacyRefundSafe = BillingRefund.CreateRequest(
            pay, 80m, "Historical safe refund", "admin", invId, "v1-ref-safe", v1RefundSafeFp);
        legacyRefundSafe.MarkPending("admin", "EXT-HIST-SAFE");
        db.BillingRefunds.Add(legacyRefundSafe);

        // #8b + #10: Legacy v1 account-credit Adjust + Apply (collision & safe historical replay)
        var creditBal = TenantAccountCreditBalance.Create(tenantId, BillingEnvironment.Test, "EGP");
        db.TenantAccountCreditBalances.Add(creditBal);
        await db.SaveChangesAsync();

        var v1AdjSafeFp = BillingEntitlementTerminationHelper.ComputeLegacyV1RequestFingerprint(
            tenantId, 200m, AccountCreditSourceType.AdminCompensation, "Hist credit", "EGP", BillingEnvironment.Test);
        var safeAdjEntry = creditBal.Credit(200m, AccountCreditSourceType.AdminCompensation, "Hist credit", "admin", idempotencyKey: "v1-adj-safe", requestFingerprint: v1AdjSafeFp);
        db.TenantAccountCreditLedgerEntries.Add(safeAdjEntry);

        var draftInv2 = await sender.Send(new CreateDraftInvoiceCommand(
            tenantId, null, BillingWorkflowType.Manual, InvoicePurpose.ManualBilling, "EGP",
            null, null, DateTime.UtcNow.AddDays(7), "V1 apply test", null, $"v1app-{Guid.NewGuid():N}"[..16],
            [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 200m, 0m)]));
        var inv2 = await sender.Send(new IssueInvoiceCommand(draftInv2.Id, draftInv2.ConcurrencyStamp));
        var v1ApplyFp = BillingEntitlementTerminationHelper.ComputeLegacyV1RequestFingerprint(inv2.Id, 50m);
        var trackedInv2 = await db.BillingInvoices.FirstAsync(i => i.Id == inv2.Id);
        var applyEntry = creditBal.DebitForInvoice(trackedInv2, 50m, "Hist apply", "admin", "v1-apply-1", v1ApplyFp);
        trackedInv2.ApplyAllocation(50m, DateTime.UtcNow);
        db.TenantAccountCreditLedgerEntries.Add(applyEntry);
        await db.SaveChangesAsync();

        // #8a assertion: delimiter collision rejected with Conflict and 0 external executions
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ExecuteRefundCommand(payId, 100m, "a", invId, ExternalRefundId: "b|c", IdempotencyKey: "v1-ref-coll")));
        Assert.Equal(0, mockProvider.ExecuteCount);

        // #9 assertion: safe historical v1 refund replay succeeds
        var safeReplay = await sender.Send(new ExecuteRefundCommand(payId, 80m, "Historical safe refund", invId, IdempotencyKey: "v1-ref-safe"));
        Assert.Equal(legacyRefundSafe.Id, safeReplay.Id);
        Assert.Equal(0, mockProvider.ExecuteCount);

        // #10 assertions: safe historical v1 account-credit Adjust + Apply replays succeed
        var adjReplay = await sender.Send(new AdjustAccountCreditCommand(
            tenantId, 200m, AccountCreditSourceType.AdminCompensation, "Hist credit", "EGP", "v1-adj-safe"));
        Assert.Equal(150m, adjReplay.Balance);

        var applyReplay = await sender.Send(new ApplyAccountCreditsToInvoiceCommand(inv2.Id, 50m, "v1-apply-1"));
        Assert.Equal(inv2.Id, applyReplay.Id);

        // #8b assertion: ApplyAccountCreditsToInvoiceCommand with conflicting MaxAmountToApply on v1 throws Conflict
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ApplyAccountCreditsToInvoiceCommand(inv2.Id, 75m, "v1-apply-1")));
    }

    [Fact]
    public async Task Round3_CrossEnvironmentConfirmation_AndContestedConcurrentBarriers_AreDeterministic()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (_, _, invId, payId, extPayId) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 400m);

        // #11: Explicit cross-environment confirmation rejection (Test refund vs Live provider evidence)
        mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Pending, "EXT-ENV-1");
        Guid envRefundId;
        using (var s1 = customFactory.Services.CreateScope())
        {
            var sender = s1.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var r = await sender.Send(new ExecuteRefundCommand(payId, 100m, "Cross-env confirm", invId, IdempotencyKey: "r3-env-1"));
            envRefundId = r.Id;

            mockProvider.NextVerifyResult = new GatewayRefundResult(
                RefundStatus.Confirmed, "EXT-ENV-1", null, null, extPayId, 100m, "EGP", BillingEnvironment.Live, "MERCH-01",
                envRefundId.ToString("D"), "r3-env-1");
            await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(envRefundId)));
        }

        using (var checkScope = customFactory.Services.CreateScope())
        {
            var db = checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rDb = await db.BillingRefunds.AsNoTracking().FirstAsync(r => r.Id == envRefundId);
            Assert.Equal(RefundStatus.Unknown, rDb.Status);
            Assert.Equal(0, await db.BillingCreditNotes.CountAsync(c => c.RefundId == envRefundId));
        }

        // #12: Concurrent confirmation with deterministic CountdownEvent(2) verification barrier
        using var bothEnteredVerify = new CountdownEvent(2);
        var releaseVerify = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        mockProvider.OnVerifyAsync = async (req, _) =>
        {
            bothEnteredVerify.Signal();
            await releaseVerify.Task;
            return new GatewayRefundResult(
                RefundStatus.Confirmed, "EXT-ENV-1", null, null, extPayId, 100m, "EGP", BillingEnvironment.Test, "MERCH-01",
                req.RefundId.ToString("D"), req.IdempotencyKey);
        };

        var cTask1 = Task.Run(async () =>
        {
            using var s = customFactory.Services.CreateScope();
            return await s.ServiceProvider.GetRequiredService<MediatR.ISender>().Send(new ConfirmRefundCommand(envRefundId));
        });
        var cTask2 = Task.Run(async () =>
        {
            using var s = customFactory.Services.CreateScope();
            return await s.ServiceProvider.GetRequiredService<MediatR.ISender>().Send(new ConfirmRefundCommand(envRefundId));
        });
        Assert.True(bothEnteredVerify.Wait(TimeSpan.FromSeconds(10)));
        releaseVerify.SetResult();

        var cResults = await Task.WhenAll(cTask1, cTask2);
        Assert.All(cResults, r => Assert.Equal(RefundStatus.Confirmed, r.Status));

        // #13: Concurrent refund reservation with controlled contested-path synchronization (300 remaining, two 200 requests)
        mockProvider.OnVerifyAsync = null;
        mockProvider.OnExecuteAsync = (req, _) => Task.FromResult(new GatewayRefundResult(
            RefundStatus.Confirmed, $"EXT-RES-{req.RefundId:N}"[..20], null, null, extPayId, req.Amount, "EGP", BillingEnvironment.Test, "MERCH-01",
            req.RefundId.ToString("D"), req.IdempotencyKey));

        using var reserveReady = new CountdownEvent(2);
        var reserveGo = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rTasks = new[] { "r3-res-1", "r3-res-2" }.Select(k => Task.Run(async () =>
        {
            reserveReady.Signal();
            await reserveGo.Task;
            using var s = customFactory.Services.CreateScope();
            try
            {
                await s.ServiceProvider.GetRequiredService<MediatR.ISender>().Send(
                    new ExecuteRefundCommand(payId, 200m, "Contested reservation", invId, IdempotencyKey: k));
                return true;
            }
            catch
            {
                return false;
            }
        })).ToArray();
        Assert.True(reserveReady.Wait(TimeSpan.FromSeconds(10)));
        reserveGo.SetResult();

        var rOutcomes = await Task.WhenAll(rTasks);
        Assert.Equal(1, rOutcomes.Count(x => x));

        using var finalScope = customFactory.Services.CreateScope();
        var finalDb = finalScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await finalDb.BillingCreditNotes.CountAsync(c => c.RefundId == envRefundId));
        var finalPay = await finalDb.BillingPayments.AsNoTracking().FirstAsync(p => p.Id == payId);
        Assert.Equal(300m, finalPay.RefundedAmount);
    }

    [Fact]
    public async Task Round4_High_AuthoritativeFailedOutcomeValidation_PreservesReservationUnlessVerified()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (tenantId, _, invId, payId, extPayId) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 400m);

        using var scope = customFactory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // #1: Uncorrelated Failed response on ExecuteRefundCommand -> preserves reservation (Unknown, not Failed)
        mockProvider.NextExecuteResult = new GatewayRefundResult(
            RefundStatus.Failed, null, "DECLINED", "Uncorrelated failure",
            extPayId, 300m, "EGP", BillingEnvironment.Test, "MERCH-01",
            VerifiedInternalRefundId: null, VerifiedIdempotencyKey: null);
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ExecuteRefundCommand(payId, 300m, "Uncorrelated fail", invId, IdempotencyKey: "r4-fail-uncorr")));

        var uncorrDb = await db.BillingRefunds.AsNoTracking().FirstAsync(r => r.IdempotencyKey == "r4-fail-uncorr");
        Assert.Equal(RefundStatus.Unknown, uncorrDb.Status);

        // #7: Another refund cannot consume the preserved 300 EGP reservation (remaining is 100 EGP)
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ExecuteRefundCommand(payId, 150m, "Consume preserved", invId, IdempotencyKey: "r4-over-res")));

        // #2: Failed response belonging to another refund on ConfirmRefundCommand -> preserves reservation
        mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Pending, "EXT-R4-PEND");
        var pend = await sender.Send(new ExecuteRefundCommand(payId, 100m, "Pending for fail checks", invId, IdempotencyKey: "r4-pend-fail"));
        Assert.Equal(RefundStatus.Pending, pend.Status);

        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Failed, "EXT-R4-PEND", "DECLINED", "Other refund failed",
            extPayId, 100m, "EGP", BillingEnvironment.Test, "MERCH-01",
            VerifiedInternalRefundId: uncorrDb.Id.ToString("D"), VerifiedIdempotencyKey: "r4-fail-uncorr");
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pend.Id)));
        Assert.Equal(RefundStatus.Unknown, (await db.BillingRefunds.AsNoTracking().FirstAsync(r => r.Id == pend.Id)).Status);

        // #3: Conflicting internal correlation on Failed -> preserves reservation
        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Failed, "EXT-R4-PEND", "DECLINED", "Conflicting idem key",
            extPayId, 100m, "EGP", BillingEnvironment.Test, "MERCH-01",
            VerifiedInternalRefundId: pend.Id.ToString("D"), VerifiedIdempotencyKey: "WRONG-KEY");
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pend.Id)));
        Assert.Equal(RefundStatus.Unknown, (await db.BillingRefunds.AsNoTracking().FirstAsync(r => r.Id == pend.Id)).Status);

        // #4: Mismatched merchant or environment on Failed -> preserves reservation
        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Failed, "EXT-R4-PEND", "DECLINED", "Wrong merchant",
            extPayId, 100m, "EGP", BillingEnvironment.Test, "WRONG-MERCH",
            VerifiedInternalRefundId: pend.Id.ToString("D"), VerifiedIdempotencyKey: "r4-pend-fail");
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pend.Id)));
        Assert.Equal(RefundStatus.Unknown, (await db.BillingRefunds.AsNoTracking().FirstAsync(r => r.Id == pend.Id)).Status);

        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Failed, "EXT-R4-PEND", "DECLINED", "Wrong env",
            extPayId, 100m, "EGP", BillingEnvironment.Live, "MERCH-01",
            VerifiedInternalRefundId: pend.Id.ToString("D"), VerifiedIdempotencyKey: "r4-pend-fail");
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pend.Id)));
        Assert.Equal(RefundStatus.Unknown, (await db.BillingRefunds.AsNoTracking().FirstAsync(r => r.Id == pend.Id)).Status);

        // #5 & #9: Authoritatively verified definitive failure releases ONLY the verified reservation
        mockProvider.NextVerifyResult = new GatewayRefundResult(
            RefundStatus.Failed, "EXT-R4-PEND", "DECLINED", "Verified definitive failure",
            extPayId, 100m, "EGP", BillingEnvironment.Test, "MERCH-01",
            VerifiedInternalRefundId: pend.Id.ToString("D"), VerifiedIdempotencyKey: "r4-pend-fail");
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ConfirmRefundCommand(pend.Id)));
        Assert.Equal(RefundStatus.Failed, (await db.BillingRefunds.AsNoTracking().FirstAsync(r => r.Id == pend.Id)).Status);

        // #6: Timeout and cancellation preserve reservation (100 EGP is now free again)
        mockProvider.OnExecuteAsync = (_, _) => throw new TimeoutException("Simulated timeout");
        var timeoutRes = await sender.Send(new ExecuteRefundCommand(payId, 100m, "Timeout test", invId, IdempotencyKey: "r4-timeout-1"));
        Assert.Equal(RefundStatus.Unknown, timeoutRes.Status);
        mockProvider.OnExecuteAsync = null;

        // #10: Manual refund without proof remains compliant with PD-14
        var draftManual = await sender.Send(new CreateDraftInvoiceCommand(
            tenantId, null, BillingWorkflowType.Manual, InvoicePurpose.ManualBilling, "EGP",
            null, null, DateTime.UtcNow.AddDays(7), "Manual PD-14", null, $"man-{Guid.NewGuid():N}"[..16],
            [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 120m, 0m)]));
        var invManual = await sender.Send(new IssueInvoiceCommand(draftManual.Id, draftManual.ConcurrencyStamp));
        var manPay = BillingPayment.CreatePending(tenantId, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual, 120m, "EGP", invoiceId: invManual.Id, manualPaymentMethod: ManualPaymentMethod.BankTransfer);
        db.BillingPayments.Add(manPay);
        await db.SaveChangesAsync();

        var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
        await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
            manPay.Id, VerifiedAmount: 120m, VerifiedCurrency: "EGP", ExternalPaymentId: $"MAN-PAY-{Guid.NewGuid():N}"[..16]));

        var manualRefund = await sender.Send(new ExecuteRefundCommand(manPay.Id, 120m, "Approved manual no-proof refund", invManual.Id));
        Assert.Equal(RefundStatus.Confirmed, manualRefund.Status);
        Assert.NotNull(manualRefund.CreditNoteNumber);
    }

    [Fact]
    public async Task Round5_GetPaymentUnresolvedRefunds_DetectsOlderAndMultipleUnresolvedWithIsolation()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (_, _, invId1, payId1, extPayId1) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 1000m);
        var (_, _, invId2, payId2, _) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 500m);

        var noPermClient = await CreateClientWithPermissionsOnFactoryAsync(_factory, customFactory, "r5-noperm@taboor.test", Permissions.Tenants.View);
        var viewClient = await CreateClientWithPermissionsOnFactoryAsync(_factory, customFactory, "r5-view@taboor.test", Permissions.Billing.View);

        // #3: Permission isolation + 404 on unknown payment
        var forbiddenResp = await noPermClient.GetAsync($"/api/platform/billing/payments/{payId1}/unresolved-refunds");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        var notFoundResp = await viewClient.GetAsync($"/api/platform/billing/payments/{Guid.NewGuid()}/unresolved-refunds");
        Assert.Equal(HttpStatusCode.NotFound, notFoundResp.StatusCode);

        using (var seedScope = customFactory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pay1 = await db.BillingPayments.FirstAsync(p => p.Id == payId1);
            var pay2 = await db.BillingPayments.FirstAsync(p => p.Id == payId2);

            // #1: 1 older Pending refund + 22 newer terminal (Failed/Confirmed) refunds on payId1
            var olderPending = BillingRefund.CreateRequest(pay1, 10m, "Older pending refund", "admin", invId1, "r5-old-pend", "v2:old");
            olderPending.MarkPending("admin", "EXT-R5-OLD-PEND");
            db.BillingRefunds.Add(olderPending);
            await db.SaveChangesAsync();

            for (var i = 0; i < 22; i++)
            {
                var term = BillingRefund.CreateRequest(pay1, 1m, $"Newer terminal {i}", "admin", invId1, $"r5-term-{i}", $"v2:t{i}");
                if (i % 2 == 0)
                    term.Fail("Verified decline");
                else
                    term.Confirm(pay1, "admin", $"EXT-R5-T-{i}");
                db.BillingRefunds.Add(term);
            }

            // #2: 2 additional unresolved refunds on payId1 (Requested + Unknown) -> total 3 unresolved
            var extraReq = BillingRefund.CreateRequest(pay1, 15m, "Extra requested", "admin", invId1, "r5-extra-req", "v2:req");
            var extraUnk = BillingRefund.CreateRequest(pay1, 20m, "Extra unknown", "admin", invId1, "r5-extra-unk", "v2:unk");
            extraUnk.MarkUnknown("admin", null, "Timeout");
            db.BillingRefunds.AddRange(extraReq, extraUnk);

            // Unresolved refund on payId2 (different tenant & payment) MUST NOT leak into payId1
            var otherPayUnk = BillingRefund.CreateRequest(pay2, 50m, "Other payment unk", "admin", invId2, "r5-other-unk", "v2:oth");
            otherPayUnk.MarkUnknown("admin", null, "Other timeout");
            db.BillingRefunds.Add(otherPayUnk);

            await db.SaveChangesAsync();
        }

        // #1, #2, #3, #4: Dedicated endpoint detects all 3 unresolved refunds on payId1 despite 22 newer terminal rows, and checks terminal idempotencyKey
        var resp = await viewClient.GetAsync($"/api/platform/billing/payments/{payId1}/unresolved-refunds?idempotencyKey=r5-term-0");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var payload = await resp.Content.ReadFromJsonAsync<ApiResponse<Taboor_Application.Features.Billing.Refunds.Queries.GetPaymentUnresolvedRefunds.PaymentUnresolvedRefundsSummaryDto>>(JsonOptions);
        Assert.NotNull(payload?.Data);
        Assert.Equal(payId1, payload!.Data!.PaymentId);
        Assert.True(payload.Data.HasUnresolvedRefunds);
        Assert.Equal(3, payload.Data.UnresolvedCount);
        Assert.Equal(3, payload.Data.UnresolvedRefunds.Count);
        Assert.Contains(payload.Data.UnresolvedRefunds, r => r.IdempotencyKey == "r5-old-pend" && r.Status == RefundStatus.Pending);
        Assert.Contains(payload.Data.UnresolvedRefunds, r => r.IdempotencyKey == "r5-extra-req" && r.Status == RefundStatus.Requested);
        Assert.Contains(payload.Data.UnresolvedRefunds, r => r.IdempotencyKey == "r5-extra-unk" && r.Status == RefundStatus.Unknown);
        Assert.DoesNotContain(payload.Data.UnresolvedRefunds, r => r.PaymentId == payId2);
        Assert.Equal("r5-term-0", payload.Data.CheckedIdempotencyKey);
        Assert.Equal(RefundStatus.Failed, payload.Data.CheckedIdempotencyKeyStatus);
    }

    [Fact]
    public async Task Round6_GetPaymentUnresolvedRefunds_EnforcesSnapshotConsistencyBoundedListAndEnvironmentIsolation()
    {
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (tenantId, subId, invId, payId, _) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 1000m);

        // #4: Seed a Live payment on the SAME tenant with an unresolved refund -> must stay isolated from Test payment
        Guid livePayId;
        using (var liveScope = customFactory.Services.CreateScope())
        {
            var db = liveScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var livePay = BillingPayment.CreatePending(
                tenantId, "mockrefundgw", BillingEnvironment.Live, BillingWorkflowType.OnlinePaymentLink,
                300m, "EGP", invoiceId: null, tenantSubscriptionId: null);
            livePay.MarkSucceeded($"EXT-LIVE-{Guid.NewGuid():N}"[..16]);
            db.BillingPayments.Add(livePay);
            await db.SaveChangesAsync();
            livePayId = livePay.Id;

            var liveUnk = BillingRefund.CreateRequest(livePay, 50m, "Live unresolved", "admin", null, "r6-live-unk", "v2:live");
            liveUnk.MarkUnknown("admin", null, "Live timeout");
            db.BillingRefunds.Add(liveUnk);
            await db.SaveChangesAsync();
        }

        // #1: Concurrent refund creation synchronized via deterministic barrier alongside GetPaymentUnresolvedRefundsQuery
        using var writeEntered = new CountdownEvent(1);
        var releaseWrite = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        mockProvider.OnExecuteAsync = async (req, _) =>
        {
            writeEntered.Signal();
            await releaseWrite.Task;
            return new GatewayRefundResult(RefundStatus.Pending, $"EXT-R6-{req.RefundId:N}"[..16]);
        };

        var writeTask = Task.Run(async () =>
        {
            using var s = customFactory.Services.CreateScope();
            return await s.ServiceProvider.GetRequiredService<MediatR.ISender>().Send(
                new ExecuteRefundCommand(payId, 25m, "Concurrent snapshot test", invId, IdempotencyKey: "r6-conc-1"));
        });
        Assert.True(writeEntered.Wait(TimeSpan.FromSeconds(10)));

        var readTasks = Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
        {
            using var s = customFactory.Services.CreateScope();
            return await s.ServiceProvider.GetRequiredService<MediatR.ISender>().Send(
                new Taboor_Application.Features.Billing.Refunds.Queries.GetPaymentUnresolvedRefunds.GetPaymentUnresolvedRefundsQuery(payId));
        })).ToArray();

        releaseWrite.SetResult();
        await writeTask;
        var snapshots = await Task.WhenAll(readTasks);
        Assert.All(snapshots, snap =>
        {
            Assert.Equal(snap.UnresolvedCount > 0, snap.HasUnresolvedRefunds);
            Assert.Equal(Math.Min(snap.UnresolvedCount, 50), snap.UnresolvedRefunds.Count);
        });

        // #2 & #3: 55 total unresolved refunds -> full count 55, bounded 50 items; resolving 1 displayed -> count 54, still bounded 50
        Guid firstDisplayedId;
        using (var bulkScope = customFactory.Services.CreateScope())
        {
            var db = bulkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pay = await db.BillingPayments.FirstAsync(p => p.Id == payId);
            for (var i = 0; i < 54; i++)
            {
                var r = BillingRefund.CreateRequest(pay, 1m, $"Bulk unresolved {i}", "admin", invId, $"r6-bulk-{i}", $"v2:b{i}");
                r.MarkPending("admin", $"EXT-R6-B-{i}");
                db.BillingRefunds.Add(r);
            }
            await db.SaveChangesAsync();
        }

        using (var qScope = customFactory.Services.CreateScope())
        {
            var sender = qScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var fullRes = await sender.Send(
                new Taboor_Application.Features.Billing.Refunds.Queries.GetPaymentUnresolvedRefunds.GetPaymentUnresolvedRefundsQuery(payId));
            Assert.True(fullRes.HasUnresolvedRefunds);
            Assert.Equal(55, fullRes.UnresolvedCount);
            Assert.Equal(50, fullRes.UnresolvedRefunds.Count);
            Assert.DoesNotContain(fullRes.UnresolvedRefunds, r => r.PaymentId == livePayId);
            firstDisplayedId = fullRes.UnresolvedRefunds[0].Id;

            // Resolve 1 displayed item
            var db = qScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var toResolve = await db.BillingRefunds.FirstAsync(r => r.Id == firstDisplayedId);
            toResolve.Fail("Verified decline");
            await db.SaveChangesAsync();

            var afterResolveOne = await sender.Send(
                new Taboor_Application.Features.Billing.Refunds.Queries.GetPaymentUnresolvedRefunds.GetPaymentUnresolvedRefundsQuery(payId));
            Assert.True(afterResolveOne.HasUnresolvedRefunds);
            Assert.Equal(54, afterResolveOne.UnresolvedCount);
            Assert.Equal(50, afterResolveOne.UnresolvedRefunds.Count);
        }
    }
}
