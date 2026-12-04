using FluentValidation;

namespace Taboor_Application.Features.Services.Commands.CreateService;

public class CreateServiceValidator : AbstractValidator<CreateServiceCommand>
{
    public CreateServiceValidator()
    {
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
