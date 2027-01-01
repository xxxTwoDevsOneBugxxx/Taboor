using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Users.Commands.UpdateUserRoles;

public record UpdateUserRolesCommand(
    string UserId,
    IReadOnlyList<string> RoleIds
) : IRequest<IReadOnlyList<UserRoleSummaryDto>>;

public class UpdateUserRolesValidator : AbstractValidator<UpdateUserRolesCommand>
{
    public UpdateUserRolesValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.RoleIds).NotNull();
    }
}

public class UpdateUserRolesCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService)
    : IRequestHandler<UpdateUserRolesCommand, IReadOnlyList<UserRoleSummaryDto>>
{
    public async Task<IReadOnlyList<UserRoleSummaryDto>> Handle(UpdateUserRolesCommand request, CancellationToken ct)
    {
        var user = await context.ApplicationUsers.FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
        if (user == null)
        {
            throw AppException.NotFound("User not found.");
        }

        if (user.IsDeleted)
        {
            throw AppException.Conflict("Cannot modify roles of a deleted user.");
        }

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var currentLinks = await context.UserRoles
                .Where(ur => ur.UserId == user.Id)
                .ToListAsync(ct);

            var currentSet = currentLinks.Select(ur => ur.RoleId).ToHashSet(StringComparer.Ordinal);
            var targetSet = request.RoleIds
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id.Trim())
                .ToHashSet(StringComparer.Ordinal);

            var targetRoles = await UserDomainHelpers.ValidateRequestedRolesAsync(
                context,
                permissionService,
                currentUserService,
                targetSet.ToList(),
                currentSet,
                ct);

            var removedRoleNames = await (
                from r in context.Roles.AsNoTracking()
                where currentSet.Contains(r.Id) && !targetSet.Contains(r.Id) && r.Name != null
                select r.Name!
            ).ToListAsync(ct);

            if (removedRoleNames.Any(SD.IsPlatformAdminRoleName))
            {
                await UserDomainHelpers.EnsureNotLastPlatformAdminAsync(context, user.Id, ct);
            }

            var toRemove = currentLinks.Where(ur => !targetSet.Contains(ur.RoleId)).ToList();
            if (toRemove.Count > 0)
            {
                context.UserRoles.RemoveRange(toRemove);
            }

            var toAdd = targetRoles
                .Where(r => !currentSet.Contains(r.Id))
                .Select(r => new IdentityUserRole<string> { UserId = user.Id, RoleId = r.Id })
                .ToList();

            if (toAdd.Count > 0)
            {
                context.UserRoles.AddRange(toAdd);
            }

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "User.RolesUpdated",
                EntityType: "User",
                EntityId: user.Id,
                TargetUserId: user.Id,
                NewValues: new Dictionary<string, object?>
                {
                    ["roles"] = targetRoles.Select(r => r.Name).OrderBy(n => n).ToList()
                }), saveChanges: false, ct: ct);

            await context.SaveChangesAsync(ct);
            await permissionService.IncrementVersionAsync(ct);
            await transaction.CommitAsync(ct);

            permissionService.InvalidateLocalCache();

            return targetRoles
                .OrderBy(r => r.Name)
                .Select(r => new UserRoleSummaryDto(r.Id, r.Name ?? string.Empty, r.IsActive, r.IsSystemRole))
                .ToList();
        }
        catch (AppException)
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct);
            throw AppException.Conflict("Role assignment conflicted with a concurrent update.");
        }
    }
}
