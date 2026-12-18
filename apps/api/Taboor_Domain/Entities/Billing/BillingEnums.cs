namespace Taboor_Domain.Entities.Billing;

public enum BillingEnvironment
{
    Test = 1,
    Live = 2
}

public enum BillingWorkflowType
{
    AutomaticOnline = 1,
    OnlinePaymentLink = 2,
    Manual = 3,
    Complimentary = 4,
    FreePlan = 5
}

public enum InvoiceStatus
{
    Draft = 1,
    Unpaid = 2,
    PartiallyPaid = 3,
    Paid = 4,
    Overdue = 5,
    Void = 6
}

public enum PaymentStatus
{
    Pending = 1,
    Succeeded = 2,
    Failed = 3,
    Unknown = 4,
    PartiallyRefunded = 5,
    Refunded = 6
}

public enum PaymentAttemptStatus
{
    Initiated = 1,
    Pending = 2,
    Succeeded = 3,
    Failed = 4,
    Unknown = 5
}

public enum ManualPaymentMethod
{
    Cash = 1,
    BankTransfer = 2,
    InstaPay = 3,
    MobileWallet = 4,
    Other = 5
}

public enum RefundStatus
{
    Requested = 1,
    Pending = 2,
    Confirmed = 3,
    Failed = 4,
    Unknown = 5
}

public enum AccountCreditSourceType
{
    AdminCompensation = 1,
    Overpayment = 2,
    FinancialCorrection = 3,
    ApprovedAdjustment = 4,
    InvoiceApplication = 5
}

public enum InvoicePurpose
{
    InitialSubscription = 1,
    SubscriptionRenewal = 2,
    SubscriptionUpgrade = 3,
    BillingCycleChange = 4,
    ManualBilling = 5,
    Complimentary = 6,
    AdministrativeAdjustment = 7
}

public enum BillingDocumentType
{
    Invoice = 1,
    Receipt = 2,
    CreditNote = 3,
    Refund = 4
}

public enum WebhookProcessingStatus
{
    Received = 1,
    Processed = 2,
    Ignored = 3,
    Failed = 4
}

public enum OnlinePaymentLinkStatus
{
    Active = 1,
    Used = 2,
    Expired = 3,
    Revoked = 4
}

public enum ScheduledPlanChangeStatus
{
    Pending = 1,
    Executed = 2,
    Canceled = 3,
    Superseded = 4
}

public enum DisputeStatus
{
    Opened = 1,
    UnderReview = 2,
    Won = 3,
    Lost = 4,
    Closed = 5
}

public enum DisputeReversalAccountingMode
{
    Unclassified = 0,
    Independent = 1,
    OverlapsExistingReversal = 2
}

public enum DisputeAccountingEvidenceSource
{
    None = 0,
    ProviderSettlementReport = 1,
    BankChargebackNotice = 2,
    AcquirerLedgerReference = 3
}

public static class DisputeAccountingEvidenceSourceExtensions
{
    public static bool IsSupportedAttestationSource(this DisputeAccountingEvidenceSource source)
        => source is DisputeAccountingEvidenceSource.ProviderSettlementReport
            or DisputeAccountingEvidenceSource.BankChargebackNotice
            or DisputeAccountingEvidenceSource.AcquirerLedgerReference;

    public static bool IsValidDefinedValue(this DisputeAccountingEvidenceSource source)
        => source == DisputeAccountingEvidenceSource.None || source.IsSupportedAttestationSource();
}

public enum SubscriptionCancellationSource
{
    Unknown = 0,
    ManualAdmin = 1,
    ScheduledPeriodEnd = 2,
    FinancialRefundReversal = 3,
    FinancialDisputeReversal = 4
}

public enum ReconciliationDiscrepancyType
{
    UnknownOutcome = 1,
    MissingWebhook = 2,
    AmountMismatch = 3,
    CurrencyMismatch = 4,
    StatusMismatch = 5
}

public enum ReconciliationDiscrepancyStatus
{
    Open = 1,
    Resolved = 2,
    Dismissed = 3
}

public enum BillingJobStatus
{
    Scheduled = 1,
    Pending = 2,
    Running = 3,
    Completed = 4,
    Failed = 5
}

public enum BillingJobType
{
    GracePeriodExpiration = 1,
    ScheduledPlanChangeExecution = 2,
    PaymentRetry = 3,
    ReconciliationSweep = 4,
    NotificationDispatch = 5
}
