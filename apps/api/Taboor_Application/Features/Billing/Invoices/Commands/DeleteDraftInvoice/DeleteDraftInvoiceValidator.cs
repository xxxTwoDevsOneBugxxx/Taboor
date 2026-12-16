using FluentValidation;

namespace Taboor_Application.Features.Billing.Invoices.Commands.DeleteDraftInvoice;

public sealed class DeleteDraftInvoiceValidator : AbstractValidator<DeleteDraftInvoiceCommand>
{
    public DeleteDraftInvoiceValidator()
    {
        RuleFor(x => x.InvoiceId).NotEmpty();
        RuleFor(x => x.ConcurrencyStamp).NotEmpty().MaximumLength(64);
    }
}
