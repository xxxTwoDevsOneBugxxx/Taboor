using FluentValidation;

namespace Taboor_Application.Features.Billing.ManualBilling.Commands.MarkInvoiceComplimentary;

public sealed class MarkInvoiceComplimentaryValidator : AbstractValidator<MarkInvoiceComplimentaryCommand>
{
    public MarkInvoiceComplimentaryValidator()
    {
        RuleFor(x => x.InvoiceId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(5).MaximumLength(500);
    }
}
