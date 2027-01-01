using System.Data;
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

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        user.ClearBlock();

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "User.Unblocked",
            EntityType: "User",
            EntityId: user.Id,
            TargetUserId: user.Id,
            PreviousValues: new Dictionary<string, object?>
            {
                ["reason"] = prevReason,
                ["blockedUntil"] = prevUntil
            }), saveChanges: false, ct: ct);

        await context.SaveChangesAsync(ct);
        await permissionService.IncrementVersionAsync(ct);
        await transaction.CommitAsync(ct);

        sessionValidationService.InvalidateUser(user.Id);
        permissionService.InvalidateLocalCache();

        return Unit.Value;
    }
}
