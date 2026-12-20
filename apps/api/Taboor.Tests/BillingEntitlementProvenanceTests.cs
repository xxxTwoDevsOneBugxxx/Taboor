using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Credits.Commands.ApplyAccountCreditsToInvoice;
using Taboor_Application.Features.Billing.Disputes.Commands.CorrectDisputeReversalAccounting;
using Taboor_Application.Features.Billing.Disputes.Commands.OpenPaymentDispute;
using Taboor_Application.Features.Billing.Disputes.Commands.ResolvePaymentDispute;
using Taboor_Application.Features.Billing.Disputes.Commands.RestoreDisputeEntitlement;
using Taboor_Application.Features.Billing.Disputes.Queries.GetPaymentDisputeAccountingContext;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;
using Taboor_Application.Features.Billing.Refunds.Commands.ConfirmRefund;
using Taboor_Application.Features.Billing.Refunds.Commands.ExecuteRefund;
using Taboor_Application.Features.Billing.Subscriptions.Commands.InitiatePaidUpgrade;
using Taboor_Application.Features.Billing.Subscriptions.Commands.ProcessSubscriptionRenewalBilling;
using Taboor_Application.Features.Tenants.Commands.ChangeTenantPlan;
using Taboor_Application.Features.Tenants.Commands.RenewTenantSubscription;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class BillingEntitlementProvenanceIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SqlServerLocalDbFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private async Task<(Guid TenantId, int PlanId, Guid MonthlyPriceId, Guid YearlyPriceId, Guid SubId, Guid InitialInvId, Guid InitialPayId)> SeedActiveSubscriptionAsync(
        BillingCycle cycle = BillingCycle.Monthly,
        decimal price = 500m,
        string currency = "EGP")
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"ProvTenant {suffix}", $"prov-{suffix}", $"prov-{suffix}@taboor.test", "01012345678");
        tenant.Activate();
        var limits = new PlanResourceLimits(2, 10, 5, 10, 5, 10, 50, 100, 20);
        var plan = Plan.Create($"ProvPlan {suffix}", "Plan", limits, isActive: true);
        var monthlyPrice = plan.AddPrice(BillingCycle.Monthly, price, currency);
        var yearlyPrice = plan.AddPrice(BillingCycle.Yearly, price * 10m, currency);

        db.Tenants.Add(tenant);
        db.Plans.Add(plan);
        await db.SaveChangesAsync();

        var selectedPrice = cycle == BillingCycle.Yearly ? yearlyPrice : monthlyPrice;
        var start = DateTime.UtcNow;
        var end = TenantSubscription.AddBillingCycle(start, cycle);
        var sub = TenantSubscription.CreateActive(
            tenant.Id, plan.Id, selectedPrice.Id, selectedPrice.Amount, currency, cycle,
            limits, start, end, plan.Name, autoRenew: true);
        db.TenantSubscriptions.Add(sub);
        await db.SaveChangesAsync();

        var draft = await sender.Send(new CreateDraftInvoiceCommand(
            tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.InitialSubscription, currency,
            start, end, start.AddDays(7), "Initial Subscription", null, $"init-{suffix}",
            [new DraftInvoiceLineItemInput("Initial", "مبدئي", 1, selectedPrice.Amount, 0m, plan.Id, selectedPrice.Id)]));
        var inv = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

        var pay = BillingPayment.CreatePending(
            tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
            selectedPrice.Amount, currency, invoiceId: inv.Id, tenantSubscriptionId: sub.Id,
            manualPaymentMethod: ManualPaymentMethod.BankTransfer);
        db.BillingPayments.Add(pay);
        await db.SaveChangesAsync();

        await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
            pay.Id, VerifiedAmount: selectedPrice.Amount, VerifiedCurrency: currency, ExternalPaymentId: $"MAN-INIT-{suffix}"));

        return (tenant.Id, plan.Id, monthlyPrice.Id, yearlyPrice.Id, sub.Id, inv.Id, pay.Id);
    }

    private async Task<(Guid RenewalInvId, Guid RenewalPayId)> RenewViaBillingAsync(Guid tenantId, Guid subId, decimal amount, string currency = "EGP")
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();

        var inv = await sender.Send(new ProcessSubscriptionRenewalBillingCommand(subId, EnterGraceIfDue: false));
        var pay = BillingPayment.CreatePending(
            tenantId, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
            amount, currency, invoiceId: inv.Id, tenantSubscriptionId: subId,
            manualPaymentMethod: ManualPaymentMethod.BankTransfer);
        db.BillingPayments.Add(pay);
        await db.SaveChangesAsync();

        await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
            pay.Id, VerifiedAmount: amount, VerifiedCurrency: currency, ExternalPaymentId: $"MAN-REN-{Guid.NewGuid():N}"[..16]));

        return (inv.Id, pay.Id);
    }

    [Theory]
    [InlineData(BillingCycle.Monthly)]
    [InlineData(BillingCycle.Yearly)]
    public async Task Scenarios_01_13_18_FullConfirmedRefundOfCurrentEntitlement_TerminatesAndDisablesAutoRenew(BillingCycle cycle)
    {
        var (tenantId, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(cycle: cycle, price: 400m);
        var expectedAmount = cycle == BillingCycle.Yearly ? 4000m : 400m;

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var refund = await sender.Send(new ExecuteRefundCommand(payId, expectedAmount, "Full current refund", invId));
        Assert.Equal(RefundStatus.Confirmed, refund.Status);

        var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Canceled, sub.Status);
        Assert.False(sub.AutoRenew);

        var audit = await db.AuditLogs.AsNoTracking()
            .FirstAsync(a => a.EntityId == refund.Id.ToString() && a.TenantId == tenantId);
        Assert.Contains("\"EntitlementTerminated\":true", audit.NewValuesJson);
        Assert.Contains("\"EntitlementOutcome\":\"Terminated\"", audit.NewValuesJson);
    }

    [Fact]
    public async Task Scenarios_02_03_18_19_HistoricalRefundAfterRenewal_SameSubscriptionId_PreservesCurrentEntitlement()
    {
        var (tenantId, _, _, _, subId, initInvId, initPayId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 300m);
        var (renInvId, _) = await RenewViaBillingAsync(tenantId, subId, 300m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var initInv = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == initInvId);
        var renInv = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == renInvId);
        var subBefore = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);

        Assert.NotNull(initInv.FundedEntitlementId);
        Assert.NotNull(renInv.FundedEntitlementId);
        Assert.NotEqual(initInv.FundedEntitlementId, renInv.FundedEntitlementId);
        Assert.Equal(renInv.FundedEntitlementId, subBefore.CurrentEntitlementId);

        // Refund historical initial invoice -> MUST NOT cancel current renewed entitlement!
        var refund = await sender.Send(new ExecuteRefundCommand(initPayId, 300m, "Historical Jan refund", initInvId));
        Assert.Equal(RefundStatus.Confirmed, refund.Status);
        Assert.NotNull(refund.CreditNoteNumber);

        var subAfter = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, subAfter.Status);
        Assert.True(subAfter.AutoRenew);
        Assert.Equal(subBefore.CurrentEntitlementId, subAfter.CurrentEntitlementId);

        var audit = await db.AuditLogs.AsNoTracking()
            .FirstAsync(a => a.EntityId == refund.Id.ToString() && a.TenantId == tenantId);
        Assert.Contains("\"EntitlementTerminated\":false", audit.NewValuesJson);
        Assert.Contains("WithheldHistoricalEntitlement", audit.NewValuesJson);
    }

    [Fact]
    public async Task Scenarios_04_05_09_PartialAndNonConfirmedRefunds_AndDuplicateConfirm_PreserveAccess()
    {
        var mockProvider = new FakeCapableRefundProvider();
        using var customFactory = _factory.WithWebHostBuilder(b =>
            b.ConfigureServices(s => s.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        var (tenantId, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 500m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // #4: Partial refund (200 of 500) preserves Active
        var partial = await sender.Send(new ExecuteRefundCommand(payId, 200m, "Partial refund", invId));
        Assert.Equal(RefundStatus.Confirmed, partial.Status);
        var subAfterPartial = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, subAfterPartial.Status);
        Assert.True(subAfterPartial.AutoRenew);

        // #5: Requested (ConfirmImmediately: false) preserves Active
        var reqRefund = await sender.Send(new ExecuteRefundCommand(payId, 300m, "Requested only", invId, ConfirmImmediately: false));
        Assert.Equal(RefundStatus.Requested, reqRefund.Status);
        Assert.Equal(SubscriptionStatus.Active, (await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId)).Status);

        // #9: Confirm twice -> idempotent, exactly 1 credit note, cancels once
        var c1 = await sender.Send(new ConfirmRefundCommand(reqRefund.Id));
        var c2 = await sender.Send(new ConfirmRefundCommand(reqRefund.Id));
        Assert.Equal(RefundStatus.Confirmed, c1.Status);
        Assert.Equal(c1.CreditNoteNumber, c2.CreditNoteNumber);
        Assert.Equal(1, await db.BillingCreditNotes.CountAsync(c => c.RefundId == reqRefund.Id));

        var subFinal = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Canceled, subFinal.Status);
        Assert.False(subFinal.AutoRenew);
    }

    [Fact]
    public async Task Scenario_05_OnlinePendingUnknownFailedRefunds_PreserveSubscriptionAccess()
    {
        var mockProvider = new FakeCapableRefundProvider();
        using var customFactory = _factory.WithWebHostBuilder(b =>
            b.ConfigureServices(s => s.AddSingleton<IPaymentGatewayProvider>(mockProvider)));

        using var scope = customFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"OnlProv {suffix}", $"onlp-{suffix}", $"onlp-{suffix}@taboor.test", "01012345678");
        tenant.Activate();
        var limits = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
        var plan = Plan.Create($"OnlPlan {suffix}", "Plan", limits, isActive: true);
        db.Tenants.Add(tenant);
        db.Plans.Add(plan);
        await db.SaveChangesAsync();

        var gw = PaymentGateway.Create(
            "mockrefundgw", "Mock", "Mock", BillingEnvironment.Test,
            isEnabled: true, isDefault: false, supportsCheckout: true, supportsRefunds: true);
        gw.UpdateConfiguration("Mock", "Mock", "MERCH-01", "INT-1", null, null, null);
        db.PaymentGateways.Add(gw);

        var sub = TenantSubscription.CreateActive(tenant.Id, plan.Id, null, 300m, "EGP", BillingCycle.Monthly, limits, DateTime.UtcNow, DateTime.UtcNow.AddMonths(1), plan.Name);
        db.TenantSubscriptions.Add(sub);
        await db.SaveChangesAsync();

        var draft = await sender.Send(new CreateDraftInvoiceCommand(
            tenant.Id, sub.Id, BillingWorkflowType.OnlinePaymentLink, InvoicePurpose.InitialSubscription, "EGP",
            sub.StartDate, sub.EndDate, DateTime.UtcNow.AddDays(7), "Online", null, $"onl-{suffix}",
            [new DraftInvoiceLineItemInput("Plan", "باقة", 1, 300m, 0m)]));
        var inv = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

        var pay = BillingPayment.CreatePending(tenant.Id, "mockrefundgw", BillingEnvironment.Test, BillingWorkflowType.OnlinePaymentLink, 300m, "EGP", invoiceId: inv.Id, tenantSubscriptionId: sub.Id, paymentGatewayId: gw.Id);
        db.BillingPayments.Add(pay);
        await db.SaveChangesAsync();
        var extPayId = $"EXT-PAY-{suffix}";
        await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(pay.Id, VerifiedAmount: 300m, VerifiedCurrency: "EGP", ExternalPaymentId: extPayId));

        // Failed
        mockProvider.NextExecuteResult = new GatewayRefundResult(
            RefundStatus.Failed, null, "DECLINED", "Declined", extPayId, 100m, "EGP", BillingEnvironment.Test, "MERCH-01", VerifiedIdempotencyKey: "onl-fail");
        await sender.Send(new ExecuteRefundCommand(pay.Id, 100m, "Fail test", inv.Id, IdempotencyKey: "onl-fail"));

        // Pending
        mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Pending, "EXT-PEND-1");
        await sender.Send(new ExecuteRefundCommand(pay.Id, 100m, "Pend test", inv.Id, IdempotencyKey: "onl-pend"));

        // Unknown
        mockProvider.NextExecuteResult = new GatewayRefundResult(RefundStatus.Unknown, null, "TIMEOUT", "Timeout");
        await sender.Send(new ExecuteRefundCommand(pay.Id, 100m, "Unk test", inv.Id, IdempotencyKey: "onl-unk"));

        var subDb = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == sub.Id);
        Assert.Equal(SubscriptionStatus.Active, subDb.Status);
        Assert.True(subDb.AutoRenew);
    }

    [Fact]
    public async Task Scenarios_06_07_08_09_Disputes_CurrentTerminates_HistoricalAndPendingPreserve_DuplicateRejected()
    {
        var (tenantId, _, _, _, subId, initInvId, initPayId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 400m);
        var (renInvId, renPayId) = await RenewViaBillingAsync(tenantId, subId, 400m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // #7: Lost dispute on historical Jan payment preserves renewed Active subscription
        var histDisp = await sender.Send(new OpenPaymentDisputeCommand(initPayId, $"CB-HIST-{Guid.NewGuid():N}"[..16], 400m, 20m, "Hist dispute"));
        await sender.Send(new ResolvePaymentDisputeCommand(histDisp.Id, Won: false, "Lost hist"));
        var subAfterHist = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, subAfterHist.Status);
        Assert.True(subAfterHist.AutoRenew);

        // #8: Pending dispute on current renewal payment preserves Active
        var curDisp = await sender.Send(new OpenPaymentDisputeCommand(renPayId, $"CB-CUR-{Guid.NewGuid():N}"[..16], 400m, 20m, "Current dispute"));
        Assert.Equal(SubscriptionStatus.Active, (await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId)).Status);

        // #6: Lost full dispute on current renewal payment terminates entitlement & disables AutoRenew
        await sender.Send(new ResolvePaymentDisputeCommand(curDisp.Id, Won: false, "Lost current"));
        var subAfterCur = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Canceled, subAfterCur.Status);
        Assert.False(subAfterCur.AutoRenew);

        // #9: Duplicate dispute resolution rejected
        await Assert.ThrowsAsync<AppException>(() => sender.Send(new ResolvePaymentDisputeCommand(curDisp.Id, Won: true)));
    }

    [Fact]
    public async Task Scenarios_10_11_ConcurrentRenewalAndRefundOrDispute_NeverCancelsNewerEntitlement()
    {
        // #10: Concurrent renewal + historical refund
        var (tenantId1, _, _, _, subId1, initInvId1, initPayId1) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 350m);
        var (renInvId1, _) = await RenewViaBillingAsync(tenantId1, subId1, 350m);

        using (var barrier = new CountdownEvent(2))
        {
            var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            string stamp;
            using (var s = _factory.Services.CreateScope())
            {
                stamp = (await s.ServiceProvider.GetRequiredService<ApplicationDbContext>().TenantSubscriptions.AsNoTracking().FirstAsync(x => x.Id == subId1)).ConcurrencyStamp;
            }

            var renewTask = Task.Run(async () =>
            {
                barrier.Signal();
                await go.Task;
                using var s = _factory.Services.CreateScope();
                await s.ServiceProvider.GetRequiredService<MediatR.ISender>().Send(
                    new RenewTenantSubscriptionCommand(tenantId1, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: stamp));
            });
            var refundTask = Task.Run(async () =>
            {
                barrier.Signal();
                await go.Task;
                using var s = _factory.Services.CreateScope();
                await s.ServiceProvider.GetRequiredService<MediatR.ISender>().Send(
                    new ExecuteRefundCommand(initPayId1, 350m, "Concurrent historical refund", initInvId1));
            });
            Assert.True(barrier.Wait(TimeSpan.FromSeconds(10)));
            go.SetResult();
            await Task.WhenAll(renewTask, refundTask);

            using var vScope = _factory.Services.CreateScope();
            var vDb = vScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sub = await vDb.TenantSubscriptions.AsNoTracking().FirstAsync(x => x.Id == subId1);
            Assert.Equal(SubscriptionStatus.Active, sub.Status);
            Assert.True(sub.AutoRenew);
        }

        // #11: Concurrent renewal + historical dispute
        var (tenantId2, _, _, _, subId2, initInvId2, initPayId2) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 350m);
        await RenewViaBillingAsync(tenantId2, subId2, 350m);
        Guid dispId2;
        string stamp2;
        using (var s = _factory.Services.CreateScope())
        {
            var snd = s.ServiceProvider.GetRequiredService<MediatR.ISender>();
            dispId2 = (await snd.Send(new OpenPaymentDisputeCommand(initPayId2, $"CB-CONC-{Guid.NewGuid():N}"[..16], 350m, 10m, "Conc disp"))).Id;
            stamp2 = (await s.ServiceProvider.GetRequiredService<ApplicationDbContext>().TenantSubscriptions.AsNoTracking().FirstAsync(x => x.Id == subId2)).ConcurrencyStamp;
        }

        using (var barrier2 = new CountdownEvent(2))
        {
            var go2 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var renewTask2 = Task.Run(async () =>
            {
                barrier2.Signal();
                await go2.Task;
                using var s = _factory.Services.CreateScope();
                await s.ServiceProvider.GetRequiredService<MediatR.ISender>().Send(
                    new RenewTenantSubscriptionCommand(tenantId2, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: stamp2));
            });
            var dispTask2 = Task.Run(async () =>
            {
                barrier2.Signal();
                await go2.Task;
                using var s = _factory.Services.CreateScope();
                await s.ServiceProvider.GetRequiredService<MediatR.ISender>().Send(
                    new ResolvePaymentDisputeCommand(dispId2, Won: false, "Conc lost"));
            });
            Assert.True(barrier2.Wait(TimeSpan.FromSeconds(10)));
            go2.SetResult();
            await Task.WhenAll(renewTask2, dispTask2);

            using var vScope2 = _factory.Services.CreateScope();
            var vDb2 = vScope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sub2 = await vDb2.TenantSubscriptions.AsNoTracking().FirstAsync(x => x.Id == subId2);
            Assert.Equal(SubscriptionStatus.Active, sub2.Status);
            Assert.True(sub2.AutoRenew);
        }
    }

    [Fact]
    public async Task Scenario_12_UpgradeAndDowngradeBoundaries_RotateEntitlementAndPreventCrossPeriodCancellation()
    {
        var (tenantId, plan1Id, _, _, subId, initInvId, initPayId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 200m);

        Guid proPlanPriceId;
        int proPlanId;
        int basicPlanId;
        Guid basicPlanPriceId;
        using (var seedScope = _factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var proLimits = new PlanResourceLimits(5, 25, 10, 25, 10, 25, 100, 500, 100);
            var proPlan = Plan.Create($"Pro {Guid.NewGuid():N}"[..16], "Pro", proLimits, isActive: true);
            var proPrice = proPlan.AddPrice(BillingCycle.Monthly, 600m, "EGP");
            var basicLimits = new PlanResourceLimits(1, 3, 3, 3, 3, 3, 10, 50, 10);
            var basicPlan = Plan.Create($"Basic {Guid.NewGuid():N}"[..16], "Basic", basicLimits, isActive: true);
            var basicPrice = basicPlan.AddPrice(BillingCycle.Monthly, 100m, "EGP");
            db.Plans.AddRange(proPlan, basicPlan);
            await db.SaveChangesAsync();
            proPlanId = proPlan.Id;
            proPlanPriceId = proPrice.Id;
            basicPlanId = basicPlan.Id;
            basicPlanPriceId = basicPrice.Id;
        }

        Guid upgradeInvId;
        Guid upgradePayId;
        using (var upgScope = _factory.Services.CreateScope())
        {
            var sender = upgScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = upgScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var processor = upgScope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();

            var upgradeInv = await sender.Send(new InitiatePaidUpgradeCommand(subId, proPlanId, proPlanPriceId));
            upgradeInvId = upgradeInv.Id;

            var upgPay = BillingPayment.CreatePending(
                tenantId, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                600m, "EGP", invoiceId: upgradeInvId, tenantSubscriptionId: subId,
                manualPaymentMethod: ManualPaymentMethod.BankTransfer);
            db.BillingPayments.Add(upgPay);
            await db.SaveChangesAsync();
            upgradePayId = upgPay.Id;

            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                upgPay.Id, VerifiedAmount: 600m, VerifiedCurrency: "EGP", ExternalPaymentId: $"UPG-{Guid.NewGuid():N}"[..16]));

            // Refunding pre-upgrade initial invoice MUST NOT cancel upgraded Pro subscription
            await sender.Send(new ExecuteRefundCommand(initPayId, 200m, "Refund pre-upgrade invoice", initInvId));
            var subAfterInitRefund = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Active, subAfterInitRefund.Status);
            Assert.Equal(proPlanId, subAfterInitRefund.PlanId);

            // Downgrade via ChangeTenantPlanCommand -> rotates CurrentEntitlementId again
            await sender.Send(new ChangeTenantPlanCommand(tenantId, basicPlanId, BillingCycle.Monthly, null, basicPlanPriceId));
            var subAfterDowngrade = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(basicPlanId, subAfterDowngrade.PlanId);

            // Refunding upgrade invoice AFTER downgrade MUST NOT cancel downgraded Basic subscription
            await sender.Send(new ExecuteRefundCommand(upgradePayId, 600m, "Refund pre-downgrade upgrade", upgradeInvId));
            var subFinal = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Active, subFinal.Status);
            Assert.Equal(basicPlanId, subFinal.PlanId);
        }
    }

    [Fact]
    public async Task Scenario_14_MultiInvoicePaymentAllocation_TargetsOnlyMatchingCurrentEntitlement()
    {
        var (_, planId, monthlyPriceId, _, _, _, _) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 400m);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var plan = await db.Plans.FirstAsync(p => p.Id == planId);
        var secondTenant = Tenant.Create($"MultiInv {Guid.NewGuid():N}"[..16], $"mi-{Guid.NewGuid():N}"[..12], $"mi-{Guid.NewGuid():N}"[..10] + "@taboor.test", "01012345678");
        secondTenant.Activate();
        db.Tenants.Add(secondTenant);
        await db.SaveChangesAsync();

        var sub1 = TenantSubscription.CreateActive(secondTenant.Id, plan.Id, monthlyPriceId, 400m, "EGP", BillingCycle.Monthly, plan.GetLimits(), DateTime.UtcNow, DateTime.UtcNow.AddMonths(1), plan.Name);
        db.TenantSubscriptions.Add(sub1);
        await db.SaveChangesAsync();

        var d1 = await sender.Send(new CreateDraftInvoiceCommand(
            secondTenant.Id, sub1.Id, BillingWorkflowType.Manual, InvoicePurpose.InitialSubscription, "EGP",
            sub1.StartDate, sub1.EndDate, DateTime.UtcNow.AddDays(7), "Inv 1", null, $"mi1-{Guid.NewGuid():N}"[..16],
            [new DraftInvoiceLineItemInput("S1", "خ1", 1, 400m, 0m)]));
        var i1 = await sender.Send(new IssueInvoiceCommand(d1.Id, d1.ConcurrencyStamp));

        var d2 = await sender.Send(new CreateDraftInvoiceCommand(
            secondTenant.Id, sub1.Id, BillingWorkflowType.Manual, InvoicePurpose.SubscriptionRenewal, "EGP",
            sub1.EndDate, sub1.EndDate.AddMonths(1), DateTime.UtcNow.AddDays(7), "Inv 2", null, $"mi2-{Guid.NewGuid():N}"[..16],
            [new DraftInvoiceLineItemInput("S2", "خ2", 1, 600m, 0m)]));
        var i2 = await sender.Send(new IssueInvoiceCommand(d2.Id, d2.ConcurrencyStamp));

        // Single 1,000 EGP payment split 400 to i1 (historical) and 600 to i2 (current renewal)
        var sharedPay = BillingPayment.CreatePending(
            secondTenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
            1000m, "EGP", manualPaymentMethod: ManualPaymentMethod.BankTransfer);
        sharedPay.MarkSucceeded($"MI-PAY-{Guid.NewGuid():N}"[..16]);
        var trackedI1 = await db.BillingInvoices.FirstAsync(x => x.Id == i1.Id);
        var trackedI2 = await db.BillingInvoices.FirstAsync(x => x.Id == i2.Id);
        var alloc1 = sharedPay.AllocateToInvoice(trackedI1, 400m, "admin");
        var alloc2 = sharedPay.AllocateToInvoice(trackedI2, 600m, "admin");
        db.BillingPayments.Add(sharedPay);
        db.BillingPaymentAllocations.AddRange(alloc1, alloc2);
        await db.SaveChangesAsync();

        // Bind i1 to initial entitlement, then settle i2 as renewal (rotates CurrentEntitlementId and binds i2 to new entitlement)
        await BillingEntitlementTerminationHelper.BindSubscriptionEntitlementOnInvoicePaidAsync(db, trackedI1, "admin", CancellationToken.None);
        await BillingEntitlementTerminationHelper.BindSubscriptionEntitlementOnInvoicePaidAsync(db, trackedI2, "admin", CancellationToken.None);
        await db.SaveChangesAsync();

        // Refunding i1 (400 EGP) -> historical entitlement -> preserves Active subscription
        await sender.Send(new ExecuteRefundCommand(sharedPay.Id, 400m, "Refund multi-inv historical", i1.Id));
        Assert.Equal(SubscriptionStatus.Active, (await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == sub1.Id)).Status);

        // Refunding i2 (600 EGP) -> current entitlement -> terminates Active subscription
        await sender.Send(new ExecuteRefundCommand(sharedPay.Id, 600m, "Refund multi-inv current", i2.Id));
        var finalSub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == sub1.Id);
        Assert.Equal(SubscriptionStatus.Canceled, finalSub.Status);
        Assert.False(finalSub.AutoRenew);
    }

    [Fact]
    public async Task Scenarios_15_16_LegacyNullProvenanceAndIsolation_FailSafelyWithoutTerminating()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"LegProv {suffix}", $"legp-{suffix}", $"legp-{suffix}@taboor.test", "01012345678");
        tenant.Activate();
        var limits = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
        var plan = Plan.Create($"LegPlan {suffix}", "Plan", limits, isActive: true);
        db.Tenants.Add(tenant);
        db.Plans.Add(plan);
        await db.SaveChangesAsync();

        var sub = TenantSubscription.CreateActive(tenant.Id, plan.Id, null, 250m, "EGP", BillingCycle.Monthly, limits, DateTime.UtcNow, DateTime.UtcNow.AddMonths(1), plan.Name);
        db.TenantSubscriptions.Add(sub);
        await db.SaveChangesAsync();

        // Legacy invoice WITHOUT FundedEntitlementId (null)
        var dLeg = await sender.Send(new CreateDraftInvoiceCommand(
            tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.InitialSubscription, "EGP",
            sub.StartDate, sub.EndDate, DateTime.UtcNow.AddDays(7), "Legacy", null, $"leg-{suffix}",
            [new DraftInvoiceLineItemInput("Leg", "قديم", 1, 250m, 0m)]));
        var iLeg = await sender.Send(new IssueInvoiceCommand(dLeg.Id, dLeg.ConcurrencyStamp));

        var legPay = BillingPayment.CreatePending(
            tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
            250m, "EGP", invoiceId: iLeg.Id, tenantSubscriptionId: sub.Id,
            manualPaymentMethod: ManualPaymentMethod.Cash);
        legPay.MarkSucceeded($"LEG-{suffix}");
        var trackedInv = await db.BillingInvoices.FirstAsync(i => i.Id == iLeg.Id);
        var alloc = legPay.AllocateToInvoice(trackedInv, 250m, "admin");
        db.BillingPayments.Add(legPay);
        db.BillingPaymentAllocations.Add(alloc);
        await db.SaveChangesAsync();

        Assert.Null(trackedInv.FundedEntitlementId);

        // #15a: Refund on legacy invoice without FundedEntitlementId MUST withhold termination
        var refund = await sender.Send(new ExecuteRefundCommand(legPay.Id, 250m, "Legacy missing provenance", iLeg.Id));
        Assert.Equal(RefundStatus.Confirmed, refund.Status);
        var subAfterRefund = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == sub.Id);
        Assert.Equal(SubscriptionStatus.Active, subAfterRefund.Status);
        Assert.True(subAfterRefund.AutoRenew);

        var audit = await db.AuditLogs.AsNoTracking().FirstAsync(a => a.EntityId == refund.Id.ToString());
        Assert.Contains("WithheldLegacyMissingProvenance", audit.NewValuesJson);

        // #15b: Lost dispute on legacy payment without invoice/provenance MUST withhold termination
        var legPayNoInv = BillingPayment.CreatePending(
            tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.AutomaticOnline,
            250m, "EGP", tenantSubscriptionId: sub.Id);
        legPayNoInv.MarkSucceeded($"LEG-NOINV-{suffix}");
        db.BillingPayments.Add(legPayNoInv);
        await db.SaveChangesAsync();

        var disp = await sender.Send(new OpenPaymentDisputeCommand(legPayNoInv.Id, $"CB-LEG-{suffix}", 250m, 10m, "Legacy no inv"));
        await sender.Send(new ResolvePaymentDisputeCommand(disp.Id, Won: false, "Lost legacy"));
        var subAfterDisp = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == sub.Id);
        Assert.Equal(SubscriptionStatus.Active, subAfterDisp.Status);
        Assert.True(subAfterDisp.AutoRenew);
    }

    [Fact]
    public async Task Scenario_17_SqlRollbackDuringEntitlementTransition_PreservesActiveSubscription()
    {
        var (tenantId, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 300m);

        using (var ddlScope = _factory.Services.CreateScope())
        {
            var db = ddlScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync(
                @"IF OBJECT_ID(N'[dbo].[TR_TestFailSubUpdate_Batch02]', N'TR') IS NOT NULL DROP TRIGGER [dbo].[TR_TestFailSubUpdate_Batch02];");
            await db.Database.ExecuteSqlRawAsync(
                @"CREATE TRIGGER [dbo].[TR_TestFailSubUpdate_Batch02] ON [dbo].[TenantSubscriptions]
                   AFTER UPDATE AS
                   BEGIN
                       IF EXISTS (SELECT 1 FROM inserted WHERE Status = 'Canceled')
                           THROW 51098, 'Genuine SQL Server trigger failure during entitlement cancellation.', 1;
                   END");
        }

        try
        {
            using var execScope = _factory.Services.CreateScope();
            var sender = execScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            await Assert.ThrowsAsync<DbUpdateException>(() =>
                sender.Send(new ExecuteRefundCommand(payId, 300m, "Rollback during entitlement cancel", invId)));
        }
        finally
        {
            using var dropScope = _factory.Services.CreateScope();
            var dropDb = dropScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await dropDb.Database.ExecuteSqlRawAsync(
                "IF OBJECT_ID(N'[dbo].[TR_TestFailSubUpdate_Batch02]', N'TR') IS NOT NULL DROP TRIGGER [dbo].[TR_TestFailSubUpdate_Batch02];");
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sub = await verifyDb.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.True(sub.AutoRenew);
        Assert.Equal(0, await verifyDb.BillingCreditNotes.CountAsync(c => c.InvoiceId == invId));
    }

    [Fact]
    public async Task C3_LateSettlement_OfInitialInvoiceAfterPlanChange_PreservesFunds_WithholdsBinding_AndFlagsReconciliation()
    {
        Guid tenantId;
        Guid subId;
        Guid oldInvId;
        Guid oldPayId;
        Guid planBEntitlementId;
        int planBId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var tenant = Tenant.Create($"C3Init {suffix}", $"c3init-{suffix}", $"c3init-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(2, 10, 5, 10, 5, 10, 50, 100, 20);
            var planA = Plan.Create($"C3PlanA {suffix}", "Plan A", limits, isActive: true);
            var priceA = planA.AddPrice(BillingCycle.Monthly, 300m, "EGP");
            var planB = Plan.Create($"C3PlanB {suffix}", "Plan B", limits, isActive: true);
            var priceB = planB.AddPrice(BillingCycle.Monthly, 600m, "EGP");

            db.Tenants.Add(tenant);
            db.Plans.AddRange(planA, planB);
            await db.SaveChangesAsync();

            var start = DateTime.UtcNow;
            var end = TenantSubscription.AddBillingCycle(start, BillingCycle.Monthly);
            var sub = TenantSubscription.CreateActive(
                tenant.Id, planA.Id, priceA.Id, priceA.Amount, "EGP", BillingCycle.Monthly,
                limits, start, end, planA.Name, autoRenew: true);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            // Unpaid initial invoice created while on Plan A (captures IntendedBaseEntitlementId = E1)
            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.InitialSubscription, "EGP",
                start, end, start.AddDays(7), "Initial A", null, $"c3i-{suffix}",
                [new DraftInvoiceLineItemInput("Plan A", "خطة أ", 1, 300m, 0m, planA.Id, priceA.Id)]));
            var oldInv = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

            // Plan changes to Plan B before old invoice is paid -> CurrentEntitlementId rotates to E2
            await sender.Send(new ChangeTenantPlanCommand(tenant.Id, planB.Id, BillingCycle.Monthly));
            var rotatedSub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == sub.Id);

            var latePay = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                300m, "EGP", invoiceId: oldInv.Id, tenantSubscriptionId: sub.Id,
                manualPaymentMethod: ManualPaymentMethod.Cash);
            db.BillingPayments.Add(latePay);
            await db.SaveChangesAsync();

            tenantId = tenant.Id;
            subId = sub.Id;
            oldInvId = oldInv.Id;
            oldPayId = latePay.Id;
            planBEntitlementId = rotatedSub.CurrentEntitlementId;
            planBId = planB.Id;
        }

        using (var settleScope = _factory.Services.CreateScope())
        {
            var processor = settleScope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            var result = await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                oldPayId, VerifiedAmount: 300m, VerifiedCurrency: "EGP", ExternalPaymentId: $"LATE-INIT-{Guid.NewGuid():N}"[..16]));
            Assert.Equal(PaymentStatus.Succeeded, result.Status);
            Assert.NotNull(result.ReceiptId);
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sender = verifyScope.ServiceProvider.GetRequiredService<MediatR.ISender>();

            var oldInv = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == oldInvId);
            Assert.Equal(InvoiceStatus.Paid, oldInv.Status);
            Assert.Null(oldInv.FundedEntitlementId);

            var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Active, sub.Status);
            Assert.Equal(planBId, sub.PlanId);
            Assert.Equal(planBEntitlementId, sub.CurrentEntitlementId);

            var openDisc = await db.ReconciliationDiscrepancies
                .AsNoTracking()
                .Where(d => d.TenantId == tenantId && d.PaymentId == oldPayId && d.Status == ReconciliationDiscrepancyStatus.Open)
                .ToListAsync();
            Assert.Single(openDisc);
            Assert.Equal(ReconciliationDiscrepancyType.StatusMismatch, openDisc[0].DiscrepancyType);

            // Subsequent full refund of the stale invoice MUST NOT touch Plan B
            var refund = await sender.Send(new ExecuteRefundCommand(oldPayId, 300m, "Refund late initial", oldInvId));
            Assert.Equal(RefundStatus.Confirmed, refund.Status);

            var subAfterRefund = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Active, subAfterRefund.Status);
            Assert.Equal(planBId, subAfterRefund.PlanId);
            Assert.Equal(planBEntitlementId, subAfterRefund.CurrentEntitlementId);
            Assert.True(subAfterRefund.AutoRenew);
        }
    }

    [Fact]
    public async Task C3_LateSettlement_OfStaleRenewalInvoice_DoesNotExtendOrRotateNewerEntitlement()
    {
        Guid tenantId;
        Guid subId;
        Guid staleRenInvId;
        Guid staleRenPayId;
        Guid currentEntitlementAfterChange;
        DateTime endDateAfterChange;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var tenant = Tenant.Create($"C3Ren {suffix}", $"c3ren-{suffix}", $"c3ren-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(2, 10, 5, 10, 5, 10, 50, 100, 20);
            var planA = Plan.Create($"C3RenPlanA {suffix}", "Plan A", limits, isActive: true);
            var priceA = planA.AddPrice(BillingCycle.Monthly, 400m, "EGP");
            var planB = Plan.Create($"C3RenPlanB {suffix}", "Plan B", limits, isActive: true);
            var priceB = planB.AddPrice(BillingCycle.Monthly, 700m, "EGP");

            db.Tenants.Add(tenant);
            db.Plans.AddRange(planA, planB);
            await db.SaveChangesAsync();

            var start = DateTime.UtcNow;
            var end = TenantSubscription.AddBillingCycle(start, BillingCycle.Monthly);
            var sub = TenantSubscription.CreateActive(
                tenant.Id, planA.Id, priceA.Id, priceA.Amount, "EGP", BillingCycle.Monthly,
                limits, start, end, planA.Name, autoRenew: true);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            // Issue unpaid renewal invoice for Plan A (captures IntendedBaseEntitlementId = E1)
            var renInv = await sender.Send(new ProcessSubscriptionRenewalBillingCommand(sub.Id, EnterGraceIfDue: false));

            // Plan changes to Plan B before renewal invoice is paid -> CurrentEntitlementId rotates to E2
            await sender.Send(new ChangeTenantPlanCommand(tenant.Id, planB.Id, BillingCycle.Monthly));
            var subNow = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == sub.Id);

            var stalePay = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                400m, "EGP", invoiceId: renInv.Id, tenantSubscriptionId: sub.Id,
                manualPaymentMethod: ManualPaymentMethod.BankTransfer);
            db.BillingPayments.Add(stalePay);
            await db.SaveChangesAsync();

            tenantId = tenant.Id;
            subId = sub.Id;
            staleRenInvId = renInv.Id;
            staleRenPayId = stalePay.Id;
            currentEntitlementAfterChange = subNow.CurrentEntitlementId;
            endDateAfterChange = subNow.EndDate;
        }

        using (var settleScope = _factory.Services.CreateScope())
        {
            var processor = settleScope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            var result = await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                staleRenPayId, VerifiedAmount: 400m, VerifiedCurrency: "EGP", ExternalPaymentId: $"STALE-REN-{Guid.NewGuid():N}"[..16]));
            Assert.Equal(PaymentStatus.Succeeded, result.Status);
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(currentEntitlementAfterChange, sub.CurrentEntitlementId);
            Assert.Equal(endDateAfterChange, sub.EndDate);

            var inv = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == staleRenInvId);
            Assert.Equal(InvoiceStatus.Paid, inv.Status);
            Assert.Null(inv.FundedEntitlementId);

            Assert.Equal(1, await db.ReconciliationDiscrepancies.CountAsync(
                d => d.TenantId == tenantId && d.PaymentId == staleRenPayId && d.Status == ReconciliationDiscrepancyStatus.Open));
        }
    }

    [Fact]
    public async Task C3_LateSettlement_OfStaleUpgradeInvoice_DoesNotApplyUpgradeOrRotateNewerEntitlement()
    {
        Guid tenantId;
        Guid subId;
        int planAId;
        Guid staleUpgInvId;
        Guid staleUpgPayId;
        Guid entitlementAfterManualRenew;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var tenant = Tenant.Create($"C3Upg {suffix}", $"c3upg-{suffix}", $"c3upg-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(2, 10, 5, 10, 5, 10, 50, 100, 20);
            var planA = Plan.Create($"C3UpgPlanA {suffix}", "Plan A", limits, isActive: true);
            var priceA = planA.AddPrice(BillingCycle.Monthly, 300m, "EGP");
            var planB = Plan.Create($"C3UpgPlanB {suffix}", "Plan B", limits, isActive: true);
            var priceB = planB.AddPrice(BillingCycle.Monthly, 800m, "EGP");

            db.Tenants.Add(tenant);
            db.Plans.AddRange(planA, planB);
            await db.SaveChangesAsync();

            var start = DateTime.UtcNow;
            var end = TenantSubscription.AddBillingCycle(start, BillingCycle.Monthly);
            var sub = TenantSubscription.CreateActive(
                tenant.Id, planA.Id, priceA.Id, priceA.Amount, "EGP", BillingCycle.Monthly,
                limits, start, end, planA.Name, autoRenew: true);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            // Create unpaid upgrade invoice to Plan B (captures IntendedBaseEntitlementId = E1)
            var upgInv = await sender.Send(new InitiatePaidUpgradeCommand(sub.Id, planB.Id, priceB.Id));

            // Manual renewal rotates CurrentEntitlementId to E2 while upgrade invoice is unpaid
            await sender.Send(new RenewTenantSubscriptionCommand(
                tenant.Id,
                RenewalMode: RenewalMode.KeepExistingTerms,
                ExpectedConcurrencyStamp: sub.ConcurrencyStamp));
            var subNow = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == sub.Id);

            var stalePay = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                800m, "EGP", invoiceId: upgInv.Id, tenantSubscriptionId: sub.Id,
                manualPaymentMethod: ManualPaymentMethod.Cash);
            db.BillingPayments.Add(stalePay);
            await db.SaveChangesAsync();

            tenantId = tenant.Id;
            subId = sub.Id;
            planAId = planA.Id;
            staleUpgInvId = upgInv.Id;
            staleUpgPayId = stalePay.Id;
            entitlementAfterManualRenew = subNow.CurrentEntitlementId;
        }

        using (var settleScope = _factory.Services.CreateScope())
        {
            var processor = settleScope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            var result = await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(
                staleUpgPayId, VerifiedAmount: 800m, VerifiedCurrency: "EGP", ExternalPaymentId: $"STALE-UPG-{Guid.NewGuid():N}"[..16]));
            Assert.Equal(PaymentStatus.Succeeded, result.Status);
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(planAId, sub.PlanId);
            Assert.Equal(entitlementAfterManualRenew, sub.CurrentEntitlementId);

            var inv = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == staleUpgInvId);
            Assert.Equal(InvoiceStatus.Paid, inv.Status);
            Assert.Null(inv.FundedEntitlementId);

            Assert.Equal(1, await db.ReconciliationDiscrepancies.CountAsync(
                d => d.TenantId == tenantId && d.PaymentId == staleUpgPayId && d.Status == ReconciliationDiscrepancyStatus.Open));
        }
    }

    [Fact]
    public async Task C3_LateSettlement_ViaAccountCreditsAfterEntitlementRotation_PreservesNewerEntitlementAndFlagsReconciliation()
    {
        Guid tenantId;
        Guid subId;
        Guid staleInvId;
        Guid newerEntitlementId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var tenant = Tenant.Create($"C3Cred {suffix}", $"c3cred-{suffix}", $"c3cred-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(2, 10, 5, 10, 5, 10, 50, 100, 20);
            var planA = Plan.Create($"C3CredA {suffix}", "Plan A", limits, isActive: true);
            var priceA = planA.AddPrice(BillingCycle.Monthly, 350m, "EGP");
            var planB = Plan.Create($"C3CredB {suffix}", "Plan B", limits, isActive: true);
            var priceB = planB.AddPrice(BillingCycle.Monthly, 650m, "EGP");

            db.Tenants.Add(tenant);
            db.Plans.AddRange(planA, planB);
            await db.SaveChangesAsync();

            var start = DateTime.UtcNow;
            var end = TenantSubscription.AddBillingCycle(start, BillingCycle.Monthly);
            var sub = TenantSubscription.CreateActive(
                tenant.Id, planA.Id, priceA.Id, priceA.Amount, "EGP", BillingCycle.Monthly,
                limits, start, end, planA.Name, autoRenew: true);
            db.TenantSubscriptions.Add(sub);

            var creditBal = TenantAccountCreditBalance.Create(tenant.Id, BillingEnvironment.Test, "EGP");
            var creditEntry = creditBal.Credit(500m, AccountCreditSourceType.AdminCompensation, "Seed credit", "admin");
            db.TenantAccountCreditBalances.Add(creditBal);
            db.TenantAccountCreditLedgerEntries.Add(creditEntry);
            await db.SaveChangesAsync();

            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.InitialSubscription, "EGP",
                start, end, start.AddDays(7), "Initial", null, $"c3cr-{suffix}",
                [new DraftInvoiceLineItemInput("Plan A", "خطة أ", 1, 350m, 0m, planA.Id, priceA.Id)]));
            var staleInv = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

            await sender.Send(new ChangeTenantPlanCommand(tenant.Id, planB.Id, BillingCycle.Monthly));
            var subNow = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == sub.Id);

            tenantId = tenant.Id;
            subId = sub.Id;
            staleInvId = staleInv.Id;
            newerEntitlementId = subNow.CurrentEntitlementId;
        }

        using (var applyScope = _factory.Services.CreateScope())
        {
            var sender = applyScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var invDto = await sender.Send(new ApplyAccountCreditsToInvoiceCommand(staleInvId, 350m, $"c3cred-apply-{Guid.NewGuid():N}"));
            Assert.Equal(InvoiceStatus.Paid, invDto.Status);
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var inv = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == staleInvId);
            Assert.Null(inv.FundedEntitlementId);

            var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(newerEntitlementId, sub.CurrentEntitlementId);

            Assert.Equal(1, await db.ReconciliationDiscrepancies.CountAsync(
                d => d.TenantId == tenantId && d.Status == ReconciliationDiscrepancyStatus.Open && d.DiscrepancyType == ReconciliationDiscrepancyType.StatusMismatch));
        }
    }

    [Fact]
    public async Task C3_LegacyInvoiceWithoutIntendedBaseEntitlementId_AndDuplicateConfirmation_AreSafeAndIdempotent()
    {
        Guid tenantId;
        Guid subId;
        Guid legacyInvId;
        Guid payId;
        DateTime originalEndDate;
        Guid originalEntitlementId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var tenant = Tenant.Create($"C3Leg {suffix}", $"c3leg-{suffix}", $"c3leg-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(2, 10, 5, 10, 5, 10, 50, 100, 20);
            var plan = Plan.Create($"C3LegPlan {suffix}", "Plan", limits, isActive: true);
            db.Tenants.Add(tenant);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var start = DateTime.UtcNow;
            var end = TenantSubscription.AddBillingCycle(start, BillingCycle.Monthly);
            var sub = TenantSubscription.CreateActive(
                tenant.Id, plan.Id, null, 250m, "EGP", BillingCycle.Monthly,
                limits, start, end, plan.Name, autoRenew: true);
            db.TenantSubscriptions.Add(sub);

            // Legacy issued invoice bypassing IntendedBaseEntitlementId (remains null)
            var legacyInv = BillingInvoice.CreateDraft(
                tenant.Id, $"INV-LEG-{suffix}", tenant.Name, BillingEnvironment.Test,
                BillingWorkflowType.Manual, "EGP", sub.Id, plan.Name, start, end,
                purpose: InvoicePurpose.SubscriptionRenewal);
            legacyInv.AddLineItem("Legacy", "قديم", 1, 250m, 0m, 0m);
            legacyInv.IssueOfficial($"INV-LEG-{suffix}", DateTime.UtcNow, DateTime.UtcNow.AddDays(7), 7, 1, "admin",
                "Taboor", "طابور", null, null, null, null, null, null);
            db.BillingInvoices.Add(legacyInv);

            var pay = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                250m, "EGP", invoiceId: legacyInv.Id, tenantSubscriptionId: sub.Id,
                manualPaymentMethod: ManualPaymentMethod.Cash);
            db.BillingPayments.Add(pay);
            await db.SaveChangesAsync();

            tenantId = tenant.Id;
            subId = sub.Id;
            legacyInvId = legacyInv.Id;
            payId = pay.Id;
            originalEndDate = sub.EndDate;
            originalEntitlementId = sub.CurrentEntitlementId;
        }

        using (var settleScope1 = _factory.Services.CreateScope())
        {
            var processor = settleScope1.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            var r1 = await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(payId, VerifiedAmount: 250m, VerifiedCurrency: "EGP"));
            Assert.Equal(PaymentStatus.Succeeded, r1.Status);
            Assert.False(r1.AlreadyConfirmed);
        }

        using (var settleScope2 = _factory.Services.CreateScope())
        {
            var processor = settleScope2.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            var r2 = await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(payId, VerifiedAmount: 250m, VerifiedCurrency: "EGP"));
            Assert.Equal(PaymentStatus.Succeeded, r2.Status);
            Assert.True(r2.AlreadyConfirmed);
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var inv = await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == legacyInvId);
            Assert.Null(inv.IntendedBaseEntitlementId);
            Assert.Null(inv.FundedEntitlementId);

            var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(originalEntitlementId, sub.CurrentEntitlementId);
            Assert.Equal(originalEndDate, sub.EndDate);

            // Idempotent discrepancy creation (only 1 open discrepancy)
            Assert.Equal(1, await db.ReconciliationDiscrepancies.CountAsync(
                d => d.TenantId == tenantId && d.PaymentId == payId && d.Status == ReconciliationDiscrepancyStatus.Open));
        }
    }

    [Fact]
    public async Task C3_ConcurrentPlanChangeAndLatePaymentConfirmation_NeverMisbindsEntitlement()
    {
        Guid tenantId;
        Guid subId;
        Guid oldInvId;
        Guid oldPayId;
        int planBId;
        Guid initialEntitlementId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var tenant = Tenant.Create($"C3Conc {suffix}", $"c3conc-{suffix}", $"c3conc-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(2, 10, 5, 10, 5, 10, 50, 100, 20);
            var planA = Plan.Create($"C3ConcA {suffix}", "Plan A", limits, isActive: true);
            var priceA = planA.AddPrice(BillingCycle.Monthly, 300m, "EGP");
            var planB = Plan.Create($"C3ConcB {suffix}", "Plan B", limits, isActive: true);
            var priceB = planB.AddPrice(BillingCycle.Monthly, 600m, "EGP");
            db.Tenants.Add(tenant);
            db.Plans.AddRange(planA, planB);
            await db.SaveChangesAsync();

            var start = DateTime.UtcNow;
            var end = TenantSubscription.AddBillingCycle(start, BillingCycle.Monthly);
            var sub = TenantSubscription.CreateActive(
                tenant.Id, planA.Id, priceA.Id, priceA.Amount, "EGP", BillingCycle.Monthly,
                limits, start, end, planA.Name, autoRenew: true);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.InitialSubscription, "EGP",
                start, end, start.AddDays(7), "Initial", null, $"c3cc-{suffix}",
                [new DraftInvoiceLineItemInput("Plan A", "أ", 1, 300m, 0m, planA.Id, priceA.Id)]));
            var inv = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

            var pay = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                300m, "EGP", invoiceId: inv.Id, tenantSubscriptionId: sub.Id,
                manualPaymentMethod: ManualPaymentMethod.Cash);
            db.BillingPayments.Add(pay);
            await db.SaveChangesAsync();

            tenantId = tenant.Id;
            subId = sub.Id;
            oldInvId = inv.Id;
            oldPayId = pay.Id;
            planBId = planB.Id;
            initialEntitlementId = sub.CurrentEntitlementId;
        }

        using var barrier = new Barrier(2);
        var planTask = Task.Run(async () =>
        {
            using var s = _factory.Services.CreateScope();
            var sender = s.ServiceProvider.GetRequiredService<MediatR.ISender>();
            barrier.SignalAndWait();
            await sender.Send(new ChangeTenantPlanCommand(tenantId, planBId, BillingCycle.Monthly));
        });
        var payTask = Task.Run(async () =>
        {
            using var s = _factory.Services.CreateScope();
            var processor = s.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            barrier.SignalAndWait();
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(oldPayId, VerifiedAmount: 300m, VerifiedCurrency: "EGP"));
        });

        await Task.WhenAll(planTask, payTask);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalSub = await verifyDb.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        var finalInv = await verifyDb.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == oldInvId);

        Assert.Equal(planBId, finalSub.PlanId);
        Assert.NotEqual(initialEntitlementId, finalSub.CurrentEntitlementId);
        // Critical invariant: old invoice can NEVER be bound to the newer Plan B entitlement!
        Assert.NotEqual(finalSub.CurrentEntitlementId, finalInv.FundedEntitlementId);
    }

    [Fact]
    public async Task H4_SplitPayments_LostFullDisputeOnOneHalf_PreservesAccess_UntilSecondHalfReversed()
    {
        Guid subId;
        Guid invId;
        Guid pay1Id;
        Guid pay2Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var tenant = Tenant.Create($"H4Split {suffix}", $"h4split-{suffix}", $"h4split-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(2, 10, 5, 10, 5, 10, 50, 100, 20);
            var plan = Plan.Create($"H4SplitPlan {suffix}", "Plan", limits, isActive: true);
            var price = plan.AddPrice(BillingCycle.Monthly, 1000m, "EGP");
            db.Tenants.Add(tenant);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var start = DateTime.UtcNow;
            var end = TenantSubscription.AddBillingCycle(start, BillingCycle.Monthly);
            var sub = TenantSubscription.CreateActive(
                tenant.Id, plan.Id, price.Id, 1000m, "EGP", BillingCycle.Monthly,
                limits, start, end, plan.Name, autoRenew: true);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.InitialSubscription, "EGP",
                start, end, start.AddDays(7), "Split 1000", null, $"h4sp-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "خطة", 1, 1000m, 0m, plan.Id, price.Id)]));
            var inv = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

            var p1 = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                500m, "EGP", invoiceId: inv.Id, tenantSubscriptionId: sub.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            var p2 = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                500m, "EGP", invoiceId: inv.Id, tenantSubscriptionId: sub.Id, manualPaymentMethod: ManualPaymentMethod.BankTransfer);
            db.BillingPayments.AddRange(p1, p2);
            await db.SaveChangesAsync();

            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(p1.Id, VerifiedAmount: 500m, VerifiedCurrency: "EGP"));
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(p2.Id, VerifiedAmount: 500m, VerifiedCurrency: "EGP"));

            subId = sub.Id;
            invId = inv.Id;
            pay1Id = p1.Id;
            pay2Id = p2.Id;
        }

        // Lost full dispute on P1 (500 EGP of 1000 EGP) -> MUST preserve active subscription
        using (var dispScope = _factory.Services.CreateScope())
        {
            var sender = dispScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = dispScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var disp = await sender.Send(new OpenPaymentDisputeCommand(pay1Id, $"CB-SPLIT-{Guid.NewGuid():N}"[..16], 500m, 25m, "Dispute P1"));
            await sender.Send(new ResolvePaymentDisputeCommand(disp.Id, Won: false, "Lost P1"));

            var subAfterP1 = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Active, subAfterP1.Status);
            Assert.True(subAfterP1.AutoRenew);

            var audit = await db.AuditLogs.AsNoTracking().FirstAsync(a => a.EntityId == disp.Id.ToString() && a.Action == Taboor_Application.Features.History.Registry.HistoryEventKeys.BillingDisputeResolved);
            Assert.Contains("WithheldPartialFundingReversal", audit.NewValuesJson);
        }

        // Now full confirmed refund on P2 (remaining 500 EGP) -> total reversal = 1000 EGP -> MUST terminate entitlement
        using (var refScope = _factory.Services.CreateScope())
        {
            var sender = refScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = refScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var r2 = await sender.Send(new ExecuteRefundCommand(pay2Id, 500m, "Refund P2", invId));
            Assert.Equal(RefundStatus.Confirmed, r2.Status);

            var subAfterP2 = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Canceled, subAfterP2.Status);
            Assert.False(subAfterP2.AutoRenew);
        }
    }

    [Fact]
    public async Task H4_MixedCreditAndPaymentFunding_FullReversalOfPaymentOnly_PreservesAccess()
    {
        Guid subId;
        Guid invId;
        Guid payId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var tenant = Tenant.Create($"H4Mix {suffix}", $"h4mix-{suffix}", $"h4mix-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(2, 10, 5, 10, 5, 10, 50, 100, 20);
            var plan = Plan.Create($"H4MixPlan {suffix}", "Plan", limits, isActive: true);
            var price = plan.AddPrice(BillingCycle.Monthly, 1000m, "EGP");
            db.Tenants.Add(tenant);
            db.Plans.Add(plan);

            var creditBal = TenantAccountCreditBalance.Create(tenant.Id, BillingEnvironment.Test, "EGP");
            var creditEntry = creditBal.Credit(400m, AccountCreditSourceType.AdminCompensation, "Seed credit", "admin");
            db.TenantAccountCreditBalances.Add(creditBal);
            db.TenantAccountCreditLedgerEntries.Add(creditEntry);
            await db.SaveChangesAsync();

            var start = DateTime.UtcNow;
            var end = TenantSubscription.AddBillingCycle(start, BillingCycle.Monthly);
            var sub = TenantSubscription.CreateActive(
                tenant.Id, plan.Id, price.Id, 1000m, "EGP", BillingCycle.Monthly,
                limits, start, end, plan.Name, autoRenew: true);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.InitialSubscription, "EGP",
                start, end, start.AddDays(7), "Mix 1000", null, $"h4mx-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "خطة", 1, 1000m, 0m, plan.Id, price.Id)]));
            var inv = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

            // 400 EGP credit + 600 EGP cash payment
            await sender.Send(new ApplyAccountCreditsToInvoiceCommand(inv.Id, 400m, $"mix-cred-{suffix}"));

            var pay = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                600m, "EGP", invoiceId: inv.Id, tenantSubscriptionId: sub.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            db.BillingPayments.Add(pay);
            await db.SaveChangesAsync();

            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(pay.Id, VerifiedAmount: 600m, VerifiedCurrency: "EGP"));

            subId = sub.Id;
            invId = inv.Id;
            payId = pay.Id;
        }

        using (var testScope = _factory.Services.CreateScope())
        {
            var sender = testScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = testScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var refund = await sender.Send(new ExecuteRefundCommand(payId, 600m, "Refund cash portion", invId));
            Assert.Equal(RefundStatus.Confirmed, refund.Status);

            var disp = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-MIX-{Guid.NewGuid():N}"[..16], 600m, 10m, "Dispute cash portion"));
            await sender.Send(new ResolvePaymentDisputeCommand(disp.Id, Won: false, "Lost dispute on cash portion"));

            // 400 EGP account credit still funds the invoice -> access MUST remain Active
            var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Active, sub.Status);
            Assert.True(sub.AutoRenew);
        }
    }

    [Fact]
    public async Task H4_OverlappingRefundAndDisputeEvidence_DoesNotDoubleCountReversedFunds()
    {
        // (a) P1=500 gets BOTH 500 confirmed refund AND 500 lost dispute while P2=500 is intact -> total reversal = 500 < 1000
        // (b) Single P=1000 gets 500 partial refund AND 500 partial lost dispute -> total reversal = 500 < 1000
        Guid subAId;
        Guid invAId;
        Guid payA1Id;
        Guid subBId;
        Guid invBId;
        Guid payBId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var limits = new PlanResourceLimits(2, 10, 5, 10, 5, 10, 50, 100, 20);
            var plan = Plan.Create($"H4OvPlan {suffix}", "Plan", limits, isActive: true);
            var price = plan.AddPrice(BillingCycle.Monthly, 1000m, "EGP");
            var tenantA = Tenant.Create($"H4OvA {suffix}", $"h4ova-{suffix}", $"h4ova-{suffix}@taboor.test", "01012345678");
            var tenantB = Tenant.Create($"H4OvB {suffix}", $"h4ovb-{suffix}", $"h4ovb-{suffix}@taboor.test", "01012345679");
            tenantA.Activate();
            tenantB.Activate();
            db.Plans.Add(plan);
            db.Tenants.AddRange(tenantA, tenantB);
            await db.SaveChangesAsync();

            var start = DateTime.UtcNow;
            var end = TenantSubscription.AddBillingCycle(start, BillingCycle.Monthly);
            var subA = TenantSubscription.CreateActive(tenantA.Id, plan.Id, price.Id, 1000m, "EGP", BillingCycle.Monthly, limits, start, end, plan.Name, true);
            var subB = TenantSubscription.CreateActive(tenantB.Id, plan.Id, price.Id, 1000m, "EGP", BillingCycle.Monthly, limits, start, end, plan.Name, true);
            db.TenantSubscriptions.AddRange(subA, subB);
            await db.SaveChangesAsync();

            var dA = await sender.Send(new CreateDraftInvoiceCommand(
                tenantA.Id, subA.Id, BillingWorkflowType.Manual, InvoicePurpose.InitialSubscription, "EGP",
                start, end, start.AddDays(7), "OvA", null, $"ova-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "أ", 1, 1000m, 0m, plan.Id, price.Id)]));
            var iA = await sender.Send(new IssueInvoiceCommand(dA.Id, dA.ConcurrencyStamp));

            var dB = await sender.Send(new CreateDraftInvoiceCommand(
                tenantB.Id, subB.Id, BillingWorkflowType.Manual, InvoicePurpose.InitialSubscription, "EGP",
                start, end, start.AddDays(7), "OvB", null, $"ovb-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "ب", 1, 1000m, 0m, plan.Id, price.Id)]));
            var iB = await sender.Send(new IssueInvoiceCommand(dB.Id, dB.ConcurrencyStamp));

            var pA1 = BillingPayment.CreatePending(tenantA.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual, 500m, "EGP", invoiceId: iA.Id, tenantSubscriptionId: subA.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            var pA2 = BillingPayment.CreatePending(tenantA.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual, 500m, "EGP", invoiceId: iA.Id, tenantSubscriptionId: subA.Id, manualPaymentMethod: ManualPaymentMethod.BankTransfer);
            var pB = BillingPayment.CreatePending(tenantB.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual, 1000m, "EGP", invoiceId: iB.Id, tenantSubscriptionId: subB.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            db.BillingPayments.AddRange(pA1, pA2, pB);
            await db.SaveChangesAsync();

            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(pA1.Id, VerifiedAmount: 500m, VerifiedCurrency: "EGP"));
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(pA2.Id, VerifiedAmount: 500m, VerifiedCurrency: "EGP"));
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(pB.Id, VerifiedAmount: 1000m, VerifiedCurrency: "EGP"));

            subAId = subA.Id; invAId = iA.Id; payA1Id = pA1.Id;
            subBId = subB.Id; invBId = iB.Id; payBId = pB.Id;
        }

        using (var execScope = _factory.Services.CreateScope())
        {
            var sender = execScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = execScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // Case (a): refund 500 + explicitly overlapping lost dispute 500 on same pA1
            var refA = await sender.Send(new ExecuteRefundCommand(payA1Id, 500m, "Refund pA1", invAId));
            var dispA = await sender.Send(new OpenPaymentDisputeCommand(payA1Id, $"CB-OVA-{Guid.NewGuid():N}"[..16], 500m, 10m, "Dispute pA1"));
            await sender.Send(new ResolvePaymentDisputeCommand(
                dispA.Id,
                Won: false,
                AdminNotes: "Lost pA1 (overlaps confirmed refund)",
                ReversalAccountingMode: DisputeReversalAccountingMode.OverlapsExistingReversal,
                OverlappingRefundId: refA.Id,
                EvidenceSource: DisputeAccountingEvidenceSource.ProviderSettlementReport,
                EvidenceReference: "STL-OVL-A-2026-01",
                Justification: "Settlement report confirms chargeback duplicates refund A1."));

            var finalSubA = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subAId);
            Assert.Equal(SubscriptionStatus.Active, finalSubA.Status);
            Assert.True(finalSubA.AutoRenew);

            // Case (b): 500 partial refund + explicitly overlapping 500 lost partial dispute on same pB=1000
            var refB = await sender.Send(new ExecuteRefundCommand(payBId, 500m, "Partial refund pB", invBId));
            var dispB = await sender.Send(new OpenPaymentDisputeCommand(payBId, $"CB-OVB-{Guid.NewGuid():N}"[..16], 500m, 10m, "Partial dispute pB"));
            await sender.Send(new ResolvePaymentDisputeCommand(
                dispB.Id,
                Won: false,
                AdminNotes: "Lost partial pB (overlaps confirmed refund)",
                ReversalAccountingMode: DisputeReversalAccountingMode.OverlapsExistingReversal,
                OverlappingRefundId: refB.Id,
                EvidenceSource: DisputeAccountingEvidenceSource.ProviderSettlementReport,
                EvidenceReference: "STL-OVL-B-2026-01",
                Justification: "Settlement report confirms partial chargeback duplicates partial refund B."));

            var finalSubB = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subBId);
            Assert.Equal(SubscriptionStatus.Active, finalSubB.Status);
            Assert.True(finalSubB.AutoRenew);
        }
    }

    [Fact]
    public async Task H4_MultiInvoicePaymentAllocation_LostDisputeEvaluatesActualNetInvoiceFunding()
    {
        Guid subId;
        Guid payId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var tenant = Tenant.Create($"H4Multi {suffix}", $"h4multi-{suffix}", $"h4multi-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(2, 10, 5, 10, 5, 10, 50, 100, 20);
            var plan = Plan.Create($"H4MultiPlan {suffix}", "Plan", limits, isActive: true);
            var price = plan.AddPrice(BillingCycle.Monthly, 600m, "EGP");
            db.Tenants.Add(tenant);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var start = DateTime.UtcNow;
            var end = TenantSubscription.AddBillingCycle(start, BillingCycle.Monthly);
            var sub = TenantSubscription.CreateActive(tenant.Id, plan.Id, price.Id, 600m, "EGP", BillingCycle.Monthly, limits, start, end, plan.Name, true);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            // I1 = 400 (E1)
            var d1 = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.InitialSubscription, "EGP",
                start, end, start.AddDays(7), "I1", null, $"h4m1-{suffix}",
                [new DraftInvoiceLineItemInput("P1", "1", 1, 400m, 0m, plan.Id, price.Id)]));
            var i1 = await sender.Send(new IssueInvoiceCommand(d1.Id, d1.ConcurrencyStamp));

            var pay = BillingPayment.CreatePending(
                tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual,
                1000m, "EGP", invoiceId: i1.Id, tenantSubscriptionId: sub.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            pay.MarkSucceeded($"MULTI-H4-{suffix}");

            var trackedI1 = await db.BillingInvoices.FirstAsync(i => i.Id == i1.Id);
            var trackedSub = await db.TenantSubscriptions.FirstAsync(s => s.Id == sub.Id);
            var a1 = pay.AllocateToInvoice(trackedI1, 400m, "admin");
            trackedI1.BindFundedEntitlement(trackedSub.CurrentEntitlementId);
            db.BillingPayments.Add(pay);
            db.BillingPaymentAllocations.Add(a1);
            await db.SaveChangesAsync();

            // Rotate to E2 and create I2 = 600 allocated from the same payment (remaining 600 EGP)
            var d2 = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.SubscriptionRenewal, "EGP",
                end, end.AddMonths(1), end.AddDays(7), "I2", null, $"h4m2-{suffix}",
                [new DraftInvoiceLineItemInput("P2", "2", 1, 600m, 0m, plan.Id, price.Id)]));
            var i2 = await sender.Send(new IssueInvoiceCommand(d2.Id, d2.ConcurrencyStamp));

            var trackedI2 = await db.BillingInvoices.FirstAsync(i => i.Id == i2.Id);
            var a2 = pay.AllocateToInvoice(trackedI2, 600m, "admin");
            await BillingEntitlementTerminationHelper.BindSubscriptionEntitlementOnInvoicePaidAsync(db, trackedI2, "admin", CancellationToken.None, pay.Id, pay.GatewayKey);
            db.BillingPaymentAllocations.Add(a2);
            await db.SaveChangesAsync();

            subId = sub.Id;
            payId = pay.Id;
        }

        // Partial lost dispute of 500 on 1000 EGP payment: otherPortion=400 -> disputeReversalOnI2 = 500 - 400 = 100 < 600 -> E2 preserved!
        using (var dispScope1 = _factory.Services.CreateScope())
        {
            var sender = dispScope1.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = dispScope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dPartial = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-MP-{Guid.NewGuid():N}"[..16], 500m, 10m, "Partial multi-inv dispute"));
            await sender.Send(new ResolvePaymentDisputeCommand(dPartial.Id, Won: false, "Lost 500"));

            var sub1 = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Active, sub1.Status);
            Assert.True(sub1.AutoRenew);
        }

        // Full lost dispute of 1000 on 1000 EGP payment: otherPortion=400 -> disputeReversalOnI2 = 1000 - 400 = 600 == I2.Total -> E2 terminated!
        using (var dispScope2 = _factory.Services.CreateScope())
        {
            var sender = dispScope2.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = dispScope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dFull = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-MF-{Guid.NewGuid():N}"[..16], 1000m, 25m, "Full multi-inv dispute"));
            await sender.Send(new ResolvePaymentDisputeCommand(dFull.Id, Won: false, "Lost 1000"));

            var sub2 = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Canceled, sub2.Status);
            Assert.False(sub2.AutoRenew);
        }
    }

    [Fact]
    public async Task H4_Round03_TwoIndependentLostDisputes_OnSinglePayment_AccumulateAndTerminateEntitlement()
    {
        var (_, _, _, _, subId, _, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var d1 = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-IND1-{Guid.NewGuid():N}"[..16], 50m, 5m, "First 50 EGP chargeback"));
        await sender.Send(new ResolvePaymentDisputeCommand(
            d1.Id, Won: false, "Lost 50 #1", DisputeReversalAccountingMode.Independent,
            EvidenceSource: DisputeAccountingEvidenceSource.BankChargebackNotice,
            EvidenceReference: "BCN-IND1-2026-001",
            Justification: "First cardholder dispute ARN on initial 50 EGP."));

        var subAfterFirst = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, subAfterFirst.Status);
        Assert.True(subAfterFirst.AutoRenew);

        var d2 = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-IND2-{Guid.NewGuid():N}"[..16], 50m, 5m, "Second 50 EGP chargeback"));
        await sender.Send(new ResolvePaymentDisputeCommand(
            d2.Id, Won: false, "Lost 50 #2", DisputeReversalAccountingMode.Independent,
            EvidenceSource: DisputeAccountingEvidenceSource.BankChargebackNotice,
            EvidenceReference: "BCN-IND2-2026-002",
            Justification: "Separate cardholder dispute ARN on second 50 EGP."));

        var subAfterSecond = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Canceled, subAfterSecond.Status);
        Assert.False(subAfterSecond.AutoRenew);
    }

    [Fact]
    public async Task H4_Round03_IndependentRefundAndLostDispute_OnSinglePayment_AccumulateAndTerminateEntitlement()
    {
        var (_, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var refund = await sender.Send(new ExecuteRefundCommand(payId, 40m, "Partial refund 40", invId));
        Assert.Equal(RefundStatus.Confirmed, refund.Status);

        var subAfterRefund = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, subAfterRefund.Status);

        var disp = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-MIXIND-{Guid.NewGuid():N}"[..16], 60m, 5m, "Independent 60 EGP chargeback"));
        await sender.Send(new ResolvePaymentDisputeCommand(
            disp.Id, Won: false, "Lost independent 60", DisputeReversalAccountingMode.Independent,
            EvidenceSource: DisputeAccountingEvidenceSource.AcquirerLedgerReference,
            EvidenceReference: "ACQ-MIX-2026-060",
            Justification: "Acquirer ledger shows 60 EGP chargeback debited separately from 40 EGP refund."));

        var subAfterDispute = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Canceled, subAfterDispute.Status);
        Assert.False(subAfterDispute.AutoRenew);
    }

    [Fact]
    public async Task H4_Round03_ExplicitPartialOverlap_DeduplicatesOverlapAndPreservesAccess()
    {
        var (_, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var refund = await sender.Send(new ExecuteRefundCommand(payId, 40m, "Refund 40", invId));
        Assert.Equal(RefundStatus.Confirmed, refund.Status);

        // 60 EGP dispute where 40 EGP overlaps the confirmed refund -> net reversal = 40 + (60 - 40) = 60 < 100
        var disp = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-POVL-{Guid.NewGuid():N}"[..16], 60m, 5m, "Partially overlapping dispute"));
        await sender.Send(new ResolvePaymentDisputeCommand(
            disp.Id,
            Won: false,
            AdminNotes: "40 EGP overlaps prior refund",
            ReversalAccountingMode: DisputeReversalAccountingMode.OverlapsExistingReversal,
            OverlappingRefundId: refund.Id,
            OverlappingAmount: 40m,
            EvidenceSource: DisputeAccountingEvidenceSource.ProviderSettlementReport,
            EvidenceReference: "STL-POVL-2026-040",
            Justification: "Settlement report confirms 40 EGP of the 60 EGP dispute overlaps the earlier refund."));

        var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.True(sub.AutoRenew);
    }

    [Fact]
    public async Task H4_Round03_AmbiguousUnclassifiedReversals_WithholdTerminationAndCreateDiscrepancy()
    {
        // Case A: 40 EGP refund + 60 EGP Unclassified lost dispute -> ambiguous overlap -> withhold + StatusMismatch discrepancy
        var (tenantA, _, _, _, subAId, invAId, payAId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using (var scopeA = _factory.Services.CreateScope())
        {
            var sender = scopeA.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            await sender.Send(new ExecuteRefundCommand(payAId, 40m, "Refund 40", invAId));
            var dA = await sender.Send(new OpenPaymentDisputeCommand(payAId, $"CB-AMBA-{Guid.NewGuid():N}"[..16], 60m, 5m, "Unclassified 60"));
            await sender.Send(new ResolvePaymentDisputeCommand(dA.Id, Won: false, "Unclassified"));

            var subA = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subAId);
            Assert.Equal(SubscriptionStatus.Active, subA.Status);
            Assert.True(subA.AutoRenew);

            Assert.Equal(1, await db.ReconciliationDiscrepancies.CountAsync(
                x => x.TenantId == tenantA && x.Status == ReconciliationDiscrepancyStatus.Open && x.DiscrepancyType == ReconciliationDiscrepancyType.StatusMismatch));
        }

        // Case B: two Unclassified 50 EGP lost disputes -> ambiguous overlap -> withhold + StatusMismatch discrepancy
        var (tenantB, _, _, _, subBId, _, payBId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using (var scopeB = _factory.Services.CreateScope())
        {
            var sender = scopeB.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = scopeB.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var dB1 = await sender.Send(new OpenPaymentDisputeCommand(payBId, $"CB-AMBB1-{Guid.NewGuid():N}"[..16], 50m, 5m, "Unclassified 50 #1"));
            await sender.Send(new ResolvePaymentDisputeCommand(dB1.Id, Won: false, "Unclassified #1"));

            var dB2 = await sender.Send(new OpenPaymentDisputeCommand(payBId, $"CB-AMBB2-{Guid.NewGuid():N}"[..16], 50m, 5m, "Unclassified 50 #2"));
            await sender.Send(new ResolvePaymentDisputeCommand(dB2.Id, Won: false, "Unclassified #2"));

            var subB = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subBId);
            Assert.Equal(SubscriptionStatus.Active, subB.Status);
            Assert.True(subB.AutoRenew);

            Assert.Equal(1, await db.ReconciliationDiscrepancies.CountAsync(
                x => x.TenantId == tenantB && x.Status == ReconciliationDiscrepancyStatus.Open && x.DiscrepancyType == ReconciliationDiscrepancyType.StatusMismatch));
        }
    }

    [Fact]
    public async Task H4_Round03_OverReversalExceedingPaymentAmount_CapsAtPaymentFundingAndFlagsAmountMismatch()
    {
        Guid tenantId;
        Guid subId;
        Guid invId;
        Guid pay1Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var processor = scope.ServiceProvider.GetRequiredService<IPaymentConfirmationProcessor>();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var tenant = Tenant.Create($"H4Over {suffix}", $"h4over-{suffix}", $"h4over-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(2, 10, 5, 10, 5, 10, 50, 100, 20);
            var plan = Plan.Create($"H4OverPlan {suffix}", "Plan", limits, isActive: true);
            var price = plan.AddPrice(BillingCycle.Monthly, 200m, "EGP");
            db.Tenants.Add(tenant);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var start = DateTime.UtcNow;
            var end = TenantSubscription.AddBillingCycle(start, BillingCycle.Monthly);
            var sub = TenantSubscription.CreateActive(tenant.Id, plan.Id, price.Id, 200m, "EGP", BillingCycle.Monthly, limits, start, end, plan.Name, true);
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            var draft = await sender.Send(new CreateDraftInvoiceCommand(
                tenant.Id, sub.Id, BillingWorkflowType.Manual, InvoicePurpose.InitialSubscription, "EGP",
                start, end, start.AddDays(7), "OverRev 200", null, $"h4ovr-{suffix}",
                [new DraftInvoiceLineItemInput("Plan", "خطة", 1, 200m, 0m, plan.Id, price.Id)]));
            var inv = await sender.Send(new IssueInvoiceCommand(draft.Id, draft.ConcurrencyStamp));

            var p1 = BillingPayment.CreatePending(tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual, 100m, "EGP", invoiceId: inv.Id, tenantSubscriptionId: sub.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
            var p2 = BillingPayment.CreatePending(tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual, 100m, "EGP", invoiceId: inv.Id, tenantSubscriptionId: sub.Id, manualPaymentMethod: ManualPaymentMethod.BankTransfer);
            db.BillingPayments.AddRange(p1, p2);
            await db.SaveChangesAsync();

            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(p1.Id, VerifiedAmount: 100m, VerifiedCurrency: "EGP"));
            await processor.ConfirmPaymentAsync(new PaymentConfirmationRequest(p2.Id, VerifiedAmount: 100m, VerifiedCurrency: "EGP"));

            tenantId = tenant.Id;
            subId = sub.Id;
            invId = inv.Id;
            pay1Id = p1.Id;
        }

        using (var execScope = _factory.Services.CreateScope())
        {
            var sender = execScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = execScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // P1=100 gets 60 refund + 60 Independent dispute = 120 > 100 -> capped at 100 (never spills into P2=100)
            await sender.Send(new ExecuteRefundCommand(pay1Id, 60m, "Refund 60 on P1", invId));
            var disp = await sender.Send(new OpenPaymentDisputeCommand(pay1Id, $"CB-OVR-{Guid.NewGuid():N}"[..16], 60m, 5m, "Independent 60 on P1"));
            await sender.Send(new ResolvePaymentDisputeCommand(
                disp.Id, Won: false, "Lost 60", DisputeReversalAccountingMode.Independent,
                EvidenceSource: DisputeAccountingEvidenceSource.BankChargebackNotice,
                EvidenceReference: "BCN-OVR-2026-060",
                Justification: "Bank notice shows separate 60 EGP chargeback debit."));

            var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Active, sub.Status);
            Assert.True(sub.AutoRenew);

            Assert.Equal(1, await db.ReconciliationDiscrepancies.CountAsync(
                x => x.TenantId == tenantId && x.PaymentId == pay1Id && x.Status == ReconciliationDiscrepancyStatus.Open && x.DiscrepancyType == ReconciliationDiscrepancyType.AmountMismatch));
        }
    }

    [Fact]
    public async Task H4_Round03_DuplicateDisputeCallbacks_AndRepeatedResolution_AreIdempotentAndSafe()
    {
        var (_, _, _, _, subId, _, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);
        var providerDisputeId = $"CB-DUP-{Guid.NewGuid():N}"[..16];

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var d1 = await sender.Send(new OpenPaymentDisputeCommand(payId, providerDisputeId, 50m, 5m, "Dispute callback 1"));
        var d2 = await sender.Send(new OpenPaymentDisputeCommand(payId, providerDisputeId, 50m, 5m, "Duplicate callback"));
        Assert.Equal(d1.Id, d2.Id);

        await sender.Send(new ResolvePaymentDisputeCommand(d1.Id, Won: false, "Lost once", DisputeReversalAccountingMode.Independent));
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ResolvePaymentDisputeCommand(d1.Id, Won: false, "Duplicate resolve", DisputeReversalAccountingMode.Independent)));

        var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(1, await db.PaymentDisputes.CountAsync(d => d.PaymentId == payId && d.ProviderDisputeId == providerDisputeId));
    }

    [Fact]
    public async Task H4_Round03_ConcurrentIndependentRefundAndLostDispute_TerminateEntitlementCleanly()
    {
        var (_, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);
        Guid disputeId;

        using (var openScope = _factory.Services.CreateScope())
        {
            var sender = openScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var disp = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-CONC-{Guid.NewGuid():N}"[..16], 60m, 5m, "Concurrent 60 EGP dispute"));
            disputeId = disp.Id;
        }

        using var barrier = new Barrier(2);
        var refundTask = Task.Run(async () =>
        {
            using var s = _factory.Services.CreateScope();
            var sender = s.ServiceProvider.GetRequiredService<MediatR.ISender>();
            barrier.SignalAndWait();
            await sender.Send(new ExecuteRefundCommand(payId, 40m, "Concurrent 40 EGP refund", invId));
        });
        var disputeTask = Task.Run(async () =>
        {
            using var s = _factory.Services.CreateScope();
            var sender = s.ServiceProvider.GetRequiredService<MediatR.ISender>();
            barrier.SignalAndWait();
            await sender.Send(new ResolvePaymentDisputeCommand(
                disputeId, Won: false, "Concurrent lost 60", DisputeReversalAccountingMode.Independent,
                EvidenceSource: DisputeAccountingEvidenceSource.AcquirerLedgerReference,
                EvidenceReference: "ACQ-CONC-2026-060",
                Justification: "Acquirer ledger confirms independent 60 EGP chargeback."));
        });

        await Task.WhenAll(refundTask, disputeTask);

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Canceled, sub.Status);
        Assert.False(sub.AutoRenew);
    }

    [Fact]
    public async Task H4_Round04_UnsupportedIndependentClassificationWithoutEvidence_IsRejectedAndWithheld()
    {
        var (tenantId, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        await sender.Send(new ExecuteRefundCommand(payId, 40m, "Partial refund 40", invId));
        var disp = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-NOEV-{Guid.NewGuid():N}"[..16], 60m, 5m, "60 EGP dispute"));

        // Unsupported Independent classification without evidence MUST be rejected
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ResolvePaymentDisputeCommand(
                disp.Id, Won: false, "Unsupported claim", DisputeReversalAccountingMode.Independent)));

        var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.True(sub.AutoRenew);

        // Even if a dispute were marked Independent in DB without evidence (defense-in-depth), evaluator must withhold termination
        var trackedDisp = await db.PaymentDisputes.FirstAsync(d => d.Id == disp.Id);
        trackedDisp.Resolve(won: false, "Direct domain test", DisputeReversalAccountingMode.Independent);
        await db.SaveChangesAsync();

        var trackedInv = await db.BillingInvoices.FirstAsync(i => i.Id == invId);
        var eval = await BillingEntitlementTerminationHelper.EvaluateAndTerminateOnInvoiceFundingReversalAsync(
            db, trackedInv, tenantId, "Defense-in-depth check", CancellationToken.None);
        Assert.False(eval.Terminated);
        Assert.Equal("WithheldAmbiguousReversalOverlap", eval.Outcome);
    }

    [Fact]
    public async Task H4_Round04_InvalidOverlapAmounts_ChainedAndCumulativeOverlaps_AreRejected()
    {
        var (_, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var r10 = await sender.Send(new ExecuteRefundCommand(payId, 10m, "Small refund 10", invId));
        var d100 = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-BIG-{Guid.NewGuid():N}"[..16], 100m, 5m, "Big dispute 100"));

        // 1. OverlappingAmount (100) > referenced refund amount (10) -> rejected
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ResolvePaymentDisputeCommand(
                d100.Id, Won: false, "Invalid overlap 100 > 10",
                DisputeReversalAccountingMode.OverlapsExistingReversal,
                OverlappingRefundId: r10.Id,
                OverlappingAmount: 100m,
                EvidenceSource: DisputeAccountingEvidenceSource.ProviderSettlementReport,
                EvidenceReference: "STL-INV-100",
                Justification: "Should fail because 100 > 10.")));

        // 2. Missing target reference -> rejected
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ResolvePaymentDisputeCommand(
                d100.Id, Won: false, "Missing target",
                DisputeReversalAccountingMode.OverlapsExistingReversal,
                OverlappingAmount: 10m,
                EvidenceSource: DisputeAccountingEvidenceSource.ProviderSettlementReport,
                EvidenceReference: "STL-MISS-10",
                Justification: "Should fail because no target ID.")));

        // 3. Valid 10 EGP overlap against r10 succeeds
        await sender.Send(new ResolvePaymentDisputeCommand(
            d100.Id, Won: false, "Valid 10 overlap",
            DisputeReversalAccountingMode.OverlapsExistingReversal,
            OverlappingRefundId: r10.Id,
            OverlappingAmount: 10m,
            EvidenceSource: DisputeAccountingEvidenceSource.ProviderSettlementReport,
            EvidenceReference: "STL-VAL-010",
            Justification: "Overlaps exact 10 EGP refund."));

        // 4. Cumulative overlap on r10 (already 10 of 10 used -> 0 remaining) -> rejected
        var dSecond = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-CUM-{Guid.NewGuid():N}"[..16], 20m, 2m, "Second dispute"));
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ResolvePaymentDisputeCommand(
                dSecond.Id, Won: false, "Cumulative exceeds 10",
                DisputeReversalAccountingMode.OverlapsExistingReversal,
                OverlappingRefundId: r10.Id,
                OverlappingAmount: 5m,
                EvidenceSource: DisputeAccountingEvidenceSource.ProviderSettlementReport,
                EvidenceReference: "STL-CUM-005",
                Justification: "Should fail cumulative cap.")));

        // 5. Chained overlap referencing d100 (which itself is OverlapsExistingReversal) -> rejected
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ResolvePaymentDisputeCommand(
                dSecond.Id, Won: false, "Chained overlap",
                DisputeReversalAccountingMode.OverlapsExistingReversal,
                OverlappingDisputeId: d100.Id,
                OverlappingAmount: 10m,
                EvidenceSource: DisputeAccountingEvidenceSource.ProviderSettlementReport,
                EvidenceReference: "STL-CHN-010",
                Justification: "Should fail chained overlap.")));

        var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Canceled, sub.Status); // 10 refund + (100 - 10) net dispute = 100 EGP
    }

    [Fact]
    public async Task H4_Round04_AdministrativeCorrectionWorkflow_AndConcurrentCorrections_AndAuthorization()
    {
        var (tenantId, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);
        Guid disputeId;

        using (var setupScope = _factory.Services.CreateScope())
        {
            var sender = setupScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // Refund 40 EGP, then resolve 60 EGP dispute as Unclassified -> ambiguous, preserves access, opens discrepancy
            await sender.Send(new ExecuteRefundCommand(payId, 40m, "Refund 40", invId));
            var d = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-CORR-{Guid.NewGuid():N}"[..16], 60m, 5m, "60 EGP dispute"));
            await sender.Send(new ResolvePaymentDisputeCommand(d.Id, Won: false, "Initially unclassified"));
            disputeId = d.Id;

            var subBefore = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Active, subBefore.Status);
            Assert.Equal(1, await db.ReconciliationDiscrepancies.CountAsync(
                x => x.TenantId == tenantId && x.Status == ReconciliationDiscrepancyStatus.Open && x.DiscrepancyType == ReconciliationDiscrepancyType.StatusMismatch));
        }

        // 1. Unauthorized caller (only Billing.View, lacking Billing.Reconcile) -> 403 Forbidden
        var viewOnlyClient = await CreateClientWithPermissionsAsync("r4-viewonly@taboor.test", Permissions.Billing.View);
        var ctxResp = await viewOnlyClient.GetAsync($"/api/platform/billing/disputes/{disputeId}/accounting-context");
        Assert.Equal(HttpStatusCode.OK, ctxResp.StatusCode);

        var unauthorizedCorr = await viewOnlyClient.PostAsJsonAsync(
            $"/api/platform/billing/disputes/{disputeId}/correct-accounting",
            new
            {
                ExpectedConcurrencyStamp = "any",
                ReversalAccountingMode = DisputeReversalAccountingMode.Independent,
                EvidenceSource = DisputeAccountingEvidenceSource.BankChargebackNotice,
                EvidenceReference = "BCN-UNAUTH-001",
                Justification = "Unauthorized test"
            });
        Assert.Equal(HttpStatusCode.Forbidden, unauthorizedCorr.StatusCode);

        // 2. Concurrent authorized corrections with same concurrency stamp -> 1 succeeds, 1 conflicts (409)
        string stamp;
        using (var qScope = _factory.Services.CreateScope())
        {
            var sender = qScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var ctx = await sender.Send(new GetPaymentDisputeAccountingContextQuery(disputeId));
            Assert.True(ctx.RequiresEvidenceForClassification);
            Assert.True(ctx.HasAmbiguousReversal);
            Assert.Single(ctx.ConfirmedRefunds);
            Assert.Single(ctx.OpenDiscrepancies);
            stamp = ctx.Dispute.ConcurrencyStamp;
        }

        var adminClient1 = await CreateClientWithPermissionsAsync("r4-admin1@taboor.test", Permissions.Billing.View, Permissions.Billing.Reconcile);
        var adminClient2 = await CreateClientWithPermissionsAsync("r4-admin2@taboor.test", Permissions.Billing.View, Permissions.Billing.Reconcile);

        using var barrier = new Barrier(2);
        var payload = new
        {
            ExpectedConcurrencyStamp = stamp,
            ReversalAccountingMode = DisputeReversalAccountingMode.Independent,
            EvidenceSource = DisputeAccountingEvidenceSource.BankChargebackNotice,
            EvidenceReference = "BCN-CORR-2026-060",
            Justification = "Bank chargeback notice confirms 60 EGP is independent of 40 EGP refund."
        };

        var t1 = Task.Run(async () =>
        {
            barrier.SignalAndWait();
            return await adminClient1.PostAsJsonAsync($"/api/platform/billing/disputes/{disputeId}/correct-accounting", payload);
        });
        var t2 = Task.Run(async () =>
        {
            barrier.SignalAndWait();
            return await adminClient2.PostAsJsonAsync($"/api/platform/billing/disputes/{disputeId}/correct-accounting", payload);
        });

        var responses = await Task.WhenAll(t1, t2);
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalSub = await verifyDb.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Canceled, finalSub.Status);
        Assert.False(finalSub.AutoRenew);

        var historyRows = await verifyDb.PaymentDisputeAccountingHistories.AsNoTracking().Where(h => h.DisputeId == disputeId).ToListAsync();
        Assert.Single(historyRows);
        Assert.Equal(DisputeReversalAccountingMode.Unclassified, historyRows[0].PreviousMode);
        Assert.Equal(DisputeReversalAccountingMode.Independent, historyRows[0].NewMode);
        Assert.True(historyRows[0].EntitlementTerminatedAfterEvaluation);

        // Open [AmbiguousReversal:...] discrepancy auto-resolved!
        Assert.Equal(0, await verifyDb.ReconciliationDiscrepancies.CountAsync(
            x => x.TenantId == tenantId && x.Status == ReconciliationDiscrepancyStatus.Open && x.DiscrepancyType == ReconciliationDiscrepancyType.StatusMismatch));
    }

    [Fact]
    public async Task H4_Round04_RefundConfirmedAfterSoleUnclassifiedDispute_FlagsAmbiguityUntilCorrected()
    {
        var (tenantId, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);
        Guid disputeId;

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 1. Sole 60 EGP Unclassified dispute first -> partial reversal -> preserves access
        var d = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-AFT-{Guid.NewGuid():N}"[..16], 60m, 5m, "60 EGP dispute first"));
        await sender.Send(new ResolvePaymentDisputeCommand(d.Id, Won: false, "Sole unclassified"));
        disputeId = d.Id;

        // 2. Later 40 EGP refund confirmed -> now multiple reversals with Unclassified dispute -> triggers ambiguity & opens discrepancy
        await sender.Send(new ExecuteRefundCommand(payId, 40m, "Later 40 refund", invId));

        var subMid = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, subMid.Status);
        Assert.Equal(1, await db.ReconciliationDiscrepancies.CountAsync(
            x => x.TenantId == tenantId && x.Status == ReconciliationDiscrepancyStatus.Open && x.DiscrepancyType == ReconciliationDiscrepancyType.StatusMismatch));

        // 3. Admin classifies via correction workflow -> resolves ambiguity and terminates entitlement
        var ctx = await sender.Send(new GetPaymentDisputeAccountingContextQuery(disputeId));
        await sender.Send(new CorrectDisputeReversalAccountingCommand(
            disputeId,
            ctx.Dispute.ConcurrencyStamp,
            DisputeReversalAccountingMode.Independent,
            DisputeAccountingEvidenceSource.AcquirerLedgerReference,
            "ACQ-LATE-2026-060",
            "Confirmed independent from later 40 EGP refund."));

        var subEnd = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Canceled, subEnd.Status);
        Assert.Equal(0, await db.ReconciliationDiscrepancies.CountAsync(
            x => x.TenantId == tenantId && x.Status == ReconciliationDiscrepancyStatus.Open && x.DiscrepancyType == ReconciliationDiscrepancyType.StatusMismatch));
    }

    [Fact]
    public async Task H4_Round05_UndefinedEvidenceSource_IsRejectedAcrossDomainCommandAndDatabase()
    {
        var (_, _, _, _, _, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var refund = await sender.Send(new ExecuteRefundCommand(payId, 40m, "Refund 40", invId));
        var disp = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-ENUM-{Guid.NewGuid():N}"[..16], 60m, 5m, "60 EGP dispute"));

        var invalidSource = (DisputeAccountingEvidenceSource)999;

        // 1. ResolvePaymentDisputeCommand rejects undefined enum value
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new ResolvePaymentDisputeCommand(
                disp.Id, Won: false, "Invalid enum", DisputeReversalAccountingMode.Independent,
                EvidenceSource: invalidSource, EvidenceReference: "REF-INVALID-01", Justification: "Should fail.")));

        // 2. Domain entity rejects undefined enum value
        var trackedDisp = await db.PaymentDisputes.FirstAsync(d => d.Id == disp.Id);
        Assert.Throws<ArgumentException>(() =>
            trackedDisp.Resolve(
                won: false,
                adminNotes: "Domain invalid enum",
                reversalAccountingMode: DisputeReversalAccountingMode.Independent,
                evidenceSource: invalidSource,
                evidenceReference: "REF-INVALID-02",
                justification: "Should fail in domain."));

        // 3. Resolve validly as Unclassified, then verify CorrectDisputeReversalAccountingCommand rejects undefined enum value
        await sender.Send(new ResolvePaymentDisputeCommand(disp.Id, Won: false, "Unclassified first"));
        var ctx = await sender.Send(new GetPaymentDisputeAccountingContextQuery(disp.Id));
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new CorrectDisputeReversalAccountingCommand(
                disp.Id,
                ctx.Dispute.ConcurrencyStamp,
                DisputeReversalAccountingMode.OverlapsExistingReversal,
                invalidSource,
                "REF-INVALID-03",
                "Should fail validator.",
                OverlappingRefundId: refund.Id,
                OverlappingAmount: 40m)));

        // 4. Database check constraint rejects invalid AccountingEvidenceSource string
        await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
            db.Database.ExecuteSqlRawAsync(
                "UPDATE [dbo].[PaymentDisputes] SET [AccountingEvidenceSource] = 'BogusSource' WHERE [Id] = {0}",
                disp.Id));
    }

    [Fact]
    public async Task H4_Round05_PrematureDiscrepancyClosure_RemainsOpenUntilAllFinancialAmbiguitiesAreCleared()
    {
        var (tenantId, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 40 refund + two 30 EGP Unclassified disputes -> ambiguity discrepancy opened
        var ref40 = await sender.Send(new ExecuteRefundCommand(payId, 40m, "Refund 40", invId));
        var d1 = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-AMB1-{Guid.NewGuid():N}"[..16], 30m, 2m, "Dispute 1"));
        await sender.Send(new ResolvePaymentDisputeCommand(d1.Id, Won: false, "Unclassified 1"));
        var d2 = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-AMB2-{Guid.NewGuid():N}"[..16], 30m, 2m, "Dispute 2"));
        await sender.Send(new ResolvePaymentDisputeCommand(d2.Id, Won: false, "Unclassified 2"));

        // Manually cancel the subscription to simulate already-canceled/inactive state (Finding 02 trigger!)
        var trackedSub = await db.TenantSubscriptions.FirstAsync(s => s.Id == subId);
        trackedSub.Cancel("Canceled prior to correction");
        await db.SaveChangesAsync();

        Assert.Equal(1, await db.ReconciliationDiscrepancies.CountAsync(
            x => x.TenantId == tenantId && x.Status == ReconciliationDiscrepancyStatus.Open && x.DiscrepancyType == ReconciliationDiscrepancyType.StatusMismatch));

        // Correct ONLY d1 -> d2 is STILL Unclassified alongside ref40 -> ambiguity STILL unresolved -> discrepancy MUST stay Open!
        var ctx1 = await sender.Send(new GetPaymentDisputeAccountingContextQuery(d1.Id));
        await sender.Send(new CorrectDisputeReversalAccountingCommand(
            d1.Id,
            ctx1.Dispute.ConcurrencyStamp,
            DisputeReversalAccountingMode.Independent,
            DisputeAccountingEvidenceSource.BankChargebackNotice,
            "BCN-AMB1-2026-030",
            "d1 is independent of 40 refund."));

        Assert.Equal(1, await db.ReconciliationDiscrepancies.CountAsync(
            x => x.TenantId == tenantId && x.Status == ReconciliationDiscrepancyStatus.Open && x.DiscrepancyType == ReconciliationDiscrepancyType.StatusMismatch));

        // Now correct d2 -> all financial ambiguity is cleared -> discrepancy is resolved!
        var ctx2 = await sender.Send(new GetPaymentDisputeAccountingContextQuery(d2.Id));
        await sender.Send(new CorrectDisputeReversalAccountingCommand(
            d2.Id,
            ctx2.Dispute.ConcurrencyStamp,
            DisputeReversalAccountingMode.OverlapsExistingReversal,
            DisputeAccountingEvidenceSource.ProviderSettlementReport,
            "STL-AMB2-2026-030",
            "d2 overlaps the 40 EGP refund.",
            OverlappingRefundId: ref40.Id,
            OverlappingAmount: 30m));

        Assert.Equal(0, await db.ReconciliationDiscrepancies.CountAsync(
            x => x.TenantId == tenantId && x.Status == ReconciliationDiscrepancyStatus.Open && x.DiscrepancyType == ReconciliationDiscrepancyType.StatusMismatch));
    }

    [Fact]
    public async Task H4_Round05_ManualEntitlementRestoration_EndToEnd_Permissions_Concurrency_AndAudit()
    {
        var (tenantId, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);
        Guid disputeId;
        Guid refundId;
        DateTime origStart;
        DateTime origEnd;
        Guid origEntitlementId;

        using (var setupScope = _factory.Services.CreateScope())
        {
            var sender = setupScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var sub0 = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            origStart = sub0.StartDate;
            origEnd = sub0.EndDate;
            origEntitlementId = sub0.CurrentEntitlementId;

            // Refund 40 EGP, then classify 60 EGP dispute as Independent -> premature termination (Canceled)
            var ref40 = await sender.Send(new ExecuteRefundCommand(payId, 40m, "Refund 40", invId));
            refundId = ref40.Id;
            var d = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-REST-{Guid.NewGuid():N}"[..16], 60m, 5m, "60 EGP dispute"));
            await sender.Send(new ResolvePaymentDisputeCommand(
                d.Id, Won: false, "Mistakenly classified independent",
                DisputeReversalAccountingMode.Independent,
                EvidenceSource: DisputeAccountingEvidenceSource.BankChargebackNotice,
                EvidenceReference: "BCN-MISTAKEN-060",
                Justification: "Initial mistaken classification."));
            disputeId = d.Id;

            var subCanceled = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Canceled, subCanceled.Status);

            // Admin corrects accounting to OverlapsExistingReversal (40 EGP overlap -> net reversal 60 < 100)
            var ctxBefore = await sender.Send(new GetPaymentDisputeAccountingContextQuery(disputeId));
            await sender.Send(new CorrectDisputeReversalAccountingCommand(
                disputeId,
                ctxBefore.Dispute.ConcurrencyStamp,
                DisputeReversalAccountingMode.OverlapsExistingReversal,
                DisputeAccountingEvidenceSource.ProviderSettlementReport,
                "STL-CORR-OVL-040",
                "Settlement report proves 40 EGP overlaps prior refund.",
                OverlappingRefundId: refundId,
                OverlappingAmount: 40m));

            // Policy: correction MUST NOT automatically restore subscription!
            var subStillCanceled = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            Assert.Equal(SubscriptionStatus.Canceled, subStillCanceled.Status);
        }

        // Accounting context now shows IsEligibleForManualRestoration = true
        string subStamp;
        using (var ctxScope = _factory.Services.CreateScope())
        {
            var sender = ctxScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var ctx = await sender.Send(new GetPaymentDisputeAccountingContextQuery(disputeId));
            var relInv = Assert.Single(ctx.RelatedInvoices);
            Assert.True(relInv.IsEligibleForManualRestoration);
            subStamp = relInv.SubscriptionConcurrencyStamp!;
        }

        // User with Billing.Reconcile ONLY (missing Billing.RestoreEntitlement) gets 403 Forbidden
        var reconcileOnlyClient = await CreateClientWithPermissionsAsync("r5-recononly@taboor.test", Permissions.Billing.View, Permissions.Billing.Reconcile);
        var forbiddenResp = await reconcileOnlyClient.PostAsJsonAsync(
            $"/api/platform/billing/disputes/{disputeId}/restore-entitlement",
            new
            {
                SubscriptionId = subId,
                InvoiceId = invId,
                ExpectedSubscriptionConcurrencyStamp = subStamp,
                Reason = "Unauthorized attempt",
                ConfirmRestoration = true
            });
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        // Concurrent authorized restoration requests -> 1x 200 OK, 1x 409 Conflict
        var restoreClient1 = await CreateClientWithPermissionsAsync("r5-restore1@taboor.test", Permissions.Billing.View, Permissions.Billing.RestoreEntitlement);
        var restoreClient2 = await CreateClientWithPermissionsAsync("r5-restore2@taboor.test", Permissions.Billing.View, Permissions.Billing.RestoreEntitlement);

        using var barrier = new Barrier(2);
        var restorePayload = new
        {
            SubscriptionId = subId,
            InvoiceId = invId,
            ExpectedSubscriptionConcurrencyStamp = subStamp,
            Reason = "Verified 40 EGP overlap leaves 60 EGP active funding.",
            ConfirmRestoration = true
        };

        var rt1 = Task.Run(async () =>
        {
            barrier.SignalAndWait();
            return await restoreClient1.PostAsJsonAsync($"/api/platform/billing/disputes/{disputeId}/restore-entitlement", restorePayload);
        });
        var rt2 = Task.Run(async () =>
        {
            barrier.SignalAndWait();
            return await restoreClient2.PostAsJsonAsync($"/api/platform/billing/disputes/{disputeId}/restore-entitlement", restorePayload);
        });

        var restoreResponses = await Task.WhenAll(rt1, rt2);
        Assert.Equal(1, restoreResponses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, restoreResponses.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var restoredSub = await verifyDb.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, restoredSub.Status);
        Assert.False(restoredSub.AutoRenew); // Must remain false!
        Assert.Equal(origStart, restoredSub.StartDate);
        Assert.Equal(origEnd, restoredSub.EndDate);
        Assert.Equal(origEntitlementId, restoredSub.CurrentEntitlementId);

        Assert.True(await verifyDb.TenantSubscriptionTermHistories.AnyAsync(
            h => h.TenantSubscriptionId == subId && h.ChangeType == "EntitlementRestoredAfterReversalCorrection"));
        Assert.True(await verifyDb.AuditLogs.AnyAsync(
            a => a.EntityId == subId.ToString() && a.NewValuesJson != null && a.NewValuesJson.Contains("ManualEntitlementRestoration")));
    }

    [Fact]
    public async Task H4_Round05_ManualRestoration_RejectsExpiredSuspendedSupersededAndUnconfirmedRequests()
    {
        var (tenantId, planId, monthlyPriceId, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // Genuine financial termination followed by accounting correction
        var r40 = await sender.Send(new ExecuteRefundCommand(payId, 40m, "Refund 40", invId));
        var d = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-GRD-{Guid.NewGuid():N}"[..16], 60m, 5m, "60 EGP dispute"));
        await sender.Send(new ResolvePaymentDisputeCommand(
            d.Id, Won: false, "Initially independent",
            DisputeReversalAccountingMode.Independent,
            EvidenceSource: DisputeAccountingEvidenceSource.BankChargebackNotice,
            EvidenceReference: "BCN-GRD-060",
            Justification: "Initial independent classification."));

        var ctxBefore = await sender.Send(new GetPaymentDisputeAccountingContextQuery(d.Id));
        await sender.Send(new CorrectDisputeReversalAccountingCommand(
            d.Id,
            ctxBefore.Dispute.ConcurrencyStamp,
            DisputeReversalAccountingMode.OverlapsExistingReversal,
            DisputeAccountingEvidenceSource.ProviderSettlementReport,
            "STL-GRD-OVL-040",
            "Corrected to overlapping 40 EGP.",
            OverlappingRefundId: r40.Id,
            OverlappingAmount: 40m));

        var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Canceled, sub.Status);
        Assert.Equal(SubscriptionCancellationSource.FinancialDisputeReversal, sub.CancellationSource);

        // 1. ConfirmRestoration == false -> Validation AppException
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new RestoreDisputeEntitlementCommand(
                d.Id, subId, invId, sub.ConcurrencyStamp, "Missing confirmation", ConfirmRestoration: false)));

        // 2. Suspended tenant -> Conflict AppException
        var tenant = await db.Tenants.FirstAsync(t => t.Id == tenantId);
        tenant.Suspend("Suspended for policy check");
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new RestoreDisputeEntitlementCommand(
                d.Id, subId, invId, sub.ConcurrencyStamp, "Should fail suspended", ConfirmRestoration: true)));
        tenant.Activate();
        await db.SaveChangesAsync();

        // 3. Newer/active subscription exists -> Conflict AppException
        var newerSub = TenantSubscription.CreateActive(
            tenantId, planId, monthlyPriceId, 100m, "EGP", BillingCycle.Monthly,
            new PlanResourceLimits(2, 10, 5, 10, 5, 10, 50, 100, 20),
            DateTime.UtcNow, DateTime.UtcNow.AddMonths(1), "Newer Plan");
        db.TenantSubscriptions.Add(newerSub);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new RestoreDisputeEntitlementCommand(
                d.Id, subId, invId, sub.ConcurrencyStamp, "Should fail superseded", ConfirmRestoration: true)));
    }

    [Fact]
    public async Task H4_Round06_ManualAndScheduledCancellations_RejectRestoration_InBothReadModelAndCommand()
    {
        // Case 1: Manual cancellation with partial lost dispute (even with accounting correction) -> NOT eligible
        var (_, _, _, _, sub1Id, inv1Id, pay1Id) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using (var scope1 = _factory.Services.CreateScope())
        {
            var sender = scope1.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = scope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var d1 = await sender.Send(new OpenPaymentDisputeCommand(pay1Id, $"CB-MAN-{Guid.NewGuid():N}"[..16], 50m, 5m, "Partial 50"));
            await sender.Send(new ResolvePaymentDisputeCommand(d1.Id, Won: false, "Lost 50"));

            var sub1 = await db.TenantSubscriptions.FirstAsync(s => s.Id == sub1Id);
            sub1.Cancel("Manual admin cancel");
            await db.SaveChangesAsync();

            Assert.Equal(SubscriptionCancellationSource.ManualAdmin, sub1.CancellationSource);
            Assert.Null(sub1.CancellationInvoiceId);

            var ctx1 = await sender.Send(new GetPaymentDisputeAccountingContextQuery(d1.Id));
            var rel1 = Assert.Single(ctx1.RelatedInvoices);
            Assert.False(rel1.IsEligibleForManualRestoration);

            await Assert.ThrowsAsync<AppException>(() =>
                sender.Send(new RestoreDisputeEntitlementCommand(
                    d1.Id, sub1Id, inv1Id, sub1.ConcurrencyStamp, "Cannot restore manual cancel", ConfirmRestoration: true)));
        }

        // Case 2: Scheduled period-end cancellation -> NOT eligible
        var (_, _, _, _, sub2Id, inv2Id, pay2Id) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using (var scope2 = _factory.Services.CreateScope())
        {
            var sender = scope2.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var d2 = await sender.Send(new OpenPaymentDisputeCommand(pay2Id, $"CB-SCH-{Guid.NewGuid():N}"[..16], 50m, 5m, "Partial 50"));
            await sender.Send(new ResolvePaymentDisputeCommand(d2.Id, Won: false, "Lost 50"));

            var sub2 = await db.TenantSubscriptions.FirstAsync(s => s.Id == sub2Id);
            var h1 = sub2.ScheduleCancellation("Scheduled end", "admin");
            var h2 = sub2.ExecuteScheduledCancellation("admin");
            db.TenantSubscriptionTermHistories.AddRange(h1, h2);
            await db.SaveChangesAsync();

            Assert.Equal(SubscriptionCancellationSource.ScheduledPeriodEnd, sub2.CancellationSource);

            var ctx2 = await sender.Send(new GetPaymentDisputeAccountingContextQuery(d2.Id));
            var rel2 = Assert.Single(ctx2.RelatedInvoices);
            Assert.False(rel2.IsEligibleForManualRestoration);

            await Assert.ThrowsAsync<AppException>(() =>
                sender.Send(new RestoreDisputeEntitlementCommand(
                    d2.Id, sub2Id, inv2Id, sub2.ConcurrencyStamp, "Cannot restore scheduled cancel", ConfirmRestoration: true)));
        }
    }

    [Fact]
    public async Task H4_Round06_MissingOrLegacyCancellationProvenance_FailsClosed()
    {
        var (_, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var d = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-LEG-{Guid.NewGuid():N}"[..16], 50m, 5m, "Partial 50"));
        await sender.Send(new ResolvePaymentDisputeCommand(d.Id, Won: false, "Lost 50"));

        // Simulate legacy canceled subscription row with CancellationSource = Unknown and null provenance columns
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE [dbo].[TenantSubscriptions] SET [Status] = 'Canceled', [AutoRenew] = 0, [CancellationSource] = 'Unknown', [CanceledEntitlementId] = NULL, [CancellationInvoiceId] = NULL, [LastFinancialTerminationAtUtc] = NULL WHERE [Id] = {0}",
            subId);

        var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        var ctx = await sender.Send(new GetPaymentDisputeAccountingContextQuery(d.Id));
        var rel = Assert.Single(ctx.RelatedInvoices);
        Assert.False(rel.IsEligibleForManualRestoration);

        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new RestoreDisputeEntitlementCommand(
                d.Id, subId, invId, sub.ConcurrencyStamp, "Cannot restore legacy unknown provenance", ConfirmRestoration: true)));
    }

    [Fact]
    public async Task H4_Round06_RestoredThenManuallyCanceled_CannotReuseStaleTerminationEvidence()
    {
        var (_, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var r40 = await sender.Send(new ExecuteRefundCommand(payId, 40m, "Refund 40", invId));
        var d = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-REUSE-{Guid.NewGuid():N}"[..16], 60m, 5m, "60 EGP dispute"));
        await sender.Send(new ResolvePaymentDisputeCommand(
            d.Id, Won: false, "Initially independent",
            DisputeReversalAccountingMode.Independent,
            EvidenceSource: DisputeAccountingEvidenceSource.BankChargebackNotice,
            EvidenceReference: "BCN-REUSE-060",
            Justification: "Initial classification."));

        var ctx1 = await sender.Send(new GetPaymentDisputeAccountingContextQuery(d.Id));
        await sender.Send(new CorrectDisputeReversalAccountingCommand(
            d.Id, ctx1.Dispute.ConcurrencyStamp,
            DisputeReversalAccountingMode.OverlapsExistingReversal,
            DisputeAccountingEvidenceSource.ProviderSettlementReport,
            "STL-REUSE-040", "Overlaps 40 refund.", OverlappingRefundId: r40.Id, OverlappingAmount: 40m));

        // 1. First restoration succeeds and clears cancellation provenance
        var ctx2 = await sender.Send(new GetPaymentDisputeAccountingContextQuery(d.Id));
        var rel2 = Assert.Single(ctx2.RelatedInvoices);
        Assert.True(rel2.IsEligibleForManualRestoration);
        await sender.Send(new RestoreDisputeEntitlementCommand(
            d.Id, subId, invId, rel2.SubscriptionConcurrencyStamp!, "Valid restoration", ConfirmRestoration: true));

        // 2. Subsequent unrelated manual cancellation
        var restoredSub = await db.TenantSubscriptions.FirstAsync(s => s.Id == subId);
        restoredSub.Cancel("Later unrelated manual cancellation");
        await db.SaveChangesAsync();

        Assert.Equal(SubscriptionCancellationSource.ManualAdmin, restoredSub.CancellationSource);
        Assert.Null(restoredSub.CancellationInvoiceId);
        Assert.Null(restoredSub.LastFinancialTerminationAtUtc);

        // 3. Old termination evidence CANNOT authorize another restoration!
        var ctx3 = await sender.Send(new GetPaymentDisputeAccountingContextQuery(d.Id));
        var rel3 = Assert.Single(ctx3.RelatedInvoices);
        Assert.False(rel3.IsEligibleForManualRestoration);

        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new RestoreDisputeEntitlementCommand(
                d.Id, subId, invId, restoredSub.ConcurrencyStamp, "Must not reuse stale evidence", ConfirmRestoration: true)));
    }

    [Fact]
    public async Task H4_Round06_ExpiredEntitlementAfterCorrection_RejectsRestorationInReadModelAndCommand()
    {
        var (_, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using (var setupScope = _factory.Services.CreateScope())
        {
            var sender = setupScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var r40 = await sender.Send(new ExecuteRefundCommand(payId, 40m, "Refund 40", invId));
            var d = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-EXP-{Guid.NewGuid():N}"[..16], 60m, 5m, "60 EGP dispute"));
            await sender.Send(new ResolvePaymentDisputeCommand(
                d.Id, Won: false, "Initially independent",
                DisputeReversalAccountingMode.Independent,
                EvidenceSource: DisputeAccountingEvidenceSource.BankChargebackNotice,
                EvidenceReference: "BCN-EXP-060",
                Justification: "Initial classification."));

            var ctx1 = await sender.Send(new GetPaymentDisputeAccountingContextQuery(d.Id));
            await sender.Send(new CorrectDisputeReversalAccountingCommand(
                d.Id, ctx1.Dispute.ConcurrencyStamp,
                DisputeReversalAccountingMode.OverlapsExistingReversal,
                DisputeAccountingEvidenceSource.ProviderSettlementReport,
                "STL-EXP-040", "Overlaps 40 refund.", OverlappingRefundId: r40.Id, OverlappingAmount: 40m));

            // Force EndDate into the past to simulate expired subscription
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE [dbo].[TenantSubscriptions] SET [EndDate] = DATEADD(day, -1, GETUTCDATE()) WHERE [Id] = {0}",
                subId);

            using var verifyScope = _factory.Services.CreateScope();
            var verifySender = verifyScope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var sub = await verifyDb.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            var ctx2 = await verifySender.Send(new GetPaymentDisputeAccountingContextQuery(d.Id));
            var rel2 = Assert.Single(ctx2.RelatedInvoices);
            Assert.False(rel2.IsEligibleForManualRestoration);

            await Assert.ThrowsAsync<AppException>(() =>
                verifySender.Send(new RestoreDisputeEntitlementCommand(
                    d.Id, subId, invId, sub.ConcurrencyStamp, "Cannot restore expired", ConfirmRestoration: true)));
        }
    }

    [Fact]
    public async Task H4_Round06_RefundTriggeredTermination_FollowedByDisputeAccountingCorrection_PermitsManualRestoration()
    {
        var (_, _, _, _, subId, invId, payId) = await SeedActiveSubscriptionAsync(BillingCycle.Monthly, 100m);

        using var scope = _factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var origSub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);

        // 1. Lost 60 EGP dispute first (Independent) -> partial reversal, subscription stays Active
        var d = await sender.Send(new OpenPaymentDisputeCommand(payId, $"CB-RFT-{Guid.NewGuid():N}"[..16], 60m, 5m, "60 EGP dispute"));
        await sender.Send(new ResolvePaymentDisputeCommand(
            d.Id, Won: false, "Initially independent",
            DisputeReversalAccountingMode.Independent,
            EvidenceSource: DisputeAccountingEvidenceSource.BankChargebackNotice,
            EvidenceReference: "BCN-RFT-060",
            Justification: "Initial independent classification."));

        var subMid = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, subMid.Status);

        // 2. Confirmed 40 EGP refund triggers termination -> FinancialRefundReversal provenance recorded
        var r40 = await sender.Send(new ExecuteRefundCommand(payId, 40m, "Refund 40", invId));
        var subAfterRefund = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Canceled, subAfterRefund.Status);
        Assert.Equal(SubscriptionCancellationSource.FinancialRefundReversal, subAfterRefund.CancellationSource);
        Assert.Equal(r40.Id, subAfterRefund.CancellationTriggerRefundId);
        Assert.Equal(payId, subAfterRefund.CancellationTriggerPaymentId);
        Assert.Null(subAfterRefund.CancellationTriggerDisputeId);
        Assert.Equal(invId, subAfterRefund.CancellationInvoiceId);
        Assert.Equal(origSub.CurrentEntitlementId, subAfterRefund.CanceledEntitlementId);
        Assert.NotNull(subAfterRefund.LastFinancialTerminationAtUtc);

        // 3. Before accounting correction, restoration is NOT eligible
        var ctxBefore = await sender.Send(new GetPaymentDisputeAccountingContextQuery(d.Id));
        var relBefore = Assert.Single(ctxBefore.RelatedInvoices);
        Assert.False(relBefore.IsEligibleForManualRestoration);
        await Assert.ThrowsAsync<AppException>(() =>
            sender.Send(new RestoreDisputeEntitlementCommand(
                d.Id, subId, invId, subAfterRefund.ConcurrencyStamp, "Too early before correction", ConfirmRestoration: true)));

        // 4. Admin corrects dispute d to OverlapsExistingReversal (40 EGP overlap -> net reversal 60 < 100)
        await sender.Send(new CorrectDisputeReversalAccountingCommand(
            d.Id, ctxBefore.Dispute.ConcurrencyStamp,
            DisputeReversalAccountingMode.OverlapsExistingReversal,
            DisputeAccountingEvidenceSource.ProviderSettlementReport,
            "STL-RFT-040", "Settlement confirms 40 EGP overlaps prior refund.",
            OverlappingRefundId: r40.Id, OverlappingAmount: 40m));

        // Subscription remains Canceled (no auto-restore)
        var subStillCanceled = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Canceled, subStillCanceled.Status);

        // 5. Read model and command now BOTH permit manual restoration
        var ctxAfter = await sender.Send(new GetPaymentDisputeAccountingContextQuery(d.Id));
        var relAfter = Assert.Single(ctxAfter.RelatedInvoices);
        Assert.True(relAfter.IsEligibleForManualRestoration);
        Assert.Equal(40m, await BillingEntitlementTerminationHelper.EvaluateInvoiceFundingReversalSummaryAsync(
            db, await db.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == invId), CancellationToken.None, recordDiscrepancies: false)
            .ContinueWith(t => t.Result.RemainingNetFunding));

        var restoreResult = await sender.Send(new RestoreDisputeEntitlementCommand(
            d.Id, subId, invId, relAfter.SubscriptionConcurrencyStamp!,
            "Verified refund overlap leaves 40 EGP funded.", ConfirmRestoration: true));

        Assert.Equal("Active", restoreResult.SubscriptionStatus);
        Assert.False(restoreResult.AutoRenew);
        Assert.Equal(40m, restoreResult.RemainingNetFunding);

        var restored = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
        Assert.Equal(SubscriptionStatus.Active, restored.Status);
        Assert.False(restored.AutoRenew);
        Assert.Equal(origSub.StartDate, restored.StartDate);
        Assert.Equal(origSub.EndDate, restored.EndDate);
        Assert.Equal(origSub.CurrentEntitlementId, restored.CurrentEntitlementId);
        Assert.Equal(SubscriptionCancellationSource.Unknown, restored.CancellationSource);
        Assert.Null(restored.CancellationInvoiceId);
        Assert.Null(restored.CancellationTriggerRefundId);
    }

    private async Task<HttpClient> CreateClientWithPermissionsAsync(string email, params string[] permissions)
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

            var roleName = $"ProvRole-{Guid.NewGuid():N}"[..24];
            var role = new ApplicationRole { Name = roleName, Description = "Provenance test role" };
            await roleManager.CreateAsync(role);

            foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Provenance Admin",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            await userManager.CreateAsync(user, "Test@1234");
            await userManager.AddToRoleAsync(user, roleName);
        }

        return await _factory.CreateClientForEmailAsync(email);
    }

    private sealed class FakeCapableRefundProvider : IRefundCapablePaymentGatewayProvider
    {
        public string ProviderKey => "mockrefundgw";
        public PaymentGatewayCapabilities Capabilities => new(true, true, true, false, false, true, false);
        public GatewayRefundResult NextExecuteResult { get; set; } = new(RefundStatus.Unknown, null);
        public GatewayRefundResult NextVerifyResult { get; set; } = new(RefundStatus.Unknown, null);

        public Task<GatewayCheckoutResult> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<GatewayTransactionVerification> VerifyTransactionAsync(string externalTransactionId, BillingEnvironment environment, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<GatewayRefundResult> ExecuteRefundAsync(GatewayRefundRequest request, CancellationToken ct = default)
            => Task.FromResult(NextExecuteResult);
        public Task<GatewayRefundResult> VerifyRefundAsync(GatewayRefundVerificationRequest request, CancellationToken ct = default)
            => Task.FromResult(NextVerifyResult);
    }
}
