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
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Taboor.Tests;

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

            var payment = BillingPayment.CreatePending(
                tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.OnlinePaymentLink,
                500m, "EGP", invoiceId: inv.Id, tenantSubscriptionId: sub.Id);
            db.BillingPayments.Add(payment);
            await db.SaveChangesAsync();

            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                payment.Id, VerifiedAmount: 500m, VerifiedCurrency: "EGP", ExternalPaymentId: $"PM-TX-{suffix}"));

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

        // 1. Failed online refund -> releases reservation, no credit note
        mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Failed, null, "DECLINED", "Gateway declined");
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
            "MERCH-01");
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
            RefundStatus.Confirmed, "EXT-REF-AUTH-1", null, null, extPayId, 150m, "EGP", BillingEnvironment.Test, "MERCH-01");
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
            RefundStatus.Confirmed, "EXT-REF-UNK-RESOLVED", null, null, extPayId, 250m, "EGP", BillingEnvironment.Test, "MERCH-01");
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
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var mockProvider = new FakeRefundCapableGatewayProvider();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (_, _, invId, paymentId, extPayId) = await SeedOnlinePaidInvoiceAsync(customFactory, amount: 300m);

        mockProvider.OnExecuteAsync = async (req, _) =>
        {
            barrier.TrySetResult();
            await Task.Delay(50);
            return new GatewayRefundResult(
                RefundStatus.Confirmed, $"EXT-CONC-{req.RefundId:N}"[..24], null, null,
                extPayId, req.Amount, "EGP", BillingEnvironment.Test, "MERCH-01");
        };

        // T12: Two concurrent requests with the SAME idempotency key -> external provider called at most once
        var dupTasks = Enumerable.Range(0, 2).Select(async _ =>
        {
            using var s = customFactory.Services.CreateScope();
            var snd = s.ServiceProvider.GetRequiredService<MediatR.ISender>();
            return await snd.Send(new ExecuteRefundCommand(paymentId, 150m, "Concurrent dup", invId, IdempotencyKey: "dup-conc-1"));
        });
        var dupResults = await Task.WhenAll(dupTasks);
        Assert.All(dupResults, r => Assert.Equal(dupResults[0].Id, r.Id));
        Assert.Equal(1, mockProvider.ExecuteCount);

        // T13: Two concurrent requests with DISTINCT keys each asking for remaining 150 -> only 1 succeeds
        var distinctTasks = new[] { "dist-1", "dist-2" }.Select(async key =>
        {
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
        });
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
        mockProvider.OnExecuteAsync = (_, _) =>
        {
            shouldThrowFault = true;
            return Task.FromResult(new GatewayRefundResult(
                RefundStatus.Confirmed, "EXT-REF-T14", null, null,
                extPayId, 250m, "EGP", BillingEnvironment.Test, "MERCH-01"));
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
                extPayId, 250m, "EGP", BillingEnvironment.Test, "MERCH-01");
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
}
