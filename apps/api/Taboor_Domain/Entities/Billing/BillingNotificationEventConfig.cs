namespace Taboor_Domain.Entities.Billing;

public static class BillingNotificationEvents
{
    public sealed record Definition(string EventKey, bool IsMandatory);

    public const string RenewalReminder = "billing.renewal_reminder";
    public const string TrialExpirationReminder = "billing.trial_expiration_reminder";
    public const string PaymentSucceeded = "billing.payment_succeeded";
    public const string PaymentFailed = "billing.payment_failed";
    public const string PaymentRetryFailed = "billing.payment_retry_failed";
    public const string GracePeriodExpired = "billing.grace_period_expired";
    public const string SubscriptionExpired = "billing.subscription_expired";
    public const string SubscriptionCanceled = "billing.subscription_canceled";
    public const string PlanChangeScheduled = "billing.plan_change_scheduled";
    public const string PlanChangeExecuted = "billing.plan_change_executed";
    public const string PriceChangeNotice = "billing.price_change_notice";
    public const string InvoiceIssued = "billing.invoice_issued";
    public const string ReceiptAvailable = "billing.receipt_available";
    public const string RefundConfirmed = "billing.refund_confirmed";
    public const string PaymentMethodExpiring = "billing.payment_method_expiring";
    public const string DisputeOpened = "billing.dispute_opened";
    public const string ChargebackConfirmed = "billing.chargeback_confirmed";
    public const string ReconciliationDiscrepancy = "billing.reconciliation_discrepancy";
    public const string AutomationFailed = "billing.automation_failed";

    public static readonly IReadOnlyList<Definition> All =
    [
        new(RenewalReminder, false),
        new(TrialExpirationReminder, false),
        new(PaymentSucceeded, false),
        new(PaymentFailed, false),
        new(PaymentRetryFailed, false),
        new(GracePeriodExpired, false),
        new(SubscriptionExpired, false),
        new(SubscriptionCanceled, false),
        new(PlanChangeScheduled, false),
        new(PlanChangeExecuted, false),
        new(PriceChangeNotice, true),
        new(InvoiceIssued, true),
        new(ReceiptAvailable, true),
        new(RefundConfirmed, true),
        new(PaymentMethodExpiring, false),
        new(DisputeOpened, true),
        new(ChargebackConfirmed, true),
        new(ReconciliationDiscrepancy, true),
        new(AutomationFailed, true)
    ];

    public static readonly IReadOnlyDictionary<string, Definition> ByKey =
        All.ToDictionary(x => x.EventKey, StringComparer.Ordinal);
}

/// <summary>
/// Persists per-event billing notification channel configuration.
/// Nullable channel flags represent unapproved/pending channel defaults rather than invented policies.
/// </summary>
public class BillingNotificationEventConfig
{
    public Guid Id { get; private set; }
    public Guid BillingSettingsId { get; private set; }
    public string EventKey { get; private set; } = null!;
    public bool IsMandatory { get; private set; }
    public bool? WebInAppEnabled { get; private set; }
    public bool? EmailEnabled { get; private set; }
    public bool? MobilePushEnabled { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public BillingSettings BillingSettings { get; private set; } = null!;

    private BillingNotificationEventConfig() { }

    public static BillingNotificationEventConfig CreatePending(Guid billingSettingsId, string eventKey, bool isMandatory)
    {
        if (billingSettingsId == Guid.Empty)
            throw new ArgumentException("BillingSettingsId is required.", nameof(billingSettingsId));
        if (string.IsNullOrWhiteSpace(eventKey))
            throw new ArgumentException("EventKey is required.", nameof(eventKey));

        return new BillingNotificationEventConfig
        {
            Id = Guid.NewGuid(),
            BillingSettingsId = billingSettingsId,
            EventKey = eventKey.Trim(),
            IsMandatory = isMandatory,
            WebInAppEnabled = isMandatory ? true : null,
            EmailEnabled = isMandatory ? true : null,
            MobilePushEnabled = null,
            CreatedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void UpdateChannels(bool? webInAppEnabled, bool? emailEnabled, bool? mobilePushEnabled)
    {
        if (IsMandatory && webInAppEnabled == false && emailEnabled == false && mobilePushEnabled != true)
        {
            throw new InvalidOperationException(
                $"Mandatory billing notification '{EventKey}' cannot have all delivery channels disabled.");
        }

        WebInAppEnabled = webInAppEnabled;
        EmailEnabled = emailEnabled;
        MobilePushEnabled = mobilePushEnabled;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}
