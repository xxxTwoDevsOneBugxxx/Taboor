using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Users.Commands.RestoreUser;

public record RestoreUserCommand(string UserId) : IRequest<Unit>;

public class RestoreUserCommandHandler(
    IApplicationDbContext context,
    IPlatformPermissionService permissionService,
    ISessionValidationService sessionValidationService,
    IAuditLogService auditLogService)
    : IRequestHandler<RestoreUserCommand, Unit>
{
    public async Task<Unit> Handle(RestoreUserCommand request, CancellationToken ct)
    {
        var user = await context.ApplicationUsers.FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
        if (user == null)
        {
            throw AppException.NotFound("User not found.");
        }

        if (!user.IsDeleted)
        {
            throw AppException.Conflict("This user account is not deleted.");
        }

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // Preserve previous IsBlocked, BlockedUntil, and IsActivated states; never restore old sessions
        user.RestoreFromDeletion();

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "User.Restored",
            EntityType: "User",
            EntityId: user.Id,
            TargetUserId: user.Id,
            NewValues: new Dictionary<string, object?>
            {
                ["email"] = user.Email,
                ["isBlocked"] = user.IsCurrentlyBlocked,
                ["isActivated"] = user.IsActivated
            }), saveChanges: false, ct: ct);

        await context.SaveChangesAsync(ct);
        await permissionService.IncrementVersionAsync(ct);
        await transaction.CommitAsync(ct);

        sessionValidationService.InvalidateUser(user.Id);
        permissionService.InvalidateLocalCache();

        return Unit.Value;
    }
}
