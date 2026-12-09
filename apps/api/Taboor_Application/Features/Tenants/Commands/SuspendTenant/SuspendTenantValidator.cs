using FluentValidation;

namespace Taboor_Application.Features.Tenants.Commands.SuspendTenant;

/// <summary>
/// Validator for SuspendTenantCommand.
/// </summary>
public class SuspendTenantValidator : AbstractValidator<SuspendTenantCommand>
{
    public SuspendTenantValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Tenant ID is required.");

        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("A suspension reason is required.")
            .MinimumLength(3).WithMessage("Suspension reason must be at least 3 characters.")
            .MaximumLength(500).WithMessage("Suspension reason must not exceed 500 characters.");
    }
}
