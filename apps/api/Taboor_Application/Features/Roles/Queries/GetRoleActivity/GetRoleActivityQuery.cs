using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Common;
using Taboor_Application.Features.History.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Roles.Queries.GetRoleActivity;

public sealed record RoleActivityDto(
    Guid Id,
    string Action,
    string? ActorUserId,
    string ActorDisplayName,
    string? ActorEmail,
    string EventKey,
    string ActionKey,
    string EventTitle,
    string ActionLabel,
    string Outcome,
    string OutcomeLabel,
    DateTime CreatedAt,
    IReadOnlyList<HistoryChangeItemDto> Changes
);

public sealed record GetRoleActivityQuery(
    string RoleId,
    int PageNumber = 1,
    int PageSize = 15
) : IRequest<PagedResult<RoleActivityDto>>;

public sealed class GetRoleActivityQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IHistoryLocalizer localizer)
    : IRequestHandler<GetRoleActivityQuery, PagedResult<RoleActivityDto>>
{
    public async Task<PagedResult<RoleActivityDto>> Handle(GetRoleActivityQuery request, CancellationToken ct)
    {
        var userId = currentUserService.UserId
            ?? throw AppException.Unauthorized("Authentication is required.");

        var roleExists = await context.Roles
            .AsNoTracking()
            .AnyAsync(r => r.Id == request.RoleId, ct);

        if (!roleExists)
        {
            throw AppException.NotFound("Role not found.");
        }

        var canViewSensitive = await permissionService.IsPlatformAdminAsync(userId, ct)
            || await permissionService.HasPermissionAsync(userId, Permissions.History.ViewSensitiveData, ct);

        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = context.AuditLogs
            .AsNoTracking()
            .Where(a => a.Scope == HistoryScope.Platform && a.EntityType == "Role" && a.EntityId == request.RoleId);

        var totalCount = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenBy(a => a.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(a => new RoleActivityDto(
            Id: a.Id,
            Action: a.Action,
            ActorUserId: a.ActorUserId,
            ActorDisplayName: !string.IsNullOrWhiteSpace(a.ActorNameSnapshot)
                ? a.ActorNameSnapshot
                : (!string.IsNullOrWhiteSpace(a.ActorEmailSnapshot) ? a.ActorEmailSnapshot : (a.ActorUserId ?? localizer.GetSystemActorLabel())),
            ActorEmail: canViewSensitive ? a.ActorEmailSnapshot : null,
            EventKey: a.EventKey,
            ActionKey: a.ActionKey,
            EventTitle: localizer.GetEventTitle(a.EventKey, a.Action),
            ActionLabel: localizer.GetActionLabel(a.ActionKey),
            Outcome: a.Outcome,
            OutcomeLabel: localizer.GetOutcomeLabel(a.Outcome),
            CreatedAt: a.CreatedAt,
            Changes: HistoryQueryProjector.ParseChanges(a.PreviousValuesJson, a.NewValuesJson, localizer, canViewSensitive)
        )).ToList();

        return new PagedResult<RoleActivityDto>(items, pageNumber, pageSize, totalCount);
    }
}
