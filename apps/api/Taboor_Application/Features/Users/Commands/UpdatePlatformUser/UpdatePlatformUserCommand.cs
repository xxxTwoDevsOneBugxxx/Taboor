using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Application.Features.Users.Queries.GetPlatformUserById;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Commands.UpdatePlatformUser;

public record UpdatePlatformUserCommand(
    string UserId,
    string FullName,
    string? PhoneNumber,
    string? NationalId,
    string? PreferredLanguage,
    IReadOnlyList<string>? RoleIds
) : IRequest<UserDetailDto>;

public class UpdatePlatformUserValidator : AbstractValidator<UpdatePlatformUserCommand>
{
    public UpdatePlatformUserValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.PhoneNumber).MaximumLength(20).When(x => x.PhoneNumber != null);
        RuleFor(x => x.NationalId).MaximumLength(30).When(x => x.NationalId != null);
        RuleFor(x => x.PreferredLanguage).MaximumLength(10).When(x => x.PreferredLanguage != null);
    }
}

public class UpdatePlatformUserCommandHandler(
    UserManager<ApplicationUser> userManager,
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService,
    ISender sender)
    : IRequestHandler<UpdatePlatformUserCommand, UserDetailDto>
{
    public async Task<UserDetailDto> Handle(UpdatePlatformUserCommand request, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(request.UserId);
        if (user == null)
        {
            throw AppException.NotFound("User not found.");
        }

        if (user.IsDeleted)
        {
            throw AppException.Conflict("Deleted users cannot be edited. Restore the account first.");
        }

        var phone = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        var nationalId = string.IsNullOrWhiteSpace(request.NationalId) ? null : request.NationalId.Trim();

        if (phone != null && await context.ApplicationUsers.AsNoTracking().AnyAsync(u => u.Id != user.Id && u.PhoneNumber == phone, ct))
        {
            throw AppException.Conflict("Another user already uses this phone number.");
        }

        if (nationalId != null && await context.ApplicationUsers.AsNoTracking().AnyAsync(u => u.Id != user.Id && u.NationalId == nationalId, ct))
        {
            throw AppException.Conflict("Another user already uses this national ID.");
        }

        var prevValues = new Dictionary<string, object?>
        {
            ["fullName"] = user.FullName,
            ["phoneNumber"] = user.PhoneNumber,
            ["nationalId"] = user.NationalId,
            ["preferredLanguage"] = user.PreferredLanguage
        };

        user.UpdateProfile(request.FullName, phone, nationalId, request.PreferredLanguage);
        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            var errors = updateResult.Errors.ToDictionary(e => e.Code, e => new[] { e.Description });
            throw AppException.Validation(errors);
        }

        if (request.RoleIds != null)
        {
            var currentRoleIds = await context.UserRoles
                .Where(ur => ur.UserId == user.Id)
                .Select(ur => ur.RoleId)
                .ToListAsync(ct);

            var currentSet = currentRoleIds.ToHashSet(StringComparer.Ordinal);
            var targetSet = request.RoleIds
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id.Trim())
                .ToHashSet(StringComparer.Ordinal);

            if (!currentSet.SetEquals(targetSet))
            {
                if (!string.IsNullOrWhiteSpace(currentUserService.UserId))
                {
                    var canManageRoles = await permissionService.HasPermissionAsync(
                        currentUserService.UserId,
                        Permissions.Users.ManageRoles,
                        ct);
                    if (!canManageRoles)
                    {
                        throw AppException.Forbidden("You do not have permission to modify user role assignments.");
                    }
                }

                var targetRoles = await UserDomainHelpers.ValidateRequestedRolesAsync(
                    context,
                    permissionService,
                    currentUserService,
                    targetSet.ToList(),
                    currentSet,
                    ct);

                var removingAdminRole = await (
                    from r in context.Roles.AsNoTracking()
                    where currentSet.Contains(r.Id) && !targetSet.Contains(r.Id) && r.Name != null
                    select r.Name
                ).ToListAsync(ct);

                if (removingAdminRole.Any(SD.IsPlatformAdminRoleName))
                {
                    await UserDomainHelpers.EnsureNotLastPlatformAdminAsync(context, user.Id, ct);
                }

                await using var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

                var toRemove = await context.UserRoles
                    .Where(ur => ur.UserId == user.Id && !targetSet.Contains(ur.RoleId))
                    .ToListAsync(ct);
                context.UserRoles.RemoveRange(toRemove);

                var toAdd = targetRoles
                    .Where(r => !currentSet.Contains(r.Id))
                    .Select(r => new IdentityUserRole<string> { UserId = user.Id, RoleId = r.Id })
                    .ToList();
                context.UserRoles.AddRange(toAdd);

                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: "User.RolesUpdated",
                    EntityType: "User",
                    EntityId: user.Id,
                    TargetUserId: user.Id,
                    NewValues: new Dictionary<string, object?>
                    {
                        ["roles"] = targetRoles.Select(r => r.Name).ToList()
                    }), saveChanges: false, ct: ct);

                await context.SaveChangesAsync(ct);
                await permissionService.IncrementVersionAsync(ct);
                await tx.CommitAsync(ct);

                permissionService.InvalidateLocalCache();
            }
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "User.Updated",
            EntityType: "User",
            EntityId: user.Id,
            TargetUserId: user.Id,
            PreviousValues: prevValues,
            NewValues: new Dictionary<string, object?>
            {
                ["fullName"] = user.FullName,
                ["phoneNumber"] = user.PhoneNumber,
                ["nationalId"] = user.NationalId,
                ["preferredLanguage"] = user.PreferredLanguage
            }), saveChanges: true, ct: ct);

        return await sender.Send(new GetPlatformUserByIdQuery(user.Id), ct);
    }
}
