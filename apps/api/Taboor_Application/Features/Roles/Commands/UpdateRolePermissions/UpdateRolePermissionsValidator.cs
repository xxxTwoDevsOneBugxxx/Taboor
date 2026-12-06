using FluentValidation;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Roles.Commands.UpdateRolePermissions;

public class UpdateRolePermissionsValidator : AbstractValidator<UpdateRolePermissionsCommand>
{
    public UpdateRolePermissionsValidator(IPermissionLocalizer localizer)
    {
        RuleFor(x => x.RoleId)
            .NotEmpty();

        RuleFor(x => x.Permissions)
            .NotNull().WithMessage(localizer.GetMessage("Validation.PermissionsRequired"));
    }
}
