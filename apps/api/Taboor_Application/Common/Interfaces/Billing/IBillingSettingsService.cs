using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Common.Interfaces.Billing;

public sealed record BillingNotificationEventConfigSnapshot(
    string EventKey,
    bool IsMandatory,
    bool? WebInAppEnabled,
    bool? EmailEnabled,
    bool? MobilePushEnabled);

public sealed record BillingSettingsSnapshot(
    Guid Id,
    BillingEnvironment ActiveEnvironment,
    bool AllowManualBilling,
    bool AllowComplimentarySubscriptions,
    string DefaultCurrency,
    IReadOnlyList<string> SupportedCurrencies,
    bool TaxEnabled,
    decimal TaxRatePercent,
    bool IsTaxInclusive,
    string? TaxLabelEn,
    string? TaxLabelAr,
    string? TaxRegistrationNumber,
    string? LegalBusinessNameEn,
    string? LegalBusinessNameAr,
    string? BillingAddressEn,
    string? BillingAddressAr,
    string? CommercialRegistrationNumber,
    string? SupportBillingEmail,
    string? SupportBillingPhone,
    string InvoiceNumberPrefix,
    string ReceiptNumberPrefix,
    string CreditNoteNumberPrefix,
    string RefundNumberPrefix,
    bool IncludeYearInDocumentNumber,
    int DocumentSequencePadding,
    int? DefaultPaymentDueDays,
    bool AllowPartialPayments,
    int GracePeriodDays,
    int PaymentRetryIntervalHours,
    int? MaxPaymentRetryAttempts,
    bool EnableCashPayments,
    bool EnableBankTransferPayments,
    bool EnableInstaPayPayments,
    bool EnableMobileWalletPayments,
    bool EnableOtherManualPayments,
    string? BankTransferInstructionsEn,
    string? BankTransferInstructionsAr,
    string? InstaPayInstructionsEn,
    string? InstaPayInstructionsAr,
    string? MobileWalletInstructionsEn,
    string? MobileWalletInstructionsAr,
    IReadOnlyList<int> RenewalReminderDays,
    IReadOnlyList<int> TrialEndingReminderDays,
    int GracePeriodReminderHours,
    int PriceChangeNoticeMinimumDays,
    IReadOnlyList<BillingNotificationEventConfigSnapshot> NotificationEvents,
    int Version,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    string? UpdatedByUserId,
    string ConcurrencyStamp);

/// <summary>
/// Cached and authoritative reader for platform-wide billing settings.
/// Financially sensitive operations must use <see cref="GetAuthoritativeAsync"/>.
/// </summary>
public interface IBillingSettingsService
{
    Task<BillingSettingsSnapshot> GetCurrentAsync(CancellationToken ct = default);
    Task<BillingSettingsSnapshot> GetAuthoritativeAsync(CancellationToken ct = default);
    Task IncrementVersionAsync(CancellationToken ct = default);
    void InvalidateLocalCache();
}
