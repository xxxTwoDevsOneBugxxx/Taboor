using FluentValidation;

namespace Taboor_Application.Features.Billing.Gateways.Commands.TogglePaymentGateway;

public sealed class TogglePaymentGatewayValidator : AbstractValidator<TogglePaymentGatewayCommand>
{
    public TogglePaymentGatewayValidator()
    {
        RuleFor(x => x.GatewayId).NotEmpty();
        RuleFor(x => x.ConcurrencyStamp).NotEmpty().MaximumLength(64);
    }
}
