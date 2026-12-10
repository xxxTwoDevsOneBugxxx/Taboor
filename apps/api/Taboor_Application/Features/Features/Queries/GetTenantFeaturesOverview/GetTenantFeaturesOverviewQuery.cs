using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.DTOs;
using Taboor_Application.Features.Features.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Queries.GetTenantFeaturesOverview;

public sealed record GetTenantFeaturesOverviewQuery(
    Guid TenantId,
    Guid? BranchId = null
) : IRequest<TenantFeaturesOverviewDto>;

public sealed class GetTenantFeaturesOverviewQueryHandler(
    IApplicationDbContext context,
    IFeatureRegistry registry,
    IFeatureLocalizer localizer,
    IFeatureResolutionService resolutionService)
    : IRequestHandler<GetTenantFeaturesOverviewQuery, TenantFeaturesOverviewDto>
{
    public async Task<TenantFeaturesOverviewDto> Handle(GetTenantFeaturesOverviewQuery request, CancellationToken ct)
    {
        var tenant = await context.Tenants
            .AsNoTracking()
            .Where(t => t.Id == request.TenantId)
            .Select(t => new { t.Id, t.Name })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");

        if (request.BranchId.HasValue)
        {
            var branchExists = await context.Branches
                .AsNoTracking()
                .AnyAsync(b => b.Id == request.BranchId.Value && b.TenantId == request.TenantId, ct);
            if (!branchExists)
            {
                throw AppException.NotFound($"Branch with ID ({request.BranchId.Value}) was not found for this tenant.");
            }
        }

        var resolvedMap = await resolutionService.ResolveAllForTenantAsync(request.TenantId, request.BranchId, ct);
        var subMode = resolvedMap.Values.FirstOrDefault()?.SubscriptionAccessMode ?? SubscriptionAccessMode.Denied;

        var features = registry.All.Select(def =>
        {
            var r = resolvedMap[def.Key];
            return new TenantFeatureAvailabilityDto(
                FeatureKey: def.Key,
                FeatureName: localizer.GetName(def),
                Description: localizer.GetDescription(def),
                Category: def.Category,
                CategoryLabel: localizer.GetCategory(def.Category),
                LifecycleStatus: def.LifecycleStatus,
                EffectiveAccessMode: r.EffectiveAccessMode,
                ReasonCode: r.ReasonCode,
                ReasonMessage: r.LocalizedMessage,
                HasContractualEntitlement: r.HasContractualEntitlement,
                IsEnabledByOverride: r.IsEnabledByOverride,
                IsRestrictedByDependency: r.IsRestrictedByDependency,
                BlockingDependencyKey: r.BlockingDependencyKey,
                RestrictionExpiresAt: r.RestrictionExpiresAt,
                Dependencies: def.Dependencies);
        }).ToList();

        return new TenantFeaturesOverviewDto(
            TenantId: tenant.Id,
            TenantName: tenant.Name,
            SubscriptionAccessMode: subMode,
            Features: features);
    }
}
