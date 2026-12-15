using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Settings.Security;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Users.Commands.RevokeAllUserSessions;

public record RevokeAllUserSessionsCommand(string UserId) : IRequest<Unit>;

public class RevokeAllUserSessionsCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    ISessionValidationService sessionValidationService,
    IAuditLogService auditLogService,
    IPlatformSettingsService? platformSettingsService = null,
    ISecurityRuntimeService? securityRuntimeService = null)
    : IRequestHandler<RevokeAllUserSessionsCommand, Unit>
{
    public async Task<Unit> Handle(RevokeAllUserSessionsCommand request, CancellationToken ct)
    {
        var user = await context.ApplicationUsers.FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
        if (user == null)
        {
            throw AppException.NotFound("User not found.");
        }

        var activeTokens = await context.RefreshTokens
            .Where(rt => rt.UserId == user.Id && !rt.IsRevoked)
            .ToListAsync(ct);

        foreach (var rt in activeTokens)
        {
            rt.Revoke(currentUserService.UserId, "All sessions revoked by administrator");
        }

        user.MarkAllSessionsRevoked();
        await context.SaveChangesAsync(ct);
        sessionValidationService.InvalidateUser(user.Id);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "User.AllSessionsRevoked",
            EntityType: "User",
            EntityId: user.Id,
            TargetUserId: user.Id,
            Metadata: new Dictionary<string, object?> { ["revokedTokensCount"] = activeTokens.Count }),
            saveChanges: true,
            ct: ct);

        if (securityRuntimeService is not null && platformSettingsService is not null)
        {
            var secSettings = await platformSettingsService.GetSecuritySettingsAsync(ct);
            await securityRuntimeService.NotifySessionRevokedAsync(
                user,
                $"all:{user.Id}:{DateTime.UtcNow:yyyyMMddHHmmss}",
                secSettings,
                ct);
        }

        return Unit.Value;
    }
}
