using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Roles.Commands.ActivateRole;

public class ActivateRoleValidator : AbstractValidator<ActivateRoleCommand>
{
    public ActivateRoleValidator()
    {
        RuleFor(x => x.RoleId).NotEmpty();
    }
}

public class ActivateRoleCommandHandler(
    RoleManager<ApplicationRole> roleManager,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IPermissionLocalizer localizer,
    ILogger<ActivateRoleCommandHandler> logger)
    : IRequestHandler<ActivateRoleCommand, Unit>
{
    public async Task<Unit> Handle(ActivateRoleCommand request, CancellationToken ct)
    {
        var role = await roleManager.FindByIdAsync(request.RoleId);
        if (role == null)
        {
            throw AppException.NotFound(
                localizer.GetMessage("Errors.RoleNotFound"),
                RoleErrorCodes.RoleNotFound);
        }

        if (role.IsActive)
        {
            throw AppException.Conflict(
                localizer.GetMessage("Errors.RoleAlreadyActive"),
                RoleErrorCodes.RoleAlreadyActive);
        }

        role.Activate();
        var result = await roleManager.UpdateAsync(role);
        if (!result.Succeeded)
        {
            var errorMessage = string.Join("; ", result.Errors.Select(e => e.Description));
            throw AppException.Validation(errorMessage, RoleErrorCodes.RoleOperationFailed);
        }

        permissionService.InvalidateAll();

        logger.LogInformation(
            "Audit: RoleActivated | ActorUserId={ActorUserId} | RoleId={RoleId} | RoleName={RoleName} | TimestampUtc={TimestampUtc}",
            currentUserService.UserId ?? "system",
            role.Id,
            role.Name,
            DateTime.UtcNow);

        return Unit.Value;
    }
}
