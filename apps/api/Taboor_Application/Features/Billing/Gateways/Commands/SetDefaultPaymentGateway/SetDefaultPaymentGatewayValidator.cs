using FluentValidation;

namespace Taboor_Application.Features.Billing.Gateways.Commands.SetDefaultPaymentGateway;

public sealed class SetDefaultPaymentGatewayValidator : AbstractValidator<SetDefaultPaymentGatewayCommand>
{
    public SetDefaultPaymentGatewayValidator()
    {
        RuleFor(x => x.GatewayId).NotEmpty();
        RuleFor(x => x.ConcurrencyStamp).NotEmpty().MaximumLength(64);
    }
}
