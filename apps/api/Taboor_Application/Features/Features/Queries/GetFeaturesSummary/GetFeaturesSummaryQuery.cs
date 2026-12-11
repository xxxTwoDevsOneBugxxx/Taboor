using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.DTOs;
using Taboor_Application.Features.Features.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Queries.GetFeaturesSummary;

public sealed record GetFeaturesSummaryQuery : IRequest<FeatureSummaryDto>;

public sealed class GetFeaturesSummaryQueryHandler(
    IApplicationDbContext context,
    IFeatureRegistry registry) : IRequestHandler<GetFeaturesSummaryQuery, FeatureSummaryDto>
{
    public async Task<FeatureSummaryDto> Handle(GetFeaturesSummaryQuery request, CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        var total = registry.All.Count;
        var available = registry.All.Count(f => f.LifecycleStatus == FeatureLifecycleStatus.Available);
        var planned = registry.All.Count(f => f.LifecycleStatus == FeatureLifecycleStatus.Planned);

        var flags = await context.GlobalFeatureFlags
            .AsNoTracking()
            .ToListAsync(ct);
        var flagsByKey = flags.ToDictionary(f => f.FeatureKey, StringComparer.OrdinalIgnoreCase);
        var restrictedGlobal = registry.All.Count(def =>
        {
            if (!def.IsOperationallyUsable) return false;
            return flagsByKey.TryGetValue(def.Key, out var flag)
                ? flag.IsRestrictionActive(now)
                : !def.DefaultGlobalEnabled;
        });

        var activeTenantOverrides = await context.FeatureOverrides
            .AsNoTracking()
            .CountAsync(o => o.Scope == FeatureOverrideScope.Tenant && o.IsActive && (!o.ExpiresAt.HasValue || o.ExpiresAt.Value > now), ct);

        var activeBranchOverrides = await context.FeatureOverrides
            .AsNoTracking()
            .CountAsync(o => o.Scope == FeatureOverrideScope.Branch && o.IsActive && (!o.ExpiresAt.HasValue || o.ExpiresAt.Value > now), ct);

        return new FeatureSummaryDto(
            TotalFeatures: total,
            AvailableFeatures: available,
            PlannedFeatures: planned,
            GloballyRestrictedCount: restrictedGlobal,
            ActiveTenantOverridesCount: activeTenantOverrides,
            ActiveBranchOverridesCount: activeBranchOverrides);
    }
}
