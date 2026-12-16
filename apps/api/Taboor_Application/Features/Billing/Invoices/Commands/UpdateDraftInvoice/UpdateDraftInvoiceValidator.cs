using FluentValidation;

namespace Taboor_Application.Features.Billing.Invoices.Commands.UpdateDraftInvoice;

public sealed class UpdateDraftInvoiceValidator : AbstractValidator<UpdateDraftInvoiceCommand>
{
    public UpdateDraftInvoiceValidator()
    {
        RuleFor(x => x.InvoiceId).NotEmpty();
        RuleFor(x => x.WorkflowType).IsInEnum();
        RuleFor(x => x.Purpose).IsInEnum();
        RuleFor(x => x.InvoiceLevelDiscount).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.InternalNotes).MaximumLength(1000);
        RuleFor(x => x.ConcurrencyStamp).NotEmpty().MaximumLength(64);
        RuleFor(x => x.LineItems).NotEmpty().WithMessage("At least one line item is required.");
        RuleForEach(x => x.LineItems).ChildRules(line =>
        {
            line.RuleFor(l => l.DescriptionEn).NotEmpty().MaximumLength(300);
            line.RuleFor(l => l.DescriptionAr).NotEmpty().MaximumLength(300);
            line.RuleFor(l => l.Quantity).GreaterThan(0);
            line.RuleFor(l => l.UnitPrice).GreaterThanOrEqualTo(0m);
            line.RuleFor(l => l.DiscountAmount).GreaterThanOrEqualTo(0m);
        });
    }
}
