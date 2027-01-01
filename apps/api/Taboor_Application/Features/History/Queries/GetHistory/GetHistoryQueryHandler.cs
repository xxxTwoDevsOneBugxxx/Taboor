using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Common;
using Taboor_Application.Features.History.DTOs;
using Taboor_Application.Features.History.Registry;

namespace Taboor_Application.Features.History.Queries.GetHistory;

public sealed class GetHistoryQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IHistoryLocalizer localizer)
    : IRequestHandler<GetHistoryQuery, HistoryPagedResponseDto>
{
    public async Task<HistoryPagedResponseDto> Handle(GetHistoryQuery request, CancellationToken ct)
    {
        var access = await HistoryAuthorizationHelper.ResolvePlatformAccessAsync(
            currentUserService, permissionService, ct);

        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var pageNumber = Math.Max(1, request.PageNumber);

        var query = HistoryQueryProjector.ApplyPlatformScopeAndAuthorization(
            context.AuditLogs.AsNoTracking(),
            access.AllowedModules);

        if (!string.IsNullOrWhiteSpace(request.ModuleKey))
        {
            var mod = request.ModuleKey.Trim().ToLowerInvariant();
            if (!access.AllowedModules.Contains(mod))
            {
                return new HistoryPagedResponseDto([], 0, pageNumber, pageSize, 0);
            }
            query = query.Where(a => a.ModuleKey == mod);
        }

        if (!string.IsNullOrWhiteSpace(request.ActionKey))
        {
            var act = request.ActionKey.Trim().ToLowerInvariant();
            query = query.Where(a => a.ActionKey == act);
        }

        if (request.ViewsOnly == true)
        {
            query = query.Where(a => a.ActionKey == HistoryActionKeys.View);
        }
        else if (request.ViewsOnly == false)
        {
            query = query.Where(a => a.ActionKey != HistoryActionKeys.View);
        }

        if (!string.IsNullOrWhiteSpace(request.ActorUserId))
        {
            var actorId = request.ActorUserId.Trim();
            query = query.Where(a => a.ActorUserId == actorId);
        }

        var (fromBound, toBound) = ResolveDateRange(request.DatePreset, request.FromUtc, request.ToUtc, request.TzOffsetMinutes);
        if (fromBound.HasValue)
        {
            query = query.Where(a => a.CreatedAt >= fromBound.Value);
        }
        if (toBound.HasValue)
        {
            query = query.Where(a => a.CreatedAt <= toBound.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            var matchingEventKeys = localizer.ResolveMatchingEventKeys(term).ToArray();
            var matchingModuleKeys = localizer.ResolveMatchingModuleKeys(term).ToArray();
            var matchingActionKeys = localizer.ResolveMatchingActionKeys(term).ToArray();

            query = query.Where(a =>
                (a.ActorNameSnapshot != null && a.ActorNameSnapshot.Contains(term))
                || (access.CanViewSensitiveData && a.ActorEmailSnapshot != null && a.ActorEmailSnapshot.Contains(term))
                || (a.ResourceNameSnapshot != null && a.ResourceNameSnapshot.Contains(term))
                || a.EntityId.Contains(term)
                || a.Action.Contains(term)
                || matchingEventKeys.Contains(a.EventKey)
                || matchingModuleKeys.Contains(a.ModuleKey)
                || matchingActionKeys.Contains(a.ActionKey));
        }

        var totalCount = await query.CountAsync(ct);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);
        if (totalPages > 0 && pageNumber > totalPages)
        {
            pageNumber = totalPages;
        }

        var isAsc = string.Equals(request.SortDirection, "asc", StringComparison.OrdinalIgnoreCase);
        var ordered = (request.SortBy?.Trim().ToLowerInvariant()) switch
        {
            "actor" => isAsc
                ? query.OrderBy(a => a.ActorNameSnapshot).ThenByDescending(a => a.CreatedAt).ThenBy(a => a.Id)
                : query.OrderByDescending(a => a.ActorNameSnapshot).ThenByDescending(a => a.CreatedAt).ThenBy(a => a.Id),
            "module" => isAsc
                ? query.OrderBy(a => a.ModuleKey).ThenByDescending(a => a.CreatedAt).ThenBy(a => a.Id)
                : query.OrderByDescending(a => a.ModuleKey).ThenByDescending(a => a.CreatedAt).ThenBy(a => a.Id),
            "action" => isAsc
                ? query.OrderBy(a => a.ActionKey).ThenByDescending(a => a.CreatedAt).ThenBy(a => a.Id)
                : query.OrderByDescending(a => a.ActionKey).ThenByDescending(a => a.CreatedAt).ThenBy(a => a.Id),
            _ => isAsc
                ? query.OrderBy(a => a.CreatedAt).ThenBy(a => a.Id)
                : query.OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Id)
        };

        var pagedIds = await ordered
            .Select(a => a.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        if (pagedIds.Count == 0)
        {
            return new HistoryPagedResponseDto([], totalCount, pageNumber, pageSize, totalPages);
        }

        var rowsById = await context.AuditLogs
            .AsNoTracking()
            .Where(a => pagedIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, ct);

        var items = pagedIds
            .Where(rowsById.ContainsKey)
            .Select(id => HistoryQueryProjector.ToItemDto(
                rowsById[id], localizer, access.AllowedModules, access.CanViewSensitiveData))
            .ToList();

        return new HistoryPagedResponseDto(items, totalCount, pageNumber, pageSize, totalPages);
    }

    public static (DateTime? fromUtc, DateTime? toUtc) ResolveDateRange(
        string? preset,
        DateTime? fromUtc,
        DateTime? toUtc,
        int tzOffsetMinutes)
    {
        if (fromUtc.HasValue || toUtc.HasValue)
        {
            static DateTime NormalizeUtc(DateTime dt) => dt.Kind switch
            {
                DateTimeKind.Utc => dt,
                DateTimeKind.Local => dt.ToUniversalTime(),
                _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc)
            };

            return (fromUtc.HasValue ? NormalizeUtc(fromUtc.Value) : null,
                    toUtc.HasValue ? NormalizeUtc(toUtc.Value) : null);
        }

        if (string.IsNullOrWhiteSpace(preset))
            return (null, null);

        var clampedOffset = Math.Clamp(tzOffsetMinutes, -840, 840);
        var nowUtc = DateTime.UtcNow;
        var localNow = nowUtc.AddMinutes(-clampedOffset);
        var localTodayStart = localNow.Date;
        var utcTodayStart = localTodayStart.AddMinutes(clampedOffset);

        return preset.Trim().ToLowerInvariant() switch
        {
            "today" => (utcTodayStart, utcTodayStart.AddDays(1).AddTicks(-1)),
            "yesterday" => (utcTodayStart.AddDays(-1), utcTodayStart.AddTicks(-1)),
            "last7days" => (utcTodayStart.AddDays(-6), utcTodayStart.AddDays(1).AddTicks(-1)),
            "last30days" => (utcTodayStart.AddDays(-29), utcTodayStart.AddDays(1).AddTicks(-1)),
            _ => (null, null)
        };
    }
}
