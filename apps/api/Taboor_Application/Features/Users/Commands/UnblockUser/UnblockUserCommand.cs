using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Users.Commands.UnblockUser;

public record UnblockUserCommand(string UserId) : IRequest<Unit>;

public class UnblockUserCommandHandler(
    IApplicationDbContext context,
    ISessionValidationService sessionValidationService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService)
    : IRequestHandler<UnblockUserCommand, Unit>
{
    public async Task<Unit> Handle(UnblockUserCommand request, CancellationToken ct)
    {
        var user = await context.ApplicationUsers.FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
        if (user == null)
        {
            throw AppException.NotFound("User not found.");
        }

        if (!user.IsBlocked)
        {
            throw AppException.Conflict("This user account is not blocked.");
        }

        var prevReason = user.BlockReason;
        var prevUntil = user.BlockedUntil;

        user.ClearBlock();
        await context.SaveChangesAsync(ct);

        sessionValidationService.InvalidateUser(user.Id);
        permissionService.InvalidateAll();

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "User.Unblocked",
            EntityType: "User",
            EntityId: user.Id,
            TargetUserId: user.Id,
            PreviousValues: new Dictionary<string, object?>
            {
                ["reason"] = prevReason,
                ["blockedUntil"] = prevUntil
            }), saveChanges: true, ct: ct);

        return Unit.Value;
    }
}
