using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Users.DTOs;

namespace Taboor_Application.Features.Users.Queries.GetUserSessions;

public record GetUserSessionsQuery(string UserId) : IRequest<IReadOnlyList<UserSessionDto>>;

public class GetUserSessionsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetUserSessionsQuery, IReadOnlyList<UserSessionDto>>
{
    public async Task<IReadOnlyList<UserSessionDto>> Handle(GetUserSessionsQuery request, CancellationToken ct)
    {
        var exists = await context.ApplicationUsers
            .AsNoTracking()
            .AnyAsync(u => u.Id == request.UserId, ct);

        if (!exists)
        {
            throw AppException.NotFound("User not found.");
        }

        var now = DateTime.UtcNow;
        var activeTokens = await context.RefreshTokens
            .AsNoTracking()
            .Where(rt => rt.UserId == request.UserId && !rt.IsRevoked && rt.Expiry > now)
            .OrderByDescending(rt => rt.LastActiveAt)
            .ToListAsync(ct);

        return activeTokens
            .GroupBy(rt => rt.SessionId)
            .Select(g =>
            {
                var latest = g.OrderByDescending(t => t.LastActiveAt).First();
                var earliest = g.OrderBy(t => t.CreatedAt).First();
                return new UserSessionDto(
                    g.Key,
                    latest.ClientType,
                    latest.DeviceName,
                    latest.OperatingSystem,
                    latest.Browser,
                    latest.IpAddress,
                    earliest.CreatedAt,
                    latest.LastActiveAt,
                    latest.Expiry);
            })
            .OrderByDescending(s => s.LastActiveAt)
            .ToList();
    }
}
