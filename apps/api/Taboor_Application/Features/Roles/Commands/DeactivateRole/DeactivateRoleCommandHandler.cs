using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Roles.Commands.DeactivateRole;

public class DeactivateRoleValidator : AbstractValidator<DeactivateRoleCommand>
{
    public DeactivateRoleValidator()
    {
        RuleFor(x => x.RoleId).NotEmpty();
    }
}

public class DeactivateRoleCommandHandler(
    RoleManager<ApplicationRole> roleManager,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IPermissionLocalizer localizer,
    ILogger<DeactivateRoleCommandHandler> logger)
    : IRequestHandler<DeactivateRoleCommand, Unit>
{
    public async Task<Unit> Handle(DeactivateRoleCommand request, CancellationToken ct)
    {
        var role = await roleManager.FindByIdAsync(request.RoleId);
        if (role == null)
        {
            throw AppException.NotFound(
                localizer.GetMessage("Errors.RoleNotFound"),
                RoleErrorCodes.RoleNotFound);
        }

        if (role.IsSystemRole || SD.IsBuiltInSystemRoleName(role.Name))
        {
            throw AppException.Forbidden(
                localizer.GetMessage("Errors.SystemRoleCannotBeDeactivated"),
                RoleErrorCodes.SystemRoleProtected);
        }

        if (!role.IsActive)
        {
            throw AppException.Conflict(
                localizer.GetMessage("Errors.RoleAlreadyInactive"),
                RoleErrorCodes.RoleAlreadyInactive);
        }

        // Preserve role claims and user-role assignments; only mark inactive
        role.Deactivate();
        var result = await roleManager.UpdateAsync(role);
        if (!result.Succeeded)
        {
            var errorMessage = string.Join("; ", result.Errors.Select(e => e.Description));
            throw AppException.Validation(errorMessage, RoleErrorCodes.RoleOperationFailed);
        }

        // Immediately revoke effective permissions for existing JWT holders
        permissionService.InvalidateAll();

        logger.LogInformation(
            "Audit: RoleDeactivated | ActorUserId={ActorUserId} | RoleId={RoleId} | RoleName={RoleName} | TimestampUtc={TimestampUtc}",
            currentUserService.UserId ?? "system",
            role.Id,
            role.Name,
            DateTime.UtcNow);

        return Unit.Value;
    }
}
