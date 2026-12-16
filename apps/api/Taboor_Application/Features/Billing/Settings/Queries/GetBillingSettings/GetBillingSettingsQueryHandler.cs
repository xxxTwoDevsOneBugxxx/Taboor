using MediatR;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Settings.DTOs;

namespace Taboor_Application.Features.Billing.Settings.Queries.GetBillingSettings;

public sealed class GetBillingSettingsQueryHandler(
    IBillingSettingsService billingSettingsService)
    : IRequestHandler<GetBillingSettingsQuery, BillingSettingsDto>
{
    public async Task<BillingSettingsDto> Handle(GetBillingSettingsQuery request, CancellationToken ct)
    {
        var s = await billingSettingsService.GetCurrentAsync(ct);

        return new BillingSettingsDto(
            s.Id,
            s.ActiveEnvironment,
            s.AllowManualBilling,
            s.AllowComplimentarySubscriptions,
            s.DefaultCurrency,
            s.SupportedCurrencies,
            s.TaxEnabled,
            s.TaxRatePercent,
            s.IsTaxInclusive,
            s.TaxLabelEn,
            s.TaxLabelAr,
            s.TaxRegistrationNumber,
            s.LegalBusinessNameEn,
            s.LegalBusinessNameAr,
            s.BillingAddressEn,
            s.BillingAddressAr,
            s.CommercialRegistrationNumber,
            s.SupportBillingEmail,
            s.SupportBillingPhone,
            s.InvoiceNumberPrefix,
            s.ReceiptNumberPrefix,
            s.CreditNoteNumberPrefix,
            s.RefundNumberPrefix,
            s.IncludeYearInDocumentNumber,
            s.DocumentSequencePadding,
            s.DefaultPaymentDueDays,
            s.AllowPartialPayments,
            s.GracePeriodDays,
            s.PaymentRetryIntervalHours,
            s.MaxPaymentRetryAttempts,
            s.EnableCashPayments,
            s.EnableBankTransferPayments,
            s.EnableInstaPayPayments,
            s.EnableMobileWalletPayments,
            s.EnableOtherManualPayments,
            s.BankTransferInstructionsEn,
            s.BankTransferInstructionsAr,
            s.InstaPayInstructionsEn,
            s.InstaPayInstructionsAr,
            s.MobileWalletInstructionsEn,
            s.MobileWalletInstructionsAr,
            s.RenewalReminderDays,
            s.TrialEndingReminderDays,
            s.GracePeriodReminderHours,
            s.PriceChangeNoticeMinimumDays,
            s.NotificationEvents,
            s.Version,
            s.CreatedAtUtc,
            s.UpdatedAtUtc,
            s.UpdatedByUserId,
            s.ConcurrencyStamp);
    }
}
