using FluentValidation;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Roles.Commands.UpdateRole;

public class UpdateRoleValidator : AbstractValidator<UpdateRoleCommand>
{
    public UpdateRoleValidator(IPermissionLocalizer localizer)
    {
        RuleFor(x => x.RoleId)
            .NotEmpty();

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(localizer.GetMessage("Validation.RoleNameRequired"))
            .MaximumLength(100).WithMessage(localizer.GetMessage("Validation.RoleNameMaxLength"));

        RuleFor(x => x.Description)
            .MaximumLength(500).WithMessage(localizer.GetMessage("Validation.RoleDescriptionMaxLength"))
            .When(x => x.Description != null);
    }
}
