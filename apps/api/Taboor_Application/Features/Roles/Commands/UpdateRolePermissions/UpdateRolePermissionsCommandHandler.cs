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
using Taboor_Application.Features.Roles.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Roles.Commands.UpdateRolePermissions;

public class UpdateRolePermissionsCommandHandler(
    RoleManager<ApplicationRole> roleManager,
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IPermissionLocalizer localizer,
    IAuditLogService auditLogService,
    ILogger<UpdateRolePermissionsCommandHandler> logger)
    : IRequestHandler<UpdateRolePermissionsCommand, IReadOnlyList<string>>
{
    private static readonly SemaphoreSlim ManagePermissionsRemovalLock = new(1, 1);
    public async Task<IReadOnlyList<string>> Handle(UpdateRolePermissionsCommand request, CancellationToken ct)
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
                localizer.GetMessage("Errors.SystemRolePermissionsProtected"),
                RoleErrorCodes.SystemRoleProtected);
        }

        var validatedPermissions = await RolePermissionValidationHelper.ValidateAndNormalizeAsync(
            request.Permissions,
            currentUserService,
            permissionService,
            localizer,
            ct);

        var existingPermissionClaims = await context.RoleClaims
            .Where(rc => rc.RoleId == role.Id && rc.ClaimType == Permissions.ClaimType)
            .ToListAsync(ct);

        var existingSet = existingPermissionClaims
            .Where(rc => rc.ClaimValue != null)
            .Select(rc => rc.ClaimValue!)
            .ToHashSet(StringComparer.Ordinal);

        var targetSet = validatedPermissions.ToHashSet(StringComparer.Ordinal);

        var isRemovingManagePermissions = role.IsActive
            && existingSet.Contains(Permissions.Roles.ManagePermissions)
            && !targetSet.Contains(Permissions.Roles.ManagePermissions);

        var toRemove = existingPermissionClaims
            .Where(rc => rc.ClaimValue == null || !targetSet.Contains(rc.ClaimValue))
            .ToList();

        var toAdd = targetSet
            .Where(p => !existingSet.Contains(p))
            .Select(p => new IdentityRoleClaim<string>
            {
                RoleId = role.Id,
                ClaimType = Permissions.ClaimType,
                ClaimValue = p
            })
            .ToList();

        if (isRemovingManagePermissions)
        {
            await ManagePermissionsRemovalLock.WaitAsync(ct);
        }

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            // Last-administrator lockout prevention:
            // If ManagePermissions is being removed from an active role, ensure at least one active
            // unblocked user still retains ManagePermissions via an active PlatformAdmin or another active role.
            // Serialized via ManagePermissionsRemovalLock so two admins cannot simultaneously strip each other.
            if (isRemovingManagePermissions)
            {
                var platformAdminNames = new[]
                {
                    SD.PlatformAdmin.ToLowerInvariant(),
                    SD.LegacyAdmin.ToLowerInvariant(),
                    SD.LegacyPlatformAdmin.ToLowerInvariant()
                };

                var otherAdminRoleIds = await (
                    from r in context.Roles.AsNoTracking()
                    where r.IsActive
                        && r.Id != role.Id
                        && (
                            (r.Name != null && platformAdminNames.Contains(r.Name.ToLower()))
                            || context.RoleClaims.Any(rc =>
                                rc.RoleId == r.Id
                                && rc.ClaimType == Permissions.ClaimType
                                && rc.ClaimValue == Permissions.Roles.ManagePermissions)
                        )
                    select r.Id
                ).ToListAsync(ct);

                var hasOtherAuthorizedAdmin = false;
                if (otherAdminRoleIds.Count > 0)
                {
                    var now = DateTimeOffset.UtcNow;
                    var candidateLockouts = await (
                        from ur in context.UserRoles.AsNoTracking()
                        join u in context.ApplicationUsers.AsNoTracking() on ur.UserId equals u.Id
                        where otherAdminRoleIds.Contains(ur.RoleId) && !u.IsBlocked
                        select u.LockoutEnd
                    ).ToListAsync(ct);

                    hasOtherAuthorizedAdmin = candidateLockouts.Any(lockoutEnd =>
                        !lockoutEnd.HasValue || lockoutEnd.Value <= now);
                }

                if (!hasOtherAuthorizedAdmin)
                {
                    throw AppException.Conflict(
                        localizer.GetMessage("Errors.LastAdminLockout"),
                        RoleErrorCodes.LastAdminLockout);
                }
            }

            if (toRemove.Count > 0)
            {
                context.RoleClaims.RemoveRange(toRemove);
            }

            if (toAdd.Count > 0)
            {
                context.RoleClaims.AddRange(toAdd);
            }

            var addedKeysList = toAdd.Select(c => c.ClaimValue).Where(v => v != null).Select(v => v!).OrderBy(v => v, StringComparer.Ordinal).ToList();
            var removedKeysList = toRemove.Select(c => c.ClaimValue).Where(v => v != null).Select(v => v!).OrderBy(v => v, StringComparer.Ordinal).ToList();

            if (addedKeysList.Count > 0 || removedKeysList.Count > 0)
            {
                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: "Role.PermissionsUpdated",
                    EntityType: "Role",
                    EntityId: role.Id,
                    PreviousValues: new Dictionary<string, object?>
                    {
                        ["permissions"] = existingSet.OrderBy(p => p, StringComparer.Ordinal).ToList()
                    },
                    NewValues: new Dictionary<string, object?>
                    {
                        ["permissions"] = targetSet.OrderBy(p => p, StringComparer.Ordinal).ToList()
                    },
                    Metadata: new Dictionary<string, object?>
                    {
                        ["addedPermissions"] = addedKeysList,
                        ["removedPermissions"] = removedKeysList
                    },
                    EventKey: HistoryEventKeys.RolePermissionsUpdated,
                    ActionKey: HistoryActionKeys.Security,
                    ModuleKey: HistoryModuleKeys.Roles,
                    ResourceNameSnapshot: role.Name,
                    Scope: HistoryScope.Platform), saveChanges: false, ct: ct);
            }

            await context.SaveChangesAsync(ct);
            await permissionService.IncrementVersionAsync(ct);
            await transaction.CommitAsync(ct);
        }
        finally
        {
            if (isRemovingManagePermissions)
            {
                ManagePermissionsRemovalLock.Release();
            }
        }

        permissionService.InvalidateLocalCache();

        var addedKeys = toAdd.Select(c => c.ClaimValue).ToList();
        var removedKeys = toRemove.Select(c => c.ClaimValue).ToList();

        logger.LogInformation(
            "Audit: RolePermissionsUpdated | ActorUserId={ActorUserId} | RoleId={RoleId} | RoleName={RoleName} | Added={Added} | Removed={Removed} | TimestampUtc={TimestampUtc}",
            currentUserService.UserId ?? "system",
            role.Id,
            role.Name,
            string.Join(",", addedKeys),
            string.Join(",", removedKeys),
            DateTime.UtcNow);

        return targetSet.OrderBy(p => p, StringComparer.Ordinal).ToList();
    }
}
