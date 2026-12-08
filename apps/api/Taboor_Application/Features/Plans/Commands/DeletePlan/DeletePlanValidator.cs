using FluentValidation;

namespace Taboor_Application.Features.Plans.Commands.DeletePlan;

public class DeletePlanValidator : AbstractValidator<DeletePlanCommand>
{
    public DeletePlanValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Invalid plan ID.");
    }
}
