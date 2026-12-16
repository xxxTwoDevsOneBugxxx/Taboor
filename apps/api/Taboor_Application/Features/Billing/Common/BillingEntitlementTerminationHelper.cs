using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Common;

public static class BillingEntitlementTerminationHelper
{
    public static async Task<bool> TerminateSubscriptionIfCurrentPeriodAsync(
        IApplicationDbContext context,
        Guid subscriptionId,
        BillingInvoice? sourceInvoice,
        string cancellationReason,
        CancellationToken ct,
        DateTime? fallbackPaymentTimestampUtc = null)
    {
        if (sourceInvoice is not null && sourceInvoice.TenantSubscriptionId != subscriptionId)
            return false;

        if (sourceInvoice is not null && sourceInvoice.Purpose is not (InvoicePurpose.InitialSubscription
            or InvoicePurpose.SubscriptionRenewal
            or InvoicePurpose.SubscriptionUpgrade))
        {
            return false;
        }

        var sub = await context.TenantSubscriptions
            .FirstOrDefaultAsync(s => s.Id == subscriptionId, ct);

        if (sub is null || sub.Status is not (SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue))
            return false;

        if (sourceInvoice?.BillingPeriodEndUtc is { } periodEnd)
        {
            if (Math.Abs((periodEnd - sub.EndDate).TotalSeconds) > 5)
                return false;

            var hasLaterPaidInvoice = await context.BillingInvoices
                .AsNoTracking()
                .AnyAsync(i => i.TenantSubscriptionId == subscriptionId
                    && i.Id != sourceInvoice.Id
                    && i.Status == InvoiceStatus.Paid
                    && (i.Purpose == InvoicePurpose.InitialSubscription
                        || i.Purpose == InvoicePurpose.SubscriptionRenewal
                        || i.Purpose == InvoicePurpose.SubscriptionUpgrade)
                    && i.BillingPeriodEndUtc.HasValue
                    && i.BillingPeriodEndUtc.Value > periodEnd, ct);

            if (hasLaterPaidInvoice)
                return false;
        }
        else
        {
            var refTime = sourceInvoice?.IssuedAtUtc ?? fallbackPaymentTimestampUtc;
            var excludeInvoiceId = sourceInvoice?.Id;

            var hasNewerPaidSubscriptionInvoice = await context.BillingInvoices
                .AsNoTracking()
                .AnyAsync(i => i.TenantSubscriptionId == subscriptionId
                    && (!excludeInvoiceId.HasValue || i.Id != excludeInvoiceId.Value)
                    && i.Status == InvoiceStatus.Paid
                    && (i.Purpose == InvoicePurpose.InitialSubscription
                        || i.Purpose == InvoicePurpose.SubscriptionRenewal
                        || i.Purpose == InvoicePurpose.SubscriptionUpgrade)
                    && ((i.BillingPeriodEndUtc.HasValue && i.BillingPeriodEndUtc.Value > sub.StartDate)
                        || (i.IssuedAtUtc.HasValue && refTime.HasValue && i.IssuedAtUtc.Value > refTime.Value)), ct);

            if (hasNewerPaidSubscriptionInvoice)
                return false;
        }

        sub.Cancel(cancellationReason);
        sub.SetAutoRenew(false);
        return true;
    }

    public static string ComputeRequestFingerprint(params object?[] parts)
    {
        var canonical = string.Join("|", parts.Select(p => p switch
        {
            null => string.Empty,
            decimal d => d.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
            string s => s.Trim(),
            _ => p.ToString() ?? string.Empty
        }));
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(bytes);
    }
}
