using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;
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
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IPermissionLocalizer localizer,
    IAuditLogService auditLogService,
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

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        // Preserve role claims and user-role assignments; only mark inactive
        role.Deactivate();
        var result = await roleManager.UpdateAsync(role);
        if (!result.Succeeded)
        {
            var errorMessage = string.Join("; ", result.Errors.Select(e => e.Description));
            throw AppException.Validation(errorMessage, RoleErrorCodes.RoleOperationFailed);
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Role.Deactivated",
            EntityType: "Role",
            EntityId: role.Id,
            PreviousValues: new Dictionary<string, object?> { ["isActive"] = true },
            NewValues: new Dictionary<string, object?> { ["isActive"] = false },
            EventKey: HistoryEventKeys.RoleDeactivated,
            ActionKey: HistoryActionKeys.Deactivate,
            ModuleKey: HistoryModuleKeys.Roles,
            ResourceNameSnapshot: role.Name,
            Scope: HistoryScope.Platform), ct: ct);

        await permissionService.IncrementVersionAsync(ct);
        await transaction.CommitAsync(ct);

        // Immediately revoke effective permissions for existing JWT holders
        permissionService.InvalidateLocalCache();

        logger.LogInformation(
            "Audit: RoleDeactivated | ActorUserId={ActorUserId} | RoleId={RoleId} | RoleName={RoleName} | TimestampUtc={TimestampUtc}",
            currentUserService.UserId ?? "system",
            role.Id,
            role.Name,
            DateTime.UtcNow);

        return Unit.Value;
    }
}
