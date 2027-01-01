using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Common;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Plans.Queries.GetPlanActivity;

public record GetPlanActivityQuery(
    int PlanId,
    int PageNumber = 1,
    int PageSize = 15
) : IRequest<PagedResult<PlanActivityDto>>;

public class GetPlanActivityQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IHistoryLocalizer localizer)
    : IRequestHandler<GetPlanActivityQuery, PagedResult<PlanActivityDto>>
{
    public async Task<PagedResult<PlanActivityDto>> Handle(GetPlanActivityQuery request, CancellationToken ct)
    {
        var userId = currentUserService.UserId
            ?? throw AppException.Unauthorized("Authentication is required.");

        if (!await permissionService.HasPermissionAsync(userId, Permissions.Plans.ViewActivity, ct))
        {
            throw AppException.Forbidden("You do not have permission to view plan activity.");
        }

        var canViewSensitive = await permissionService.IsPlatformAdminAsync(userId, ct)
            || await permissionService.HasPermissionAsync(userId, Permissions.History.ViewSensitiveData, ct);

        var planIdStr = request.PlanId.ToString();
        var query = context.AuditLogs
            .AsNoTracking()
            .Where(a => a.Scope == HistoryScope.Platform && a.EntityType == "Plan" && a.EntityId == planIdStr);

        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var totalCount = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenBy(a => a.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .GroupJoin(
                context.ApplicationUsers.AsNoTracking(),
                a => a.ActorUserId,
                u => u.Id,
                (a, users) => new { Audit = a, Actor = users.FirstOrDefault() })
            .ToListAsync(ct);

        var items = rows.Select(x => new PlanActivityDto(
            Id: x.Audit.Id,
            Action: x.Audit.Action,
            ActorUserId: x.Audit.ActorUserId,
            ActorName: x.Actor?.FullName ?? x.Audit.ActorNameSnapshot,
            ActorEmail: canViewSensitive ? (x.Actor?.Email ?? x.Audit.ActorEmailSnapshot) : null,
            PreviousValuesJson: x.Audit.PreviousValuesJson,
            NewValuesJson: x.Audit.NewValuesJson,
            CreatedAt: x.Audit.CreatedAt,
            EventKey: x.Audit.EventKey,
            ActionKey: x.Audit.ActionKey,
            EventTitle: localizer.GetEventTitle(x.Audit.EventKey, x.Audit.Action),
            ActionLabel: localizer.GetActionLabel(x.Audit.ActionKey),
            Changes: HistoryQueryProjector.ParseChanges(
                x.Audit.PreviousValuesJson,
                x.Audit.NewValuesJson,
                localizer,
                canViewSensitive)
        )).ToList();

        return new PagedResult<PlanActivityDto>(items, pageNumber, pageSize, totalCount);
    }
}
