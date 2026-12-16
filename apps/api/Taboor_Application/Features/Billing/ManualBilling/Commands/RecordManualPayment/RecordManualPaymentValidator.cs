using FluentValidation;

namespace Taboor_Application.Features.Billing.ManualBilling.Commands.RecordManualPayment;

public sealed class RecordManualPaymentValidator : AbstractValidator<RecordManualPaymentCommand>
{
    public RecordManualPaymentValidator()
    {
        RuleFor(x => x.InvoiceId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Method).IsInEnum();
        RuleFor(x => x.ExternalReference).MaximumLength(128);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.IdempotencyKey).MaximumLength(128);
    }
}
