using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.DTOs;
using Taboor_Application.Features.Features.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Queries.GetGlobalFeatureImpact;

public sealed record GetGlobalFeatureImpactQuery(string FeatureKey) : IRequest<FeatureGlobalImpactDto>;

public sealed class GetGlobalFeatureImpactQueryHandler(
    IApplicationDbContext context,
    IFeatureRegistry registry) : IRequestHandler<GetGlobalFeatureImpactQuery, FeatureGlobalImpactDto>
{
    public async Task<FeatureGlobalImpactDto> Handle(GetGlobalFeatureImpactQuery request, CancellationToken ct)
    {
        var def = registry.FindByKey(request.FeatureKey)
            ?? throw AppException.NotFound($"Feature '{request.FeatureKey}' was not found.");

        var now = DateTime.UtcNow;

        var contractualSubCount = await context.TenantSubscriptionFeatureEntitlements
            .AsNoTracking()
            .CountAsync(e =>
                e.FeatureKey == def.Key &&
                (e.TenantSubscription.Status == SubscriptionStatus.Active ||
                 e.TenantSubscription.Status == SubscriptionStatus.Trialing), ct);

        var activeEntitledTenants = await context.TenantSubscriptionFeatureEntitlements
            .AsNoTracking()
            .Where(e =>
                e.FeatureKey == def.Key &&
                e.TenantSubscription.Tenant.Status == TenantStatus.Active &&
                !e.TenantSubscription.Tenant.IsDeleted &&
                ((e.TenantSubscription.Status == SubscriptionStatus.Active && e.TenantSubscription.EndDate > now) ||
                 (e.TenantSubscription.Status == SubscriptionStatus.Trialing && e.TenantSubscription.TrialEndsAt.HasValue && e.TenantSubscription.TrialEndsAt.Value > now)))
            .Select(e => e.TenantId)
            .Distinct()
            .ToListAsync(ct);

        var overrideTenants = await context.FeatureOverrides
            .AsNoTracking()
            .Where(o =>
                o.FeatureKey == def.Key &&
                o.State == FeatureOverrideState.Enabled &&
                o.IsActive &&
                (!o.ExpiresAt.HasValue || o.ExpiresAt.Value > now) &&
                o.Tenant.Status == TenantStatus.Active &&
                !o.Tenant.IsDeleted)
            .Select(o => o.TenantId)
            .Distinct()
            .ToListAsync(ct);

        var affectedTenants = activeEntitledTenants
            .Concat(overrideTenants)
            .Distinct()
            .Count();

        var affectedBranches = await context.FeatureOverrides
            .AsNoTracking()
            .CountAsync(o =>
                o.FeatureKey == def.Key &&
                o.Scope == FeatureOverrideScope.Branch &&
                o.IsActive &&
                (!o.ExpiresAt.HasValue || o.ExpiresAt.Value > now), ct);

        return new FeatureGlobalImpactDto(
            FeatureKey: def.Key,
            ContractualSubscriptionCount: contractualSubCount,
            AffectedActiveTenantCount: affectedTenants,
            AffectedBranchOverrideCount: affectedBranches,
            DependentFeatureKeys: registry.GetTransitiveDependents(def.Key));
    }
}
