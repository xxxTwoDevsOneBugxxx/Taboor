using FluentValidation;
using Taboor_Application.Features.Plans.Commands.CreatePlan;

namespace Taboor_Application.Features.Plans.Commands.UpdatePlan;

public class UpdatePlanValidator : AbstractValidator<UpdatePlanCommand>
{
    public UpdatePlanValidator()
    {
        RuleFor(x => x.Id)
            .GreaterThan(0).WithMessage("Invalid plan ID.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Plan name is required.")
            .MaximumLength(100).WithMessage("Plan name cannot exceed 100 characters.");

        RuleFor(x => x.Description)
            .MaximumLength(500).WithMessage("Description cannot exceed 500 characters.");

        When(x => x.Prices is not null, () =>
        {
            RuleFor(x => x.Prices!)
                .NotEmpty().WithMessage("At least one pricing option is required when updating pricing.")
                .Must(prices => prices.Select(p => (p.BillingCycle, (p.Currency ?? string.Empty).Trim().ToUpperInvariant())).Distinct().Count() == prices.Count)
                .WithMessage("Duplicate pricing options for the same billing cycle and currency are not allowed.");

            RuleForEach(x => x.Prices!).SetValidator(new PlanPriceInputValidator());
        });

        When(x => x.Limits is not null, () =>
        {
            RuleFor(x => x.Limits!).SetValidator(new PlanLimitsInputValidator());
        });
    }
}
