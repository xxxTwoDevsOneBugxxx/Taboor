using FluentValidation;

namespace Taboor_Application.Features.Branches.Commands.UpdateBranch;

public class UpdateBranchValidator : AbstractValidator<UpdateBranchCommand>
{
    public UpdateBranchValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();

        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(150);

        RuleFor(x => x.Address)
            .NotEmpty()
            .MaximumLength(300);

        RuleFor(x => x.City)
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.City));

        RuleFor(x => x.Phone)
            .NotEmpty()
            .MaximumLength(20);

        BranchWorkingHoursHelper.AddLocationAndScheduleRules(
            this,
            x => x.Latitude,
            x => x.Longitude,
            x => x.GoogleMapsUrl,
            x => x.WorkingHours,
            x => x.Latitude,
            x => x.Longitude,
            x => x.GoogleMapsUrl);
    }
}
