using FluentValidation;

namespace Taboor_Application.Features.Plans.Commands.DeactivatePlan;

public class DeactivatePlanValidator : AbstractValidator<DeactivatePlanCommand>
{
    public DeactivatePlanValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Invalid plan ID.");
    }
}
