using FluentValidation;

namespace Taboor_Application.Features.Billing.ManualBilling.Commands.CreateOnlinePaymentLink;

public sealed class CreateOnlinePaymentLinkValidator : AbstractValidator<CreateOnlinePaymentLinkCommand>
{
    public CreateOnlinePaymentLinkValidator()
    {
        RuleFor(x => x.InvoiceId).NotEmpty();
        RuleFor(x => x.ExpiresInHours).InclusiveBetween(1, 720);
        RuleFor(x => x.GatewayKey).MaximumLength(64);
        RuleFor(x => x.ReturnUrl).MaximumLength(1000);
        RuleFor(x => x.IdempotencyKey).MaximumLength(128);
    }
}
