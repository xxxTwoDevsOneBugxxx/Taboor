using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Roles.Commands.DeleteRole;

public class DeleteRoleValidator : AbstractValidator<DeleteRoleCommand>
{
    public DeleteRoleValidator()
    {
        RuleFor(x => x.RoleId).NotEmpty();
    }
}

public class DeleteRoleCommandHandler(
    RoleManager<ApplicationRole> roleManager,
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IPermissionLocalizer localizer,
    IAuditLogService auditLogService,
    ILogger<DeleteRoleCommandHandler> logger)
    : IRequestHandler<DeleteRoleCommand, Unit>
{
    public async Task<Unit> Handle(DeleteRoleCommand request, CancellationToken ct)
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
                localizer.GetMessage("Errors.SystemRoleCannotBeDeleted"),
                RoleErrorCodes.SystemRoleProtected);
        }

        if (role.IsActive)
        {
            throw AppException.Conflict(
                localizer.GetMessage("Errors.RoleDeleteMustBeInactive"),
                RoleErrorCodes.RoleDeleteMustBeInactive);
        }

        var hasAssignedUsers = await context.UserRoles
            .AsNoTracking()
            .AnyAsync(ur => ur.RoleId == role.Id, ct);

        if (hasAssignedUsers)
        {
            throw AppException.Conflict(
                localizer.GetMessage("Errors.RoleDeleteHasAssignedUsers"),
                RoleErrorCodes.RoleDeleteHasAssignedUsers);
        }

        var roleName = role.Name;
        var roleId = role.Id;

        // Remove associated role claims explicitly and delete role permanently
        var claims = await context.RoleClaims
            .Where(rc => rc.RoleId == roleId)
            .ToListAsync(ct);

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        if (claims.Count > 0)
        {
            context.RoleClaims.RemoveRange(claims);
            await context.SaveChangesAsync(ct);
        }

        try
        {
            var result = await roleManager.DeleteAsync(role);
            if (!result.Succeeded)
            {
                var errorMessage = string.Join("; ", result.Errors.Select(e => e.Description));
                throw AppException.Conflict(errorMessage, RoleErrorCodes.RoleOperationFailed);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict(
                localizer.GetMessage("Errors.RoleNotFound"),
                RoleErrorCodes.RoleNotFound);
        }
        catch (DbUpdateException)
        {
            // Concurrent user assignment occurred before delete committed
            throw AppException.Conflict(
                localizer.GetMessage("Errors.RoleDeleteHasAssignedUsers"),
                RoleErrorCodes.RoleDeleteHasAssignedUsers);
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Role.Deleted",
            EntityType: "Role",
            EntityId: roleId,
            PreviousValues: new Dictionary<string, object?>
            {
                ["name"] = roleName,
                ["description"] = role.Description,
                ["permissionsCount"] = claims.Count
            },
            EventKey: HistoryEventKeys.RoleDeleted,
            ActionKey: HistoryActionKeys.Delete,
            ModuleKey: HistoryModuleKeys.Roles,
            ResourceNameSnapshot: roleName,
            Scope: HistoryScope.Platform), ct: ct);

        await permissionService.IncrementVersionAsync(ct);
        await transaction.CommitAsync(ct);
        permissionService.InvalidateLocalCache();

        logger.LogInformation(
            "Audit: RoleDeleted | ActorUserId={ActorUserId} | RoleId={RoleId} | RoleName={RoleName} | RemovedClaimsCount={RemovedClaimsCount} | TimestampUtc={TimestampUtc}",
            currentUserService.UserId ?? "system",
            roleId,
            roleName,
            claims.Count,
            DateTime.UtcNow);

        return Unit.Value;
    }
}
