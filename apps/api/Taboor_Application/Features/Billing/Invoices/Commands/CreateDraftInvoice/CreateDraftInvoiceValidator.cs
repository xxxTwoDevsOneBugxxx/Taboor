using FluentValidation;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;

public sealed class CreateDraftInvoiceValidator : AbstractValidator<CreateDraftInvoiceCommand>
{
    public CreateDraftInvoiceValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.WorkflowType).IsInEnum();
        RuleFor(x => x.Purpose).IsInEnum();
        RuleFor(x => x.Currency)
            .Length(3)
            .Must(c => string.Equals(c?.Trim(), BillingSettings.DefaultCurrencyCode, StringComparison.OrdinalIgnoreCase))
            .When(x => !string.IsNullOrWhiteSpace(x.Currency))
            .WithMessage("Only EGP is supported at this stage.");

        RuleFor(x => x.InvoiceLevelDiscount).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.InternalNotes).MaximumLength(1000);
        RuleFor(x => x.IdempotencyKey).MaximumLength(128);

        RuleFor(x => x.BillingPeriodEndUtc)
            .GreaterThanOrEqualTo(x => x.BillingPeriodStartUtc!.Value)
            .When(x => x.BillingPeriodStartUtc.HasValue && x.BillingPeriodEndUtc.HasValue)
            .WithMessage("Billing period end must be on or after start date.");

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
