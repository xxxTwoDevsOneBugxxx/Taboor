using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Plans.Common;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Plans.Queries.GetPlanById;

public class GetPlanByIdQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
    : IRequestHandler<GetPlanByIdQuery, PlanDto>
{
    public async Task<PlanDto> Handle(GetPlanByIdQuery request, CancellationToken ct)
    {
        var plan = await context.Plans
            .AsNoTracking()
            .Include(p => p.Prices)
            .FirstOrDefaultAsync(p => p.Id == request.Id, ct);

        if (plan is null)
        {
            throw AppException.NotFound($"Plan with ID ({request.Id}) was not found.");
        }

        var canViewSubscribers = !string.IsNullOrWhiteSpace(currentUserService.UserId)
            && await permissionService.HasPermissionAsync(currentUserService.UserId, Permissions.Plans.ViewSubscribers, ct);

        if (!canViewSubscribers)
        {
            return PlanMappingAndValidationHelper.ToDto(plan);
        }

        var now = DateTime.UtcNow;
        var stats = await context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => s.PlanId == plan.Id)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Active = g.Where(s => s.Status == SubscriptionStatus.Active && s.EndDate >= now).Select(s => s.TenantId).Distinct().Count(),
                Trialing = g.Where(s => s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now).Select(s => s.TenantId).Distinct().Count()
            })
            .FirstOrDefaultAsync(ct);

        return PlanMappingAndValidationHelper.ToDto(
            plan,
            stats?.Active ?? 0,
            stats?.Trialing ?? 0,
            stats?.Total ?? 0);
    }
}
