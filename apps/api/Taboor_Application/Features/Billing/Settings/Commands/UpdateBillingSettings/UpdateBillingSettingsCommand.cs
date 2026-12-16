using MediatR;
using Taboor_Application.Features.Billing.Settings.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Settings.Commands.UpdateBillingSettings;

public sealed record UpdateBillingNotificationEventRequest(
    string EventKey,
    bool? WebInAppEnabled,
    bool? EmailEnabled,
    bool? MobilePushEnabled);

public sealed record UpdateBillingSettingsCommand(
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
    string ConcurrencyStamp,
    IReadOnlyList<UpdateBillingNotificationEventRequest>? NotificationEvents = null) : IRequest<BillingSettingsDto>;
