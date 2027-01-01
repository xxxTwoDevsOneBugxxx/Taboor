using FluentValidation;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Roles.Commands.CreateRole;

public class CreateRoleValidator : AbstractValidator<CreateRoleCommand>
{
    public CreateRoleValidator(IPermissionLocalizer localizer)
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(localizer.GetMessage("Validation.RoleNameRequired"))
            .MaximumLength(100).WithMessage(localizer.GetMessage("Validation.RoleNameMaxLength"));

        RuleFor(x => x.Description)
            .MaximumLength(500).WithMessage(localizer.GetMessage("Validation.RoleDescriptionMaxLength"))
            .When(x => x.Description != null);
    }
}
