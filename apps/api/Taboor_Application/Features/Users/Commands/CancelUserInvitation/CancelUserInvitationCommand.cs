using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Commands.CancelUserInvitation;

public record CancelUserInvitationCommand(string UserId) : IRequest<Unit>;

public class CancelUserInvitationCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<CancelUserInvitationCommand, Unit>
{
    public async Task<Unit> Handle(CancelUserInvitationCommand request, CancellationToken ct)
    {
        var user = await context.ApplicationUsers.FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
        if (user == null)
        {
            throw AppException.NotFound("User not found.");
        }

        if (user.IsActivated)
        {
            throw AppException.Conflict("Cannot cancel invitation for an already activated account.");
        }

        var pendingInvitations = await context.UserInvitations
            .Where(inv => inv.UserId == user.Id && inv.Status == InvitationStatus.Pending)
            .ToListAsync(ct);

        if (pendingInvitations.Count == 0)
        {
            throw AppException.Conflict("No pending invitation found for this user.");
        }

        foreach (var inv in pendingInvitations)
        {
            inv.Cancel(currentUserService.UserId);
        }

        await context.SaveChangesAsync(ct);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "User.InvitationCancelled",
            EntityType: "UserInvitation",
            EntityId: pendingInvitations[0].Id.ToString(),
            TargetUserId: user.Id,
            NewValues: new Dictionary<string, object?> { ["cancelledCount"] = pendingInvitations.Count }),
            saveChanges: true,
            ct: ct);

        return Unit.Value;
    }
}
