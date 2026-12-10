using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.DTOs;
using Taboor_Application.Features.Features.Registry;

namespace Taboor_Application.Features.Features.Queries.GetPlanEntitlements;

public sealed record GetPlanEntitlementsQuery(int PlanId) : IRequest<PlanEntitlementsDto>;

public sealed class GetPlanEntitlementsQueryHandler(
    IApplicationDbContext context,
    IFeatureRegistry registry,
    IFeatureLocalizer localizer) : IRequestHandler<GetPlanEntitlementsQuery, PlanEntitlementsDto>
{
    public async Task<PlanEntitlementsDto> Handle(GetPlanEntitlementsQuery request, CancellationToken ct)
    {
        var plan = await context.Plans
            .AsNoTracking()
            .Where(p => p.Id == request.PlanId)
            .Select(p => new { p.Id, p.Name, p.IsActive, p.ConcurrencyStamp })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound($"Plan with ID ({request.PlanId}) was not found.");

        var entitledKeys = (await context.PlanFeatureEntitlements
            .AsNoTracking()
            .Where(e => e.PlanId == request.PlanId)
            .Select(e => e.FeatureKey)
            .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var items = registry.All
            .Where(f => f.SupportsPlanEntitlement)
            .Select(f => new PlanEntitlementItemDto(
                FeatureKey: f.Key,
                FeatureName: localizer.GetName(f),
                CategoryLabel: localizer.GetCategory(f.Category),
                LifecycleStatus: f.LifecycleStatus,
                IsIncluded: entitledKeys.Contains(f.Key),
                Dependencies: f.Dependencies))
            .ToList();

        return new PlanEntitlementsDto(
            PlanId: plan.Id,
            PlanName: plan.Name,
            PlanIsActive: plan.IsActive,
            ConcurrencyStamp: plan.ConcurrencyStamp,
            EntitledFeatureKeys: items.Where(i => i.IsIncluded).Select(i => i.FeatureKey).ToList(),
            Features: items);
    }
}
