using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Queries.GetPlatformUserById;

public record GetPlatformUserByIdQuery(string UserId) : IRequest<UserDetailDto>;

public class GetPlatformUserByIdQueryHandler(
    IApplicationDbContext context,
    IPlatformPermissionService permissionService)
    : IRequestHandler<GetPlatformUserByIdQuery, UserDetailDto>
{
    public async Task<UserDetailDto> Handle(GetPlatformUserByIdQuery request, CancellationToken ct)
    {
        var user = await context.ApplicationUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == request.UserId, ct);

        if (user == null)
        {
            throw AppException.NotFound("User not found.");
        }

        var now = DateTime.UtcNow;

        var roles = await (
            from ur in context.UserRoles.AsNoTracking()
            join r in context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == user.Id
            orderby r.Name
            select new UserRoleSummaryDto(r.Id, r.Name ?? string.Empty, r.IsActive, r.IsSystemRole)
        ).ToListAsync(ct);

        var effectivePermissions = (await permissionService.GetEffectivePermissionsAsync(user.Id, ct))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        var memberships = await (
            from tm in context.TenantMembers.AsNoTracking()
            join t in context.Tenants.AsNoTracking() on tm.TenantId equals t.Id
            where tm.UserId == user.Id
            orderby tm.JoinedAt descending
            select new UserMembershipSummaryDto(
                tm.Id,
                tm.TenantId,
                t.Name,
                t.Slug,
                tm.Role,
                tm.JobTitle,
                tm.IsActive,
                tm.JoinedAt)
        ).ToListAsync(ct);

        var latestInvitation = await context.UserInvitations
            .AsNoTracking()
            .Where(inv => inv.UserId == user.Id)
            .OrderByDescending(inv => inv.CreatedAt)
            .FirstOrDefaultAsync(ct);

        string? invitedByName = null;
        if (latestInvitation != null && !string.IsNullOrWhiteSpace(latestInvitation.InvitedByUserId))
        {
            invitedByName = await context.ApplicationUsers
                .AsNoTracking()
                .Where(u => u.Id == latestInvitation.InvitedByUserId)
                .Select(u => u.FullName)
                .FirstOrDefaultAsync(ct);
        }

        var pendingEmail = await context.PendingEmailChanges
            .AsNoTracking()
            .Where(p => p.UserId == user.Id && p.CompletedAt == null && p.CancelledAt == null && p.ExpiresAt > now)
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => p.NewEmail)
            .FirstOrDefaultAsync(ct);

        var status = UserDomainHelpers.DeriveStatus(user, latestInvitation, now);

        UserInvitationSummaryDto? invitationDto = latestInvitation == null
            ? null
            : new UserInvitationSummaryDto(
                latestInvitation.Id,
                latestInvitation.InvitedEmail,
                latestInvitation.Status,
                latestInvitation.Status == InvitationStatus.Pending && latestInvitation.ExpiresAt <= now,
                latestInvitation.ExpiresAt,
                latestInvitation.CreatedAt,
                latestInvitation.SentAt,
                latestInvitation.AcceptedAt,
                latestInvitation.CancelledAt,
                latestInvitation.InvitedByUserId,
                invitedByName,
                latestInvitation.DeliveryFailed,
                latestInvitation.DeliveryError);

        return new UserDetailDto(
            user.Id,
            user.FullName,
            user.Email ?? string.Empty,
            pendingEmail,
            user.PhoneNumber,
            UserDomainHelpers.MaskNationalId(user.NationalId),
            user.PreferredLanguage,
            status,
            user.EmailConfirmed,
            !string.IsNullOrEmpty(user.PasswordHash),
            user.IsActivated,
            user.IsCurrentlyBlocked,
            user.BlockedAt,
            user.BlockedUntil,
            user.BlockedByUserId,
            user.BlockReason,
            user.IsLocked,
            user.LockoutEnd,
            user.AccessFailedCount,
            user.IsDeleted,
            user.DeletedAt,
            user.DeletedByUserId,
            user.LastLoginAt,
            user.CreatedAt,
            user.UpdatedAt,
            roles,
            effectivePermissions,
            memberships,
            invitationDto);
    }
}
