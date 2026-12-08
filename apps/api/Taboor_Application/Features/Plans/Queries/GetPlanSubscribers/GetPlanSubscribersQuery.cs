using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Plans.Queries.GetPlanSubscribers;

public record GetPlanSubscribersQuery(
    int PlanId,
    int PageNumber = 1,
    int PageSize = 10,
    string? Search = null,
    SubscriptionStatus? Status = null
) : IRequest<PagedResult<PlanSubscriberDto>>;

public class GetPlanSubscribersQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
    : IRequestHandler<GetPlanSubscribersQuery, PagedResult<PlanSubscriberDto>>
{
    public async Task<PagedResult<PlanSubscriberDto>> Handle(GetPlanSubscribersQuery request, CancellationToken ct)
    {
        var userId = currentUserService.UserId
            ?? throw AppException.Unauthorized("Authentication is required.");

        if (!await permissionService.HasPermissionAsync(userId, Permissions.Plans.ViewSubscribers, ct))
        {
            throw AppException.Forbidden("You do not have permission to view plan subscribers.");
        }

        var planExists = await context.Plans.AsNoTracking().AnyAsync(p => p.Id == request.PlanId, ct);
        if (!planExists)
        {
            throw AppException.NotFound($"Plan with ID {request.PlanId} was not found.");
        }

        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => s.PlanId == request.PlanId);

        if (request.Status.HasValue)
        {
            query = query.Where(s => s.Status == request.Status.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(s =>
                s.Tenant.Name.ToLower().Contains(term) ||
                s.Tenant.Slug.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(s => s.StartDate)
            .ThenByDescending(s => s.CreatedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(s => new PlanSubscriberDto(
                s.Id,
                s.TenantId,
                s.Tenant.Name,
                s.Tenant.Slug,
                s.Tenant.Status,
                s.Status,
                s.BillingCycle,
                s.AgreedPrice,
                s.Currency,
                s.StartDate,
                s.EndDate,
                s.TrialEndsAt,
                s.TermsCapturedAt))
            .ToListAsync(ct);

        return new PagedResult<PlanSubscriberDto>(items, pageNumber, pageSize, totalCount);
    }
}
