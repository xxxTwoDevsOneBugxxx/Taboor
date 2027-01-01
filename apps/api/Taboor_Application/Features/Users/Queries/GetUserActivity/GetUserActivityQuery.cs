using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Common;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Queries.GetUserActivity;

public record GetUserActivityQuery(
    string UserId,
    int PageNumber = 1,
    int PageSize = 20
) : IRequest<PagedResult<UserAuditLogDto>>;

public class GetUserActivityQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IHistoryLocalizer localizer)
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

        var canViewSensitive = false;
        if (!string.IsNullOrWhiteSpace(currentUserService.UserId))
        {
            canViewSensitive = await permissionService.IsPlatformAdminAsync(currentUserService.UserId, ct)
                || await permissionService.HasPermissionAsync(currentUserService.UserId, Permissions.History.ViewSensitiveData, ct);
        }

        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = context.AuditLogs
            .AsNoTracking()
            .Where(a => a.Scope == HistoryScope.Platform && a.TargetUserId == request.UserId)
            .OrderByDescending(a => a.CreatedAt)
            .ThenBy(a => a.Id);

        var totalCount = await query.CountAsync(ct);

        var rows = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(a => new UserAuditLogDto(
            Id: a.Id,
            ActorUserId: a.ActorUserId,
            ActorEmailSnapshot: canViewSensitive ? a.ActorEmailSnapshot : null,
            ActorNameSnapshot: a.ActorNameSnapshot,
            Action: a.Action,
            EntityType: a.EntityType,
            EntityId: a.EntityId,
            PreviousValuesJson: a.PreviousValuesJson,
            NewValuesJson: a.NewValuesJson,
            MetadataJson: canViewSensitive ? a.MetadataJson : null,
            IpAddress: canViewSensitive ? a.IpAddress : null,
            Outcome: a.Outcome,
            CreatedAt: a.CreatedAt,
            EventKey: a.EventKey,
            ActionKey: a.ActionKey,
            EventTitle: localizer.GetEventTitle(a.EventKey, a.Action),
            ActionLabel: localizer.GetActionLabel(a.ActionKey),
            Changes: HistoryQueryProjector.ParseChanges(
                a.PreviousValuesJson,
                a.NewValuesJson,
                localizer,
                canViewSensitive)
        )).ToList();

        return new PagedResult<UserAuditLogDto>(items, pageNumber, pageSize, totalCount);
    }
}
