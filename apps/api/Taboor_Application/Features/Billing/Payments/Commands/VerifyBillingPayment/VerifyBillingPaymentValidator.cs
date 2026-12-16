using FluentValidation;

namespace Taboor_Application.Features.Billing.Payments.Commands.VerifyBillingPayment;

public sealed class VerifyBillingPaymentValidator : AbstractValidator<VerifyBillingPaymentCommand>
{
    public VerifyBillingPaymentValidator()
    {
        RuleFor(x => x.PaymentId).NotEmpty();
    }
}
