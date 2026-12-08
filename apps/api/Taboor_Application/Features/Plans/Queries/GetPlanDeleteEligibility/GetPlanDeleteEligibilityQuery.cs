using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Plans.Queries.GetPlanDeleteEligibility;

public record GetPlanDeleteEligibilityQuery(int PlanId) : IRequest<PlanDeletionEligibilityDto>;

public class GetPlanDeleteEligibilityQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
    : IRequestHandler<GetPlanDeleteEligibilityQuery, PlanDeletionEligibilityDto>
{
    public async Task<PlanDeletionEligibilityDto> Handle(GetPlanDeleteEligibilityQuery request, CancellationToken ct)
    {
        var plan = await context.Plans
            .AsNoTracking()
            .Where(p => p.Id == request.PlanId)
            .Select(p => new { p.Id, p.IsActive })
            .FirstOrDefaultAsync(ct);

        if (plan is null)
        {
            throw AppException.NotFound($"Plan with ID {request.PlanId} was not found.");
        }

        var hasSubscriptions = await context.TenantSubscriptions
            .AsNoTracking()
            .AnyAsync(s => s.PlanId == plan.Id, ct);

        var hasTermHistory = await context.TenantSubscriptionTermHistories
            .AsNoTracking()
            .AnyAsync(h => h.PlanId == plan.Id, ct);

        var canViewSubscribers = !string.IsNullOrWhiteSpace(currentUserService.UserId)
            && await permissionService.HasPermissionAsync(currentUserService.UserId, Permissions.Plans.ViewSubscribers, ct);

        int? activeCount = null;
        int? totalCount = null;
        if (canViewSubscribers)
        {
            var now = DateTime.UtcNow;
            var stats = await context.TenantSubscriptions
                .AsNoTracking()
                .Where(s => s.PlanId == plan.Id)
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    Total = g.Count(),
                    Active = g.Where(s => s.Status == SubscriptionStatus.Active && s.EndDate >= now)
                        .Select(s => s.TenantId)
                        .Distinct()
                        .Count()
                })
                .FirstOrDefaultAsync(ct);

            activeCount = stats?.Active ?? 0;
            totalCount = stats?.Total ?? 0;
        }

        string? reasonCode = null;
        string? reason = null;
        bool canDelete = true;

        if (plan.IsActive)
        {
            canDelete = false;
            reasonCode = "PlanIsActive";
            reason = "Deactivate this plan before deleting it.";
        }
        else if (hasSubscriptions || hasTermHistory)
        {
            canDelete = false;
            reasonCode = "PlanHasSubscriptions";
            reason = "This plan has subscription history and cannot be deleted.";
        }

        return new PlanDeletionEligibilityDto(
            plan.Id,
            canDelete,
            plan.IsActive,
            reasonCode,
            reason,
            activeCount,
            totalCount);
    }
}
