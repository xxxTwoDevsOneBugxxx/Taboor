using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Plans.Common;
using Taboor_Application.Features.Subscriptions.Common;
using Taboor_Application.Features.Subscriptions.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Subscriptions.Queries.GetPlanChangeEligibility;

public record GetPlanChangeEligibilityQuery(
    Guid SubscriptionId,
    int TargetPlanId,
    Guid? TargetPlanPriceId = null,
    BillingCycle? TargetBillingCycle = null
) : IRequest<PlanChangeEligibilityDto>;

public class GetPlanChangeEligibilityQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetPlanChangeEligibilityQuery, PlanChangeEligibilityDto>
{
    public async Task<PlanChangeEligibilityDto> Handle(
        GetPlanChangeEligibilityQuery request,
        CancellationToken ct)
    {
        var currentSub = await context.TenantSubscriptions
            .AsNoTracking()
            .Include(s => s.Tenant)
            .Include(s => s.Plan)
            .FirstOrDefaultAsync(s => s.Id == request.SubscriptionId, ct);

        if (currentSub is null)
        {
            throw AppException.NotFound($"Subscription with ID ({request.SubscriptionId}) was not found.");
        }

        if (currentSub.Tenant.IsDeleted)
        {
            throw AppException.Conflict("Cannot change the plan of a deleted company.");
        }

        var targetPlan = await context.Plans
            .AsNoTracking()
            .Include(p => p.Prices)
            .FirstOrDefaultAsync(p => p.Id == request.TargetPlanId, ct);

        if (targetPlan is null)
        {
            throw AppException.NotFound($"Plan with ID ({request.TargetPlanId}) was not found.");
        }

        var selectedPrice = PlanPricingResolver.ResolveActivePrice(
            targetPlan,
            request.TargetPlanPriceId,
            request.TargetBillingCycle);

        var result = await SubscriptionPlanChangeEvaluator.EvaluateAsync(
            context,
            currentSub,
            targetPlan,
            selectedPrice,
            ct);

        var currentFeatures = (await context.TenantSubscriptionFeatureEntitlements
            .AsNoTracking()
            .Where(e => e.TenantSubscriptionId == currentSub.Id)
            .Select(e => e.FeatureKey)
            .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var targetFeatures = (await context.PlanFeatureEntitlements
            .AsNoTracking()
            .Where(e => e.PlanId == targetPlan.Id)
            .Select(e => e.FeatureKey)
            .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var added = targetFeatures.Except(currentFeatures, StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();
        var removed = currentFeatures.Except(targetFeatures, StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();

        return result with
        {
            AddedFeatureKeys = added,
            RemovedFeatureKeys = removed
        };
    }
}
