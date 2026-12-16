using FluentValidation;

namespace Taboor_Application.Features.Billing.Payments.Commands.InitiateBillingPayment;

public sealed class InitiateBillingPaymentValidator : AbstractValidator<InitiateBillingPaymentCommand>
{
    public InitiateBillingPaymentValidator()
    {
        RuleFor(x => x.InvoiceId).NotEmpty();
        RuleFor(x => x.GatewayKey).MaximumLength(64);
        RuleFor(x => x.ReturnUrl).MaximumLength(1000);
        RuleFor(x => x.IdempotencyKey).MaximumLength(128);
    }
}
