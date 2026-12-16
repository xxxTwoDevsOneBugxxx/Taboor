using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Subscriptions.Common;

namespace Taboor_Application.Features.Billing.Common;

/// <summary>
/// Extends SubscriptionLockHelper with deterministic financial lock acquisition order:
/// Tenant -> Plan(s) -> TenantSubscription -> BillingInvoice -> BillingPayment -> TenantAccountCreditBalance.
/// </summary>
public static class BillingLockHelper
{
    public static Task LockPlanAsync(IApplicationDbContext context, int planId, CancellationToken ct)
        => SubscriptionLockHelper.LockPlanAsync(context, planId, ct);

    public static Task LockPlansInOrderAsync(IApplicationDbContext context, IEnumerable<int> planIds, CancellationToken ct)
        => SubscriptionLockHelper.LockPlansInOrderAsync(context, planIds, ct);

    public static Task LockSubscriptionAsync(IApplicationDbContext context, Guid subscriptionId, CancellationToken ct)
        => SubscriptionLockHelper.LockSubscriptionAsync(context, subscriptionId, ct);

    public static async Task LockInvoiceAsync(IApplicationDbContext context, Guid invoiceId, CancellationToken ct)
    {
        await context.BillingInvoices
            .Where(i => i.Id == invoiceId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConcurrencyStamp, x => x.ConcurrencyStamp), ct);
    }

    public static async Task LockPaymentAsync(IApplicationDbContext context, Guid paymentId, CancellationToken ct)
    {
        await context.BillingPayments
            .Where(p => p.Id == paymentId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConcurrencyStamp, x => x.ConcurrencyStamp), ct);
    }

    public static async Task LockAccountCreditBalanceAsync(IApplicationDbContext context, Guid balanceId, CancellationToken ct)
    {
        await context.TenantAccountCreditBalances
            .Where(b => b.Id == balanceId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConcurrencyStamp, x => x.ConcurrencyStamp), ct);
    }
}
