using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Settings.Security;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Users.Commands.RevokeUserSession;

public record RevokeUserSessionCommand(string UserId, Guid SessionId) : IRequest<Unit>;

public class RevokeUserSessionCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    ISessionValidationService sessionValidationService,
    IAuditLogService auditLogService,
    IPlatformSettingsService? platformSettingsService = null,
    ISecurityRuntimeService? securityRuntimeService = null)
    : IRequestHandler<RevokeUserSessionCommand, Unit>
{
    public async Task<Unit> Handle(RevokeUserSessionCommand request, CancellationToken ct)
    {
        var userExists = await context.ApplicationUsers
            .AsNoTracking()
            .AnyAsync(u => u.Id == request.UserId, ct);

        if (!userExists)
        {
            throw AppException.NotFound("User not found.");
        }

        var tokens = await context.RefreshTokens
            .Where(rt => rt.UserId == request.UserId && rt.SessionId == request.SessionId && !rt.IsRevoked)
            .ToListAsync(ct);

        if (tokens.Count == 0)
        {
            throw AppException.NotFound("Active session not found.");
        }

        foreach (var rt in tokens)
        {
            rt.Revoke(currentUserService.UserId, "Revoked by administrator");
        }

        await context.SaveChangesAsync(ct);
        sessionValidationService.InvalidateUser(request.UserId);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "User.SessionRevoked",
            EntityType: "UserSession",
            EntityId: request.SessionId.ToString(),
            TargetUserId: request.UserId),
            saveChanges: true,
            ct: ct);

        if (securityRuntimeService is not null && platformSettingsService is not null)
        {
            var targetUser = await context.ApplicationUsers.FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
            if (targetUser is not null)
            {
                var secSettings = await platformSettingsService.GetSecuritySettingsAsync(ct);
                await securityRuntimeService.NotifySessionRevokedAsync(
                    targetUser,
                    request.SessionId.ToString(),
                    secSettings,
                    ct);
            }
        }

        return Unit.Value;
    }
}
