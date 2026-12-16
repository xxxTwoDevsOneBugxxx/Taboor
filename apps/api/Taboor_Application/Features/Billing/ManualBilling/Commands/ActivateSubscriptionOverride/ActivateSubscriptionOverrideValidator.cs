using FluentValidation;

namespace Taboor_Application.Features.Billing.ManualBilling.Commands.ActivateSubscriptionOverride;

public sealed class ActivateSubscriptionOverrideValidator : AbstractValidator<ActivateSubscriptionOverrideCommand>
{
    public ActivateSubscriptionOverrideValidator()
    {
        RuleFor(x => x.SubscriptionId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(5).MaximumLength(500);
    }
}
