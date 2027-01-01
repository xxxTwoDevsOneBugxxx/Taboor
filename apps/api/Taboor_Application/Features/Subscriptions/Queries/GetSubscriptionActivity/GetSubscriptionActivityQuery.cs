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

namespace Taboor_Application.Features.Subscriptions.Queries.GetSubscriptionActivity;

public record SubscriptionActivityDto(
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
    string? Reason,
    IReadOnlyList<HistoryChangeItemDto> Changes
);

public record GetSubscriptionActivityQuery(
    Guid SubscriptionId,
    int PageNumber = 1,
    int PageSize = 15
) : IRequest<PagedResult<SubscriptionActivityDto>>;

public class GetSubscriptionActivityQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IHistoryLocalizer localizer)
    : IRequestHandler<GetSubscriptionActivityQuery, PagedResult<SubscriptionActivityDto>>
{
    public async Task<PagedResult<SubscriptionActivityDto>> Handle(
        GetSubscriptionActivityQuery request,
        CancellationToken ct)
    {
        var userId = currentUserService.UserId
            ?? throw AppException.Unauthorized("Authentication is required.");

        if (!await permissionService.HasPermissionAsync(userId, Permissions.Subscriptions.ViewActivity, ct))
        {
            throw AppException.Forbidden("You do not have permission to view subscription activity.");
        }

        var sub = await context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => s.Id == request.SubscriptionId)
            .Select(s => new { s.Id, s.TenantId })
            .FirstOrDefaultAsync(ct);

        if (sub is null)
        {
            throw AppException.NotFound($"Subscription with ID ({request.SubscriptionId}) was not found.");
        }

        var canViewSensitive = await permissionService.IsPlatformAdminAsync(userId, ct)
            || await permissionService.HasPermissionAsync(userId, Permissions.History.ViewSensitiveData, ct);

        var subIdStr = sub.Id.ToString();
        var query = context.AuditLogs
            .AsNoTracking()
            .Where(a => a.Scope == HistoryScope.Platform &&
                        a.ModuleKey == HistoryModuleKeys.Subscriptions &&
                        (a.EntityId == subIdStr || (a.TenantId == sub.TenantId && a.EntityType == "Plan")));

        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var totalCount = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .GroupJoin(
                context.ApplicationUsers.AsNoTracking(),
                a => a.ActorUserId,
                u => u.Id,
                (a, users) => new { Audit = a, Actor = users.FirstOrDefault() })
            .ToListAsync(ct);

        var items = rows.Select(x =>
        {
            var isSystem = string.IsNullOrWhiteSpace(x.Audit.ActorUserId);
            return new SubscriptionActivityDto(
                Id: x.Audit.Id,
                Action: x.Audit.Action,
                ActorUserId: x.Audit.ActorUserId,
                ActorName: isSystem
                    ? localizer.GetSystemActorLabel()
                    : (x.Actor?.FullName ?? x.Audit.ActorNameSnapshot),
                ActorEmail: canViewSensitive && !isSystem
                    ? (x.Actor?.Email ?? x.Audit.ActorEmailSnapshot)
                    : null,
                IsSystemActor: isSystem,
                CreatedAt: x.Audit.CreatedAt,
                EventKey: x.Audit.EventKey,
                ActionKey: x.Audit.ActionKey,
                EventTitle: localizer.GetEventTitle(x.Audit.EventKey, x.Audit.Action),
                ActionLabel: localizer.GetActionLabel(x.Audit.ActionKey),
                Reason: x.Audit.Reason,
                Changes: HistoryQueryProjector.ParseChanges(
                    x.Audit.PreviousValuesJson,
                    x.Audit.NewValuesJson,
                    localizer,
                    canViewSensitive));
        }).ToList();

        return new PagedResult<SubscriptionActivityDto>(items, pageNumber, pageSize, totalCount);
    }
}
