using FluentValidation;

namespace Taboor_Application.Features.Services.Commands.UpdateService;

public class UpdateServiceValidator : AbstractValidator<UpdateServiceCommand>
{
    public UpdateServiceValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();

        ServiceSliceHelper.AddServiceDetailsRules(
            this,
            x => x.Name,
            x => x.Description,
            x => x.TicketPrefix,
            x => x.EstimatedDurationMinutes,
            x => x.Price,
            x => x.Description,
            x => x.Price);
    }
}
