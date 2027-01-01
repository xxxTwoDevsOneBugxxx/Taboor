using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Common;

/// <summary>
/// Centralizes capturing and archiving immutable subscription feature entitlement snapshots.
/// </summary>
public static class SubscriptionEntitlementSnapshotHelper
{
    public static async Task CaptureFromPlanAsync(
        IApplicationDbContext context,
        IFeatureRegistry registry,
        Guid subscriptionId,
        Guid tenantId,
        int planId,
        DateTime utcNow,
        CancellationToken ct)
    {
        var planKeys = await context.PlanFeatureEntitlements
            .AsNoTracking()
            .Where(e => e.PlanId == planId)
            .Select(e => e.FeatureKey)
            .ToListAsync(ct);

        var eligibleKeys = planKeys
            .Where(k =>
            {
                var def = registry.FindByKey(k);
                return def is not null && def.IsEligibleForNewCommercialGrant;
            })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var key in eligibleKeys)
        {
            context.TenantSubscriptionFeatureEntitlements.Add(
                TenantSubscriptionFeatureEntitlement.Create(subscriptionId, tenantId, key, isMigrationInitialized: false, utcNow: utcNow));
        }
    }

    public static async Task ArchiveToTermHistoryAsync(
        IApplicationDbContext context,
        Guid subscriptionId,
        Guid termHistoryId,
        Guid tenantId,
        DateTime utcNow,
        CancellationToken ct)
    {
        var existing = await context.TenantSubscriptionFeatureEntitlements
            .AsNoTracking()
            .Where(e => e.TenantSubscriptionId == subscriptionId)
            .ToListAsync(ct);

        foreach (var item in existing)
        {
            context.TenantSubscriptionTermFeatureEntitlements.Add(
                TenantSubscriptionTermFeatureEntitlement.Create(
                    termHistoryId,
                    tenantId,
                    item.FeatureKey,
                    item.IsMigrationInitialized,
                    utcNow));
        }
    }

    public static async Task ReplaceFromPlanAsync(
        IApplicationDbContext context,
        IFeatureRegistry registry,
        Guid subscriptionId,
        Guid tenantId,
        int planId,
        DateTime utcNow,
        CancellationToken ct)
    {
        var existing = await context.TenantSubscriptionFeatureEntitlements
            .Where(e => e.TenantSubscriptionId == subscriptionId)
            .ToListAsync(ct);

        if (existing.Count > 0)
        {
            context.TenantSubscriptionFeatureEntitlements.RemoveRange(existing);
            await context.SaveChangesAsync(ct);
        }

        await CaptureFromPlanAsync(context, registry, subscriptionId, tenantId, planId, utcNow, ct);
    }
}
