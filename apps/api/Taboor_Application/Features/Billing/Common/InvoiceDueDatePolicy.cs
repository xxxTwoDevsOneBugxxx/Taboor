using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Common;

public static class InvoiceDueDatePolicy
{
    public const int DefaultManualDueDays = 7;

    public static (DateTime? DueAtUtc, int? PaymentTermsDaysSnapshot) ResolveDueDate(
        BillingWorkflowType workflowType,
        DateTime issuedAtUtc,
        BillingSettingsSnapshot settings,
        int? overrideDueDays = null)
    {
        if (overrideDueDays is < 0 or > 365)
            throw new ArgumentOutOfRangeException(nameof(overrideDueDays), "Payment terms days must be between 0 and 365.");

        return workflowType switch
        {
            BillingWorkflowType.AutomaticOnline => (issuedAtUtc, 0),
            BillingWorkflowType.OnlinePaymentLink => (issuedAtUtc, 0),
            BillingWorkflowType.Manual => ResolveManual(issuedAtUtc, settings, overrideDueDays),
            BillingWorkflowType.Complimentary => (null, null),
            BillingWorkflowType.FreePlan => (null, null),
            _ => throw new ArgumentOutOfRangeException(nameof(workflowType), "Unsupported billing workflow.")
        };
    }

    private static (DateTime DueAtUtc, int PaymentTermsDaysSnapshot) ResolveManual(
        DateTime issuedAtUtc,
        BillingSettingsSnapshot settings,
        int? overrideDueDays)
    {
        var days = overrideDueDays ?? settings.DefaultPaymentDueDays ?? DefaultManualDueDays;
        return (issuedAtUtc.AddDays(days), days);
    }
}
