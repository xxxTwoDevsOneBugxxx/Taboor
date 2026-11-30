using FluentValidation;

namespace Taboor_Application.Features.Branches.Commands.CreateBranch;

public class CreateBranchValidator : AbstractValidator<CreateBranchCommand>
{
    public CreateBranchValidator()
    {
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
            .MaximumLength(20)
            .Must(BranchWorkingHoursHelper.IsValidEgyptianPhone)
            .WithMessage("Please enter a valid Egyptian phone number (e.g., 01012345678 or +201012345678).");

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
