using FluentValidation;

namespace Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayConfiguration;

public sealed class UpdatePaymentGatewayConfigurationValidator : AbstractValidator<UpdatePaymentGatewayConfigurationCommand>
{
    public UpdatePaymentGatewayConfigurationValidator()
    {
        RuleFor(x => x.GatewayId).NotEmpty();
        RuleFor(x => x.DisplayNameEn).NotEmpty().MaximumLength(120);
        RuleFor(x => x.DisplayNameAr).NotEmpty().MaximumLength(120);
        RuleFor(x => x.MerchantId).MaximumLength(100);
        RuleFor(x => x.IntegrationId).MaximumLength(100);
        RuleFor(x => x.IframeId).MaximumLength(100);
        RuleFor(x => x.PublicKey).MaximumLength(256);
        RuleFor(x => x.ConcurrencyStamp).NotEmpty().MaximumLength(64);
    }
}
