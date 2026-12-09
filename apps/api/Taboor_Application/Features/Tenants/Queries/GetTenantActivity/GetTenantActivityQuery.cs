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

namespace Taboor_Application.Features.Tenants.Queries.GetTenantActivity;

public record TenantActivityDto(
    Guid Id,
    string Action,
    string? ActorUserId,
    string? ActorName,
    string? ActorEmail,
    DateTime CreatedAt,
    string? EventKey,
    string? ActionKey,
    string? ModuleKey,
    string EventTitle,
    string ActionLabel,
    string ModuleLabel,
    string? Reason,
    IReadOnlyList<HistoryChangeItemDto> Changes
);

public record GetTenantActivityQuery(
    Guid TenantId,
    int PageNumber = 1,
    int PageSize = 15
) : IRequest<PagedResult<TenantActivityDto>>;

public class GetTenantActivityQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IHistoryLocalizer localizer)
    : IRequestHandler<GetTenantActivityQuery, PagedResult<TenantActivityDto>>
{
    public async Task<PagedResult<TenantActivityDto>> Handle(GetTenantActivityQuery request, CancellationToken ct)
    {
        var userId = currentUserService.UserId
            ?? throw AppException.Unauthorized("Authentication is required.");

        if (!await permissionService.HasPermissionAsync(userId, Permissions.Tenants.ViewActivity, ct))
        {
            throw AppException.Forbidden("You do not have permission to view tenant activity.");
        }

        var exists = await context.Tenants
            .AsNoTracking()
            .AnyAsync(t => t.Id == request.TenantId, ct);

        if (!exists)
        {
            throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");
        }

        var canViewSensitive = await permissionService.IsPlatformAdminAsync(userId, ct)
            || await permissionService.HasPermissionAsync(userId, Permissions.History.ViewSensitiveData, ct)
            || await permissionService.HasPermissionAsync(userId, Permissions.Tenants.ViewSensitiveData, ct);

        var tenantIdStr = request.TenantId.ToString();
        var query = context.AuditLogs
            .AsNoTracking()
            .Where(a => a.Scope == HistoryScope.Platform
                && (a.TenantId == request.TenantId || (a.EntityType == "Tenant" && a.EntityId == tenantIdStr)));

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

        var items = rows.Select(x => new TenantActivityDto(
            Id: x.Audit.Id,
            Action: x.Audit.Action,
            ActorUserId: x.Audit.ActorUserId,
            ActorName: x.Actor?.FullName ?? x.Audit.ActorNameSnapshot ?? localizer.GetSystemActorLabel(),
            ActorEmail: canViewSensitive ? (x.Actor?.Email ?? x.Audit.ActorEmailSnapshot) : null,
            CreatedAt: x.Audit.CreatedAt,
            EventKey: x.Audit.EventKey,
            ActionKey: x.Audit.ActionKey,
            ModuleKey: x.Audit.ModuleKey,
            EventTitle: localizer.GetEventTitle(x.Audit.EventKey, x.Audit.Action),
            ActionLabel: localizer.GetActionLabel(x.Audit.ActionKey),
            ModuleLabel: localizer.GetModuleLabel(x.Audit.ModuleKey),
            Reason: x.Audit.Reason,
            Changes: HistoryQueryProjector.ParseChanges(
                x.Audit.PreviousValuesJson,
                x.Audit.NewValuesJson,
                localizer,
                canViewSensitive)
        )).ToList();

        return new PagedResult<TenantActivityDto>(items, pageNumber, pageSize, totalCount);
    }
}
