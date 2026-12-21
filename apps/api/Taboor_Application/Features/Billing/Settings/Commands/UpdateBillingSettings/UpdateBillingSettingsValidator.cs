using FluentValidation;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Settings.Commands.UpdateBillingSettings;

public sealed class UpdateBillingSettingsValidator : AbstractValidator<UpdateBillingSettingsCommand>
{
    public UpdateBillingSettingsValidator()
    {
        RuleFor(x => x.ActiveEnvironment).IsInEnum();

        RuleFor(x => x.DefaultCurrency)
            .NotEmpty()
            .Length(3)
            .Must(c => string.Equals(c?.Trim(), BillingSettings.DefaultCurrencyCode, StringComparison.OrdinalIgnoreCase))
            .WithMessage("Only EGP is supported as the operational currency at this stage.");

        RuleFor(x => x.SupportedCurrencies)
            .NotNull()
            .Must(list => list is not null && list.Count > 0 && list.All(c =>
                string.Equals(c?.Trim(), BillingSettings.DefaultCurrencyCode, StringComparison.OrdinalIgnoreCase)))
            .WithMessage("Supported currencies must contain only EGP at this stage.");

        RuleFor(x => x.TaxRatePercent).InclusiveBetween(0m, 100m);
        RuleFor(x => x.TaxRatePercent)
            .GreaterThan(0m)
            .When(x => x.TaxEnabled)
            .WithMessage("Tax rate percentage must be greater than 0 when tax is enabled.");
        RuleFor(x => x.TaxLabelEn).MaximumLength(100);
        RuleFor(x => x.TaxLabelAr).MaximumLength(100);
        RuleFor(x => x.TaxRegistrationNumber).MaximumLength(100);

        RuleFor(x => x.LegalBusinessNameEn).MaximumLength(200);
        RuleFor(x => x.LegalBusinessNameAr).MaximumLength(200);
        RuleFor(x => x.BillingAddressEn).MaximumLength(500);
        RuleFor(x => x.BillingAddressAr).MaximumLength(500);
        RuleFor(x => x.CommercialRegistrationNumber).MaximumLength(100);
        RuleFor(x => x.SupportBillingEmail)
            .MaximumLength(256)
            .EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.SupportBillingEmail));
        RuleFor(x => x.SupportBillingPhone).MaximumLength(50);

        RuleFor(x => x.InvoiceNumberPrefix).NotEmpty().MaximumLength(20).Matches(@"^[A-Za-z0-9-]+$");
        RuleFor(x => x.ReceiptNumberPrefix).NotEmpty().MaximumLength(20).Matches(@"^[A-Za-z0-9-]+$");
        RuleFor(x => x.CreditNoteNumberPrefix).NotEmpty().MaximumLength(20).Matches(@"^[A-Za-z0-9-]+$");
        RuleFor(x => x.RefundNumberPrefix).NotEmpty().MaximumLength(20).Matches(@"^[A-Za-z0-9-]+$");
        RuleFor(x => x.DocumentSequencePadding).InclusiveBetween(4, 10);

        RuleFor(x => x.DefaultPaymentDueDays)
            .InclusiveBetween(0, 365)
            .When(x => x.DefaultPaymentDueDays.HasValue);

        RuleFor(x => x.GracePeriodDays).InclusiveBetween(0, 365);
        RuleFor(x => x.PaymentRetryIntervalHours).InclusiveBetween(1, 720);
        RuleFor(x => x.MaxPaymentRetryAttempts)
            .InclusiveBetween(0, 20)
            .When(x => x.MaxPaymentRetryAttempts.HasValue);

        RuleFor(x => x.BankTransferInstructionsEn).MaximumLength(1000);
        RuleFor(x => x.BankTransferInstructionsAr).MaximumLength(1000);
        RuleFor(x => x.InstaPayInstructionsEn).MaximumLength(1000);
        RuleFor(x => x.InstaPayInstructionsAr).MaximumLength(1000);
        RuleFor(x => x.MobileWalletInstructionsEn).MaximumLength(1000);
        RuleFor(x => x.MobileWalletInstructionsAr).MaximumLength(1000);

        RuleFor(x => x.RenewalReminderDays)
            .NotNull()
            .Must(days => days is not null && days.All(d => d is >= 1 and <= 365))
            .WithMessage("Renewal reminder days must be between 1 and 365.");

        RuleFor(x => x.TrialEndingReminderDays)
            .NotNull()
            .Must(days => days is not null && days.All(d => d is >= 1 and <= 365))
            .WithMessage("Trial ending reminder days must be between 1 and 365.");

        RuleFor(x => x.GracePeriodReminderHours).InclusiveBetween(1, 168);
        RuleFor(x => x.PriceChangeNoticeMinimumDays).InclusiveBetween(30, 365);

        RuleFor(x => x.ConcurrencyStamp).NotEmpty().MaximumLength(64);

        RuleForEach(x => x.NotificationEvents)
            .Must(ev => BillingNotificationEvents.ByKey.ContainsKey(ev.EventKey))
            .WithMessage("Unknown billing notification event key.")
            .Must(ev =>
            {
                if (!BillingNotificationEvents.ByKey.TryGetValue(ev.EventKey, out var def) || !def.IsMandatory)
                    return true;
                return !(ev.WebInAppEnabled == false && ev.EmailEnabled == false && ev.MobilePushEnabled != true);
            })
            .WithMessage("Mandatory billing notifications cannot have all delivery channels disabled.")
            .When(x => x.NotificationEvents is not null);
    }
}
