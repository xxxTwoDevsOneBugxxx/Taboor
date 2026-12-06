using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Roles.Commands.UpdateRole;

public class UpdateRoleCommandHandler(
    RoleManager<ApplicationRole> roleManager,
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IPermissionLocalizer localizer,
    ILogger<UpdateRoleCommandHandler> logger)
    : IRequestHandler<UpdateRoleCommand, RoleDetailDto>
{
    public async Task<RoleDetailDto> Handle(UpdateRoleCommand request, CancellationToken ct)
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
                localizer.GetMessage("Errors.SystemRoleCannotBeModified"),
                RoleErrorCodes.SystemRoleProtected);
        }

        var trimmedName = request.Name.Trim();
        if (SD.IsBuiltInSystemRoleName(trimmedName))
        {
            throw AppException.Conflict(
                localizer.GetMessage("Errors.RoleNameReserved"),
                RoleErrorCodes.RoleNameReserved);
        }

        var normalizedName = roleManager.NormalizeKey(trimmedName);
        var duplicateExists = await context.Roles
            .AsNoTracking()
            .AnyAsync(r => r.Id != role.Id && r.NormalizedName == normalizedName, ct);

        if (duplicateExists)
        {
            throw AppException.Conflict(
                localizer.GetMessage("Errors.RoleNameAlreadyExists"),
                RoleErrorCodes.RoleNameAlreadyExists);
        }

        var previousName = role.Name;
        var previousDescription = role.Description;

        role.UpdateDetails(trimmedName, request.Description);
        var updateResult = await roleManager.UpdateAsync(role);
        if (!updateResult.Succeeded)
        {
            var errorMessage = string.Join("; ", updateResult.Errors.Select(e => e.Description));
            throw AppException.Validation(errorMessage, RoleErrorCodes.RoleOperationFailed);
        }

        permissionService.InvalidateAll();

        logger.LogInformation(
            "Audit: RoleUpdated | ActorUserId={ActorUserId} | RoleId={RoleId} | OldName={OldName} | NewName={NewName} | OldDescription={OldDescription} | NewDescription={NewDescription} | TimestampUtc={TimestampUtc}",
            currentUserService.UserId ?? "system",
            role.Id,
            previousName,
            role.Name,
            previousDescription,
            role.Description,
            DateTime.UtcNow);

        var assignedUsersCount = await context.UserRoles
            .AsNoTracking()
            .CountAsync(ur => ur.RoleId == role.Id, ct);

        var permissions = await context.RoleClaims
            .AsNoTracking()
            .Where(rc => rc.RoleId == role.Id && rc.ClaimType == Permissions.ClaimType && rc.ClaimValue != null)
            .Select(rc => rc.ClaimValue!)
            .Distinct()
            .OrderBy(p => p)
            .ToListAsync(ct);

        return new RoleDetailDto(
            role.Id,
            role.Name ?? trimmedName,
            role.Description,
            role.IsActive,
            role.IsSystemRole,
            assignedUsersCount,
            permissions,
            role.CreatedAt,
            role.UpdatedAt);
    }
}
