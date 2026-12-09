using FluentValidation;

namespace Taboor_Application.Features.Tenants.Commands.CancelTenantSubscription;

/// <summary>
/// Validator enforcing constraints on CancelTenantSubscriptionCommand.
/// </summary>
public class CancelTenantSubscriptionValidator : AbstractValidator<CancelTenantSubscriptionCommand>
{
    public CancelTenantSubscriptionValidator()
    {
        RuleFor(x => x.TenantId)
            .NotEmpty().WithMessage("Tenant ID is required.");

        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("A cancellation reason is required.")
            .MinimumLength(3).WithMessage("Cancellation reason must be at least 3 characters.")
            .MaximumLength(500).WithMessage("Cancellation reason cannot exceed 500 characters.");
    }
}
