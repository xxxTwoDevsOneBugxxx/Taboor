using FluentValidation;

namespace Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayCredentials;

public sealed class UpdatePaymentGatewayCredentialsValidator : AbstractValidator<UpdatePaymentGatewayCredentialsCommand>
{
    public UpdatePaymentGatewayCredentialsValidator()
    {
        RuleFor(x => x.GatewayId).NotEmpty();
        RuleFor(x => x.ConcurrencyStamp).NotEmpty().MaximumLength(64);

        RuleFor(x => x.ApiKey).MaximumLength(512);
        RuleFor(x => x.SecretKey).MaximumLength(512);
        RuleFor(x => x.HmacSecret).MaximumLength(512);

        RuleFor(x => x)
            .Must(x => !(x.ClearApiKey && !string.IsNullOrWhiteSpace(x.ApiKey)))
            .WithMessage("Cannot both provide and clear the API key.");

        RuleFor(x => x)
            .Must(x => !(x.ClearSecretKey && !string.IsNullOrWhiteSpace(x.SecretKey)))
            .WithMessage("Cannot both provide and clear the secret key.");

        RuleFor(x => x)
            .Must(x => !(x.ClearHmacSecret && !string.IsNullOrWhiteSpace(x.HmacSecret)))
            .WithMessage("Cannot both provide and clear the HMAC secret.");

        RuleFor(x => x)
            .Must(x =>
                x.ClearApiKey || !string.IsNullOrWhiteSpace(x.ApiKey) ||
                x.ClearSecretKey || !string.IsNullOrWhiteSpace(x.SecretKey) ||
                x.ClearHmacSecret || !string.IsNullOrWhiteSpace(x.HmacSecret))
            .WithMessage("At least one credential update or clear operation must be specified.");
    }
}
