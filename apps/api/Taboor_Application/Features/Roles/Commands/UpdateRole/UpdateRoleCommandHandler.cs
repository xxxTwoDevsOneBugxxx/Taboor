using System.Data;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;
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
    IAuditLogService auditLogService,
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

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        role.UpdateDetails(trimmedName, request.Description);
        var updateResult = await roleManager.UpdateAsync(role);
        if (!updateResult.Succeeded)
        {
            var errorMessage = string.Join("; ", updateResult.Errors.Select(e => e.Description));
            throw AppException.Validation(errorMessage, RoleErrorCodes.RoleOperationFailed);
        }

        var prevValues = new Dictionary<string, object?>();
        var nextValues = new Dictionary<string, object?>();
        if (!string.Equals(previousName, role.Name, StringComparison.Ordinal))
        {
            prevValues["name"] = previousName;
            nextValues["name"] = role.Name;
        }
        if (!string.Equals(previousDescription, role.Description, StringComparison.Ordinal))
        {
            prevValues["description"] = previousDescription;
            nextValues["description"] = role.Description;
        }

        if (nextValues.Count > 0)
        {
            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Role.Updated",
                EntityType: "Role",
                EntityId: role.Id,
                PreviousValues: prevValues,
                NewValues: nextValues,
                EventKey: HistoryEventKeys.RoleUpdated,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Roles,
                ResourceNameSnapshot: role.Name ?? trimmedName,
                Scope: HistoryScope.Platform), ct: ct);
        }

        await permissionService.IncrementVersionAsync(ct);
        await transaction.CommitAsync(ct);
        permissionService.InvalidateLocalCache();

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
