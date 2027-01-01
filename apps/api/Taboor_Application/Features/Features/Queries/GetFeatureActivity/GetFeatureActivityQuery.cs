using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Common;
using Taboor_Application.Features.History.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Queries.GetFeatureActivity;

public sealed record FeatureActivityDto(
    Guid Id,
    string Action,
    string? ActorUserId,
    string? ActorName,
    string? ActorEmail,
    bool IsSystemActor,
    DateTime CreatedAt,
    string? EventKey,
    string? ActionKey,
    string EventTitle,
    string ActionLabel,
    string? ResourceName,
    string? Reason,
    IReadOnlyList<HistoryChangeItemDto> Changes
);

public sealed record GetFeatureActivityQuery(
    string? FeatureKey = null,
    Guid? TenantId = null,
    int PageNumber = 1,
    int PageSize = 15
) : IRequest<PagedResult<FeatureActivityDto>>;

public sealed class GetFeatureActivityQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IHistoryLocalizer localizer)
    : IRequestHandler<GetFeatureActivityQuery, PagedResult<FeatureActivityDto>>
{
    public async Task<PagedResult<FeatureActivityDto>> Handle(GetFeatureActivityQuery request, CancellationToken ct)
    {
        var page = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var canViewSensitive = false;
        if (!string.IsNullOrWhiteSpace(currentUserService.UserId))
        {
            canViewSensitive = await permissionService.IsPlatformAdminAsync(currentUserService.UserId, ct)
                || await permissionService.HasPermissionAsync(currentUserService.UserId, Permissions.History.ViewSensitiveData, ct);
        }

        var query = context.AuditLogs
            .AsNoTracking()
            .Where(l => l.Scope == HistoryScope.Platform && l.ModuleKey == HistoryModuleKeys.Features);

        if (!string.IsNullOrWhiteSpace(request.FeatureKey))
        {
            var key = request.FeatureKey.Trim();
            query = query.Where(l => l.EntityId == key || l.ResourceNameSnapshot == key);
        }

        if (request.TenantId.HasValue)
        {
            query = query.Where(l => l.TenantId == request.TenantId.Value);
        }

        var total = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(l => l.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(l =>
        {
            var isSystem = string.IsNullOrWhiteSpace(l.ActorUserId);
            var actorName = isSystem ? localizer.GetSystemActorLabel() : (l.ActorNameSnapshot ?? l.ActorUserId);
            var actorEmail = canViewSensitive && !isSystem ? l.ActorEmailSnapshot : null;
            var eventKey = l.EventKey ?? string.Empty;
            var actionKey = l.ActionKey ?? HistoryActionKeys.Update;

            return new FeatureActivityDto(
                Id: l.Id,
                Action: l.Action,
                ActorUserId: l.ActorUserId,
                ActorName: actorName,
                ActorEmail: actorEmail,
                IsSystemActor: isSystem,
                CreatedAt: l.CreatedAt,
                EventKey: l.EventKey,
                ActionKey: l.ActionKey,
                EventTitle: localizer.GetEventTitle(eventKey, l.Action),
                ActionLabel: localizer.GetActionLabel(actionKey),
                ResourceName: l.ResourceNameSnapshot,
                Reason: l.Reason,
                Changes: HistoryQueryProjector.ParseChanges(l.PreviousValuesJson, l.NewValuesJson, localizer, canViewSensitive));
        }).ToList();

        return new PagedResult<FeatureActivityDto>(items, page, pageSize, total);
    }
}
