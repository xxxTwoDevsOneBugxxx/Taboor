using FluentValidation;

namespace Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;

public sealed class IssueInvoiceValidator : AbstractValidator<IssueInvoiceCommand>
{
    public IssueInvoiceValidator()
    {
        RuleFor(x => x.InvoiceId).NotEmpty();
        RuleFor(x => x.ConcurrencyStamp).NotEmpty().MaximumLength(64);
        RuleFor(x => x.OverridePaymentTermsDays)
            .InclusiveBetween(0, 365)
            .When(x => x.OverridePaymentTermsDays.HasValue);
    }
}
