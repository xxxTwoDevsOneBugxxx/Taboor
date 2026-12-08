using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Plans.DTOs;

namespace Taboor_Application.Features.Plans.Queries.GetPlanActivity;

public record GetPlanActivityQuery(
    int PlanId,
    int PageNumber = 1,
    int PageSize = 15
) : IRequest<PagedResult<PlanActivityDto>>;

public class GetPlanActivityQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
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

        var planIdStr = request.PlanId.ToString();
        var query = context.AuditLogs
            .AsNoTracking()
            .Where(a => a.EntityType == "Plan" && a.EntityId == planIdStr);

        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .GroupJoin(
                context.ApplicationUsers.AsNoTracking(),
                a => a.ActorUserId,
                u => u.Id,
                (a, users) => new { Audit = a, Actor = users.FirstOrDefault() })
            .Select(x => new PlanActivityDto(
                x.Audit.Id,
                x.Audit.Action,
                x.Audit.ActorUserId,
                x.Actor != null ? x.Actor.FullName : null,
                x.Actor != null ? x.Actor.Email : null,
                x.Audit.PreviousValuesJson,
                x.Audit.NewValuesJson,
                x.Audit.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<PlanActivityDto>(items, pageNumber, pageSize, totalCount);
    }
}
