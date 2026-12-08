using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Common;
using Taboor_Application.Features.History.DTOs;

namespace Taboor_Application.Features.History.Queries.SearchHistoryActors;

public sealed record SearchHistoryActorsQuery(string? Search = null) : IRequest<IReadOnlyList<HistoryActorOptionDto>>;

public sealed class SearchHistoryActorsQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
    : IRequestHandler<SearchHistoryActorsQuery, IReadOnlyList<HistoryActorOptionDto>>
{
    public async Task<IReadOnlyList<HistoryActorOptionDto>> Handle(SearchHistoryActorsQuery request, CancellationToken ct)
    {
        var access = await HistoryAuthorizationHelper.ResolvePlatformAccessAsync(
            currentUserService, permissionService, ct);

        var query = HistoryQueryProjector.ApplyPlatformScopeAndAuthorization(
                context.AuditLogs.AsNoTracking(),
                access.AllowedModules)
            .Where(a => a.ActorUserId != null);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(a =>
                (a.ActorNameSnapshot != null && a.ActorNameSnapshot.Contains(term))
                || (access.CanViewSensitiveData && a.ActorEmailSnapshot != null && a.ActorEmailSnapshot.Contains(term)));
        }

        var rows = await query
            .GroupBy(a => a.ActorUserId!)
            .Select(g => new
            {
                ActorUserId = g.Key,
                DisplayName = g.Max(x => x.ActorNameSnapshot) ?? g.Key,
                Email = g.Max(x => x.ActorEmailSnapshot),
                LatestAt = g.Max(x => x.CreatedAt)
            })
            .OrderByDescending(x => x.LatestAt)
            .Take(20)
            .ToListAsync(ct);

        return rows
            .Select(r => new HistoryActorOptionDto(
                r.ActorUserId,
                r.DisplayName,
                access.CanViewSensitiveData ? r.Email : null))
            .ToList();
    }
}
