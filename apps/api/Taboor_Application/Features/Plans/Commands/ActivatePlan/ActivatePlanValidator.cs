using FluentValidation;

namespace Taboor_Application.Features.Plans.Commands.ActivatePlan;

public class ActivatePlanValidator : AbstractValidator<ActivatePlanCommand>
{
    public ActivatePlanValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Invalid plan ID.");
    }
}
