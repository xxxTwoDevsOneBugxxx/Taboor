using System.Data;
using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Roles.Common;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Roles.Commands.CreateRole;

public class CreateRoleCommandHandler(
    RoleManager<ApplicationRole> roleManager,
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IPermissionLocalizer localizer,
    IAuditLogService auditLogService,
    ILogger<CreateRoleCommandHandler> logger)
    : IRequestHandler<CreateRoleCommand, RoleDetailDto>
{
    public async Task<RoleDetailDto> Handle(CreateRoleCommand request, CancellationToken ct)
    {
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
            .AnyAsync(r => r.NormalizedName == normalizedName, ct);

        if (duplicateExists)
        {
            throw AppException.Conflict(
                localizer.GetMessage("Errors.RoleNameAlreadyExists"),
                RoleErrorCodes.RoleNameAlreadyExists);
        }

        var validatedPermissions = await RolePermissionValidationHelper.ValidateAndNormalizeAsync(
            request.Permissions,
            currentUserService,
            permissionService,
            localizer,
            ct);

        var role = ApplicationRole.CreateCustom(trimmedName, request.Description);

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        IdentityResult createResult;
        try
        {
            createResult = await roleManager.CreateAsync(role);
        }
        catch (DbUpdateException)
        {
            throw AppException.Conflict(
                localizer.GetMessage("Errors.RoleNameAlreadyExists"),
                RoleErrorCodes.RoleNameAlreadyExists);
        }
        if (!createResult.Succeeded)
        {
            var errorMessage = string.Join("; ", createResult.Errors.Select(e => e.Description));
            throw AppException.Validation(errorMessage, RoleErrorCodes.RoleOperationFailed);
        }

        foreach (var permission in validatedPermissions)
        {
            var claimResult = await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, permission));
            if (!claimResult.Succeeded)
            {
                var errorMessage = string.Join("; ", claimResult.Errors.Select(e => e.Description));
                throw AppException.Validation(errorMessage, RoleErrorCodes.RoleOperationFailed);
            }
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Role.Created",
            EntityType: "Role",
            EntityId: role.Id,
            NewValues: new Dictionary<string, object?>
            {
                ["name"] = role.Name ?? trimmedName,
                ["description"] = role.Description,
                ["permissions"] = validatedPermissions.OrderBy(p => p, StringComparer.Ordinal).ToList()
            },
            EventKey: HistoryEventKeys.RoleCreated,
            ActionKey: HistoryActionKeys.Create,
            ModuleKey: HistoryModuleKeys.Roles,
            ResourceNameSnapshot: role.Name ?? trimmedName,
            Scope: HistoryScope.Platform), ct: ct);

        await permissionService.IncrementVersionAsync(ct);
        await transaction.CommitAsync(ct);
        permissionService.InvalidateLocalCache();

        logger.LogInformation(
            "Audit: RoleCreated | ActorUserId={ActorUserId} | RoleId={RoleId} | RoleName={RoleName} | PermissionsCount={PermissionsCount} | TimestampUtc={TimestampUtc}",
            currentUserService.UserId ?? "system",
            role.Id,
            role.Name,
            validatedPermissions.Count,
            DateTime.UtcNow);

        return new RoleDetailDto(
            role.Id,
            role.Name ?? trimmedName,
            role.Description,
            role.IsActive,
            role.IsSystemRole,
            0,
            validatedPermissions.OrderBy(p => p, StringComparer.Ordinal).ToList(),
            role.CreatedAt,
            role.UpdatedAt);
    }
}
