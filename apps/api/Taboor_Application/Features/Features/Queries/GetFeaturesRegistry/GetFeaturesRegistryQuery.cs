using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.DTOs;
using Taboor_Application.Features.Features.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Queries.GetFeaturesRegistry;

public sealed record GetFeaturesRegistryQuery(
    string? Search = null,
    string? Category = null,
    FeatureLifecycleStatus? LifecycleStatus = null,
    string? GlobalStatus = null
) : IRequest<IReadOnlyList<FeatureRegistryItemDto>>;

public sealed class GetFeaturesRegistryQueryHandler(
    IApplicationDbContext context,
    IFeatureRegistry registry,
    IFeatureLocalizer localizer,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
    : IRequestHandler<GetFeaturesRegistryQuery, IReadOnlyList<FeatureRegistryItemDto>>
{
    public async Task<IReadOnlyList<FeatureRegistryItemDto>> Handle(GetFeaturesRegistryQuery request, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var canViewAffected = false;
        if (!string.IsNullOrWhiteSpace(currentUserService.UserId))
        {
            canViewAffected = await permissionService.IsPlatformAdminAsync(currentUserService.UserId, ct)
                || await permissionService.HasPermissionAsync(currentUserService.UserId, Permissions.Features.ViewAffectedTenants, ct);
        }

        var flags = (await context.GlobalFeatureFlags
            .AsNoTracking()
            .ToListAsync(ct))
            .ToDictionary(f => f.FeatureKey, StringComparer.OrdinalIgnoreCase);

        Dictionary<string, int> contractualCounts = [];
        Dictionary<string, int> branchOverrideCounts = [];

        if (canViewAffected)
        {
            contractualCounts = await context.TenantSubscriptionFeatureEntitlements
                .AsNoTracking()
                .Where(e =>
                    e.TenantSubscription.Status == SubscriptionStatus.Active ||
                    e.TenantSubscription.Status == SubscriptionStatus.Trialing)
                .GroupBy(e => e.FeatureKey)
                .Select(g => new { Key = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, StringComparer.OrdinalIgnoreCase, ct);

            branchOverrideCounts = await context.FeatureOverrides
                .AsNoTracking()
                .Where(o => o.Scope == FeatureOverrideScope.Branch && o.IsActive && (!o.ExpiresAt.HasValue || o.ExpiresAt.Value > now))
                .GroupBy(o => o.FeatureKey)
                .Select(g => new { Key = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, StringComparer.OrdinalIgnoreCase, ct);
        }

        var items = new List<FeatureRegistryItemDto>();
        foreach (var def in registry.All)
        {
            flags.TryGetValue(def.Key, out var flag);
            var restrictionActive = flag is not null && flag.IsRestrictionActive(now);
            bool globalIsEnabled;
            FeatureRestrictionMode globalMode;
            if (flag is not null)
            {
                globalIsEnabled = !restrictionActive || flag.IsEnabled;
                globalMode = restrictionActive ? flag.RestrictionMode : FeatureRestrictionMode.None;
            }
            else if (def.IsOperationallyUsable && !def.DefaultGlobalEnabled)
            {
                globalIsEnabled = false;
                globalMode = FeatureRestrictionMode.FullDisable;
            }
            else
            {
                globalIsEnabled = true;
                globalMode = FeatureRestrictionMode.None;
            }

            if (!string.IsNullOrWhiteSpace(request.Category) &&
                !string.Equals(def.Category, request.Category.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (request.LifecycleStatus.HasValue && def.LifecycleStatus != request.LifecycleStatus.Value)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(request.GlobalStatus))
            {
                var gs = request.GlobalStatus.Trim().ToLowerInvariant();
                var matches = gs switch
                {
                    "enabled" or "available" => def.IsOperationallyUsable && globalMode == FeatureRestrictionMode.None,
                    "restricted" => globalMode == FeatureRestrictionMode.Restricted,
                    "disabled" or "fulldisable" => globalMode == FeatureRestrictionMode.FullDisable,
                    "planned" => def.LifecycleStatus == FeatureLifecycleStatus.Planned,
                    _ => true
                };
                if (!matches) continue;
            }

            var name = localizer.GetName(def);
            var desc = localizer.GetDescription(def);
            var catLabel = localizer.GetCategory(def.Category);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var s = request.Search.Trim();
                if (!def.Key.Contains(s, StringComparison.OrdinalIgnoreCase) &&
                    !name.Contains(s, StringComparison.OrdinalIgnoreCase) &&
                    !desc.Contains(s, StringComparison.OrdinalIgnoreCase) &&
                    !catLabel.Contains(s, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            int? affectedTenants = null;
            int? contractual = null;
            int? branchOverrides = null;
            if (canViewAffected)
            {
                contractual = contractualCounts.GetValueOrDefault(def.Key, 0);
                branchOverrides = branchOverrideCounts.GetValueOrDefault(def.Key, 0);
                affectedTenants = contractual;
            }

            items.Add(new FeatureRegistryItemDto(
                Key: def.Key,
                Name: name,
                Description: desc,
                Category: def.Category,
                CategoryLabel: catLabel,
                LifecycleStatus: def.LifecycleStatus,
                SupportsPlanEntitlement: def.SupportsPlanEntitlement,
                SupportsTenantOverride: def.SupportsTenantOverride,
                SupportsBranchOverride: def.SupportsBranchOverride,
                SupportsRestrictedMode: def.SupportsRestrictedMode,
                Dependencies: def.Dependencies,
                Dependents: registry.GetDirectDependents(def.Key),
                GlobalIsEnabled: globalIsEnabled,
                GlobalRestrictionMode: globalMode,
                GlobalReason: restrictionActive ? flag!.Reason : null,
                GlobalExpiresAt: restrictionActive ? flag!.ExpiresAt : null,
                GlobalUpdatedAt: flag?.UpdatedAt,
                GlobalConcurrencyStamp: flag?.ConcurrencyStamp,
                ContractualSubscriptionCount: contractual,
                AffectedTenantCount: affectedTenants,
                AffectedBranchOverrideCount: branchOverrides));
        }

        return items;
    }
}
