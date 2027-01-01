using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;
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
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IPermissionLocalizer localizer,
    IAuditLogService auditLogService,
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

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        role.Activate();
        var result = await roleManager.UpdateAsync(role);
        if (!result.Succeeded)
        {
            var errorMessage = string.Join("; ", result.Errors.Select(e => e.Description));
            throw AppException.Validation(errorMessage, RoleErrorCodes.RoleOperationFailed);
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Role.Activated",
            EntityType: "Role",
            EntityId: role.Id,
            PreviousValues: new Dictionary<string, object?> { ["isActive"] = false },
            NewValues: new Dictionary<string, object?> { ["isActive"] = true },
            EventKey: HistoryEventKeys.RoleActivated,
            ActionKey: HistoryActionKeys.Activate,
            ModuleKey: HistoryModuleKeys.Roles,
            ResourceNameSnapshot: role.Name,
            Scope: HistoryScope.Platform), ct: ct);

        await permissionService.IncrementVersionAsync(ct);
        await transaction.CommitAsync(ct);
        permissionService.InvalidateLocalCache();

        logger.LogInformation(
            "Audit: RoleActivated | ActorUserId={ActorUserId} | RoleId={RoleId} | RoleName={RoleName} | TimestampUtc={TimestampUtc}",
            currentUserService.UserId ?? "system",
            role.Id,
            role.Name,
            DateTime.UtcNow);

        return Unit.Value;
    }
}
