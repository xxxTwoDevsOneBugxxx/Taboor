using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Commands.SoftDeleteUser;

public record SoftDeleteUserCommand(string UserId) : IRequest<Unit>;

public class SoftDeleteUserCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    ISessionValidationService sessionValidationService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService)
    : IRequestHandler<SoftDeleteUserCommand, Unit>
{
    public async Task<Unit> Handle(SoftDeleteUserCommand request, CancellationToken ct)
    {
        if (currentUserService.UserId == request.UserId)
        {
            throw AppException.Forbidden("You cannot delete your own account.");
        }

        var user = await context.ApplicationUsers.FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
        if (user == null)
        {
            throw AppException.NotFound("User not found.");
        }

        if (user.IsDeleted)
        {
            throw AppException.Conflict("This user account is already deleted.");
        }

        await UserDomainHelpers.EnsureNotLastPlatformAdminAsync(context, user.Id, ct);

        // Protect sole active tenant owner invariant
        var ownerMemberships = await context.TenantMembers
            .AsNoTracking()
            .Where(tm => tm.UserId == user.Id && tm.IsActive && tm.Role == TenantRole.Owner)
            .Select(tm => tm.TenantId)
            .ToListAsync(ct);

        foreach (var tenantId in ownerMemberships)
        {
            var hasOtherOwner = await context.TenantMembers
                .AsNoTracking()
                .AnyAsync(tm => tm.TenantId == tenantId
                    && tm.UserId != user.Id
                    && tm.IsActive
                    && tm.Role == TenantRole.Owner, ct);

            if (!hasOtherOwner)
            {
                throw AppException.Conflict("Cannot delete a user who is the sole active owner of a business tenant.");
            }
        }

        user.MarkSoftDeleted(currentUserService.UserId);

        // Revoke active sessions
        var activeTokens = await context.RefreshTokens
            .Where(rt => rt.UserId == user.Id && !rt.IsRevoked)
            .ToListAsync(ct);
        foreach (var rt in activeTokens)
        {
            rt.Revoke(currentUserService.UserId, "Account soft-deleted");
        }

        // Invalidate pending invitations & pending email changes & OTP codes
        var pendingInvites = await context.UserInvitations
            .Where(inv => inv.UserId == user.Id && inv.Status == InvitationStatus.Pending)
            .ToListAsync(ct);
        foreach (var inv in pendingInvites)
        {
            inv.Revoke(currentUserService.UserId);
        }

        var pendingEmails = await context.PendingEmailChanges
            .Where(p => p.UserId == user.Id && p.CompletedAt == null && p.CancelledAt == null)
            .ToListAsync(ct);
        foreach (var p in pendingEmails)
        {
            p.Cancel();
        }

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            var normalizedEmail = user.Email.Trim().ToLowerInvariant();
            var activeOtps = await context.OtpCodes
                .Where(o => o.Email == normalizedEmail && !o.IsUsed)
                .ToListAsync(ct);
            foreach (var otp in activeOtps)
            {
                otp.Invalidate();
            }
        }

        await context.SaveChangesAsync(ct);
        sessionValidationService.InvalidateUser(user.Id);
        permissionService.InvalidateAll();

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "User.SoftDeleted",
            EntityType: "User",
            EntityId: user.Id,
            TargetUserId: user.Id,
            NewValues: new Dictionary<string, object?> { ["email"] = user.Email }),
            saveChanges: true,
            ct: ct);

        return Unit.Value;
    }
}
