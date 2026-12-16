using FluentValidation;

namespace Taboor_Application.Features.Billing.Invoices.Commands.VoidInvoice;

public sealed class VoidInvoiceValidator : AbstractValidator<VoidInvoiceCommand>
{
    public VoidInvoiceValidator()
    {
        RuleFor(x => x.InvoiceId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(5).MaximumLength(500);
        RuleFor(x => x.ConcurrencyStamp).NotEmpty().MaximumLength(64);
    }
}
