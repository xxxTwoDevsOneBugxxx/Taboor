using FluentValidation;

namespace Taboor_Application.Features.Billing.Settings.Commands.ActivateLiveBillingEnvironment;

public sealed class ActivateLiveBillingEnvironmentValidator : AbstractValidator<ActivateLiveBillingEnvironmentCommand>
{
    public ActivateLiveBillingEnvironmentValidator()
    {
        RuleFor(x => x.ConfirmationReason).NotEmpty().MinimumLength(10).MaximumLength(500);
        RuleFor(x => x.ConcurrencyStamp).NotEmpty().MaximumLength(64);
    }
}
