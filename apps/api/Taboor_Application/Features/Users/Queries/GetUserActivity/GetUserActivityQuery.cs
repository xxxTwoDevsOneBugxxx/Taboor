using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Users.DTOs;

namespace Taboor_Application.Features.Users.Queries.GetUserActivity;

public record GetUserActivityQuery(
    string UserId,
    int PageNumber = 1,
    int PageSize = 20
) : IRequest<PagedResult<UserAuditLogDto>>;

public class GetUserActivityQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetUserActivityQuery, PagedResult<UserAuditLogDto>>
{
    public async Task<PagedResult<UserAuditLogDto>> Handle(GetUserActivityQuery request, CancellationToken ct)
    {
        var exists = await context.ApplicationUsers
            .AsNoTracking()
            .AnyAsync(u => u.Id == request.UserId, ct);

        if (!exists)
        {
            throw AppException.NotFound("User not found.");
        }

        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = context.AuditLogs
            .AsNoTracking()
            .Where(a => a.TargetUserId == request.UserId)
            .OrderByDescending(a => a.CreatedAt);

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new UserAuditLogDto(
                a.Id,
                a.ActorUserId,
                a.ActorEmailSnapshot,
                a.ActorNameSnapshot,
                a.Action,
                a.EntityType,
                a.EntityId,
                a.PreviousValuesJson,
                a.NewValuesJson,
                a.MetadataJson,
                a.IpAddress,
                a.Outcome,
                a.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<UserAuditLogDto>(items, pageNumber, pageSize, totalCount);
    }
}
