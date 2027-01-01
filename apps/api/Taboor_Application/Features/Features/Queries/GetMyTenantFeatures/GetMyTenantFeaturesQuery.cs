using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.DTOs;
using Taboor_Application.Features.Features.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Queries.GetMyTenantFeatures;

/// <summary>
/// Tenant-facing feature availability contract for future Business Dashboard, mobile, and desktop clients.
/// Never exposes Planned features as usable or leaks internal administrative reasons.
/// </summary>
public sealed record GetMyTenantFeaturesQuery(Guid? BranchId = null) : IRequest<BusinessFeaturesContractDto>;

public sealed class GetMyTenantFeaturesQueryHandler(
    ITenantContext tenantContext,
    IFeatureRegistry registry,
    IFeatureResolutionService resolutionService)
    : IRequestHandler<GetMyTenantFeaturesQuery, BusinessFeaturesContractDto>
{
    public async Task<BusinessFeaturesContractDto> Handle(GetMyTenantFeaturesQuery request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredTenantForReadAsync(ct);
        var resolvedMap = await resolutionService.ResolveAllForTenantAsync(ctx.TenantId, request.BranchId, ct);
        var subMode = resolvedMap.Values.FirstOrDefault()?.SubscriptionAccessMode ?? SubscriptionAccessMode.Denied;

        var items = registry.All
            .Where(def => def.LifecycleStatus != FeatureLifecycleStatus.Planned)
            .Select(def =>
            {
                var r = resolvedMap[def.Key];
                var upgradeAvailable = r.ReasonCode == FeatureReasonCodes.NotInSubscription;
                return new BusinessFeatureAvailabilityItemDto(
                    FeatureKey: def.Key,
                    AccessMode: r.EffectiveAccessMode,
                    ReasonCode: r.ReasonCode,
                    Message: r.LocalizedMessage,
                    UpgradeAvailable: upgradeAvailable,
                    RestrictionExpiresAt: r.RestrictionExpiresAt);
            })
            .ToList();

        return new BusinessFeaturesContractDto(
            TenantId: ctx.TenantId,
            BranchId: request.BranchId,
            SubscriptionAccessMode: subMode,
            Features: items);
    }
}
