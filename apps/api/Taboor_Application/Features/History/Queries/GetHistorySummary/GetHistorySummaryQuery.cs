using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Common;
using Taboor_Application.Features.History.DTOs;
using Taboor_Application.Features.History.Queries.GetHistory;
using Taboor_Application.Features.History.Registry;

namespace Taboor_Application.Features.History.Queries.GetHistorySummary;

public sealed record GetHistorySummaryQuery(int TzOffsetMinutes = 0) : IRequest<HistorySummaryDto>;

public sealed class GetHistorySummaryQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
    : IRequestHandler<GetHistorySummaryQuery, HistorySummaryDto>
{
    public async Task<HistorySummaryDto> Handle(GetHistorySummaryQuery request, CancellationToken ct)
    {
        var access = await HistoryAuthorizationHelper.ResolvePlatformAccessAsync(
            currentUserService, permissionService, ct);

        var baseQuery = HistoryQueryProjector.ApplyPlatformScopeAndAuthorization(
            context.AuditLogs.AsNoTracking(),
            access.AllowedModules);

        var (todayStartUtc, todayEndUtc) = GetHistoryQueryHandler.ResolveDateRange(
            "today", null, null, request.TzOffsetMinutes);

        var start = todayStartUtc!.Value;
        var end = todayEndUtc!.Value;

        var agg = await baseQuery
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.LongCount(),
                Today = g.LongCount(a => a.CreatedAt >= start && a.CreatedAt <= end),
                Views = g.LongCount(a => a.ActionKey == HistoryActionKeys.View)
            })
            .FirstOrDefaultAsync(ct);

        var total = agg?.Total ?? 0L;
        var today = agg?.Today ?? 0L;
        var viewActivity = agg?.Views ?? 0L;
        var dataChanges = total - viewActivity;

        return new HistorySummaryDto(
            TotalRecords: total,
            TodayActivity: today,
            DataChanges: dataChanges,
            ViewActivity: viewActivity);
    }
}
