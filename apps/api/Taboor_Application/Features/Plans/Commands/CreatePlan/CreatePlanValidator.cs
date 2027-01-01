using FluentValidation;
using Taboor_Application.Features.Plans.Common;
using Taboor_Application.Features.Plans.DTOs;

namespace Taboor_Application.Features.Plans.Commands.CreatePlan;

public class PlanPriceInputValidator : AbstractValidator<PlanPriceInput>
{
    public PlanPriceInputValidator()
    {
        PlanMappingAndValidationHelper.ConfigurePriceItemRules(this);
    }
}

public class PlanLimitsInputValidator : AbstractValidator<PlanLimitsInput>
{
    public PlanLimitsInputValidator()
    {
        PlanMappingAndValidationHelper.ConfigureLimitsRules(this);
    }
}

public class CreatePlanValidator : AbstractValidator<CreatePlanCommand>
{
    public CreatePlanValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Plan name is required.")
            .MaximumLength(100).WithMessage("Plan name cannot exceed 100 characters.");

        RuleFor(x => x.Description)
            .MaximumLength(500).WithMessage("Description cannot exceed 500 characters.");

        RuleFor(x => x.Prices)
            .NotNull().WithMessage("Pricing options are required.")
            .NotEmpty().WithMessage("At least one pricing option is required.")
            .Must(prices => prices != null && prices.Select(p => (p.BillingCycle, (p.Currency ?? string.Empty).Trim().ToUpperInvariant())).Distinct().Count() == prices.Count)
            .WithMessage("Duplicate pricing options for the same billing cycle and currency are not allowed.");

        RuleForEach(x => x.Prices).SetValidator(new PlanPriceInputValidator());

        RuleFor(x => x)
            .Must(x => !x.IsActive || (x.Prices != null && x.Prices.Any(p => p.IsActive)))
            .WithMessage("An active plan must have at least one active pricing option.");

        RuleFor(x => x.Limits)
            .NotNull().WithMessage("Resource limits are required.")
            .SetValidator(new PlanLimitsInputValidator());
    }
}
