using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Plans.Queries.GetPlansSummary;

public record GetPlansSummaryQuery : IRequest<PlansSummaryDto>;

public class GetPlansSummaryQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
    : IRequestHandler<GetPlansSummaryQuery, PlansSummaryDto>
{
    public async Task<PlansSummaryDto> Handle(GetPlansSummaryQuery request, CancellationToken ct)
    {
        var totalPlans = await context.Plans.AsNoTracking().CountAsync(ct);
        var activePlans = await context.Plans.AsNoTracking().CountAsync(p => p.IsActive, ct);
        var inactivePlans = totalPlans - activePlans;

        var canViewSubscribers = !string.IsNullOrWhiteSpace(currentUserService.UserId)
            && await permissionService.HasPermissionAsync(currentUserService.UserId, Permissions.Plans.ViewSubscribers, ct);

        int? activeSubscribers = null;
        if (canViewSubscribers)
        {
            var now = DateTime.UtcNow;
            activeSubscribers = await context.TenantSubscriptions
                .AsNoTracking()
                .Where(s => s.Status == SubscriptionStatus.Active && s.EndDate >= now)
                .Select(s => s.TenantId)
                .Distinct()
                .CountAsync(ct);
        }

        return new PlansSummaryDto(
            totalPlans,
            activePlans,
            inactivePlans,
            activeSubscribers);
    }
}
