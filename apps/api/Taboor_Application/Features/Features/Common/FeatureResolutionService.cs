using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.Subscriptions.Common;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Common;

/// <summary>
/// Authoritative backend feature resolution service.
/// Evaluates lifecycle, global restrictions, tenant/branch overrides, subscription entitlements,
/// subscription access mode, and feature dependencies with DB-versioned IMemoryCache consistency.
/// </summary>
public sealed class FeatureResolutionService(
    IApplicationDbContext context,
    IFeatureRegistry registry,
    IFeatureLocalizer localizer,
    IFeatureCacheService cacheService,
    IMemoryCache memoryCache) : IFeatureResolutionService
{
    private sealed record TenantFeatureSnapshot(
        bool TenantExists,
        bool TenantIsDeleted,
        TenantStatus TenantStatus,
        SubscriptionAccessMode SubscriptionAccessMode,
        HashSet<string> SubscriptionEntitlements,
        Dictionary<string, GlobalFeatureFlag> GlobalFlags,
        Dictionary<string, FeatureOverride> TenantOverrides,
        Dictionary<(string FeatureKey, Guid BranchId), FeatureOverride> BranchOverrides,
        DateTime? EarliestExpiryUtc);

    public async Task<FeatureResolutionResult> ResolveAsync(
        string featureKey,
        Guid tenantId,
        Guid? branchId = null,
        CancellationToken ct = default)
    {
        var all = await ResolveAllForTenantAsync(tenantId, branchId, ct);
        if (all.TryGetValue(featureKey.Trim(), out var result))
        {
            return result;
        }

        return new FeatureResolutionResult(
            FeatureKey: featureKey,
            EffectiveAccessMode: FeatureAccessMode.Unavailable,
            ReasonCode: FeatureReasonCodes.UnknownFeature,
            LocalizedMessage: localizer.GetReasonMessage(FeatureReasonCodes.UnknownFeature),
            HasContractualEntitlement: false,
            IsEnabledByOverride: false,
            IsRestrictedByDependency: false,
            BlockingDependencyKey: null,
            LifecycleStatus: null,
            SubscriptionAccessMode: SubscriptionAccessMode.Denied,
            RestrictionExpiresAt: null);
    }

    public async Task<IReadOnlyDictionary<string, FeatureResolutionResult>> ResolveAllForTenantAsync(
        Guid tenantId,
        Guid? branchId = null,
        CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var snapshot = await GetOrLoadSnapshotAsync(tenantId, now, ct);
        var resolved = new Dictionary<string, FeatureResolutionResult>(StringComparer.OrdinalIgnoreCase);

        foreach (var def in registry.All)
        {
            ResolveRecursive(def.Key, branchId, snapshot, resolved, new HashSet<string>(StringComparer.OrdinalIgnoreCase), now);
        }

        return resolved;
    }

    public async Task EnsureFeatureAccessAsync(
        string featureKey,
        Guid tenantId,
        FeatureOperationType operation,
        Guid? branchId = null,
        CancellationToken ct = default)
    {
        var result = await ResolveAsync(featureKey, tenantId, branchId, ct);
        if (!result.IsOperationPermitted(operation))
        {
            throw AppException.Forbidden(result.LocalizedMessage);
        }
    }

    private FeatureResolutionResult ResolveRecursive(
        string featureKey,
        Guid? branchId,
        TenantFeatureSnapshot snapshot,
        Dictionary<string, FeatureResolutionResult> memo,
        HashSet<string> visiting,
        DateTime utcNow)
    {
        if (memo.TryGetValue(featureKey, out var cached))
        {
            return cached;
        }

        var def = registry.FindByKey(featureKey);
        if (def is null)
        {
            var unknown = BuildResult(featureKey, FeatureAccessMode.Unavailable, FeatureReasonCodes.UnknownFeature,
                false, false, false, null, null, snapshot.SubscriptionAccessMode, null);
            memo[featureKey] = unknown;
            return unknown;
        }

        // Guard against any runtime cycle
        if (!visiting.Add(def.Key))
        {
            return BuildResult(def.Key, FeatureAccessMode.Unavailable, FeatureReasonCodes.DependencyUnavailable,
                false, false, true, def.Key, def.LifecycleStatus, snapshot.SubscriptionAccessMode, null);
        }

        var baseResult = EvaluateBase(def, branchId, snapshot, utcNow);

        // Evaluate dependencies using the same effective context
        if (def.Dependencies.Count > 0 && baseResult.EffectiveAccessMode != FeatureAccessMode.Unavailable)
        {
            foreach (var depKey in def.Dependencies)
            {
                var depResult = ResolveRecursive(depKey, branchId, snapshot, memo, visiting, utcNow);
                if (depResult.EffectiveAccessMode == FeatureAccessMode.Unavailable ||
                    depResult.EffectiveAccessMode == FeatureAccessMode.FullDisable)
                {
                    var blockedMode = depResult.EffectiveAccessMode == FeatureAccessMode.FullDisable ||
                                      baseResult.EffectiveAccessMode == FeatureAccessMode.FullDisable
                        ? FeatureAccessMode.FullDisable
                        : FeatureAccessMode.Unavailable;

                    baseResult = baseResult with
                    {
                        EffectiveAccessMode = blockedMode,
                        ReasonCode = FeatureReasonCodes.DependencyUnavailable,
                        LocalizedMessage = localizer.GetReasonMessage(FeatureReasonCodes.DependencyUnavailable),
                        IsRestrictedByDependency = true,
                        BlockingDependencyKey = depKey
                    };
                    break;
                }

                if (depResult.EffectiveAccessMode == FeatureAccessMode.Restricted &&
                    baseResult.EffectiveAccessMode == FeatureAccessMode.Normal)
                {
                    baseResult = baseResult with
                    {
                        EffectiveAccessMode = def.SupportsRestrictedMode ? FeatureAccessMode.Restricted : FeatureAccessMode.Unavailable,
                        ReasonCode = FeatureReasonCodes.DependencyUnavailable,
                        LocalizedMessage = localizer.GetReasonMessage(FeatureReasonCodes.DependencyUnavailable),
                        IsRestrictedByDependency = true,
                        BlockingDependencyKey = depKey
                    };
                }
            }
        }

        visiting.Remove(def.Key);
        memo[def.Key] = baseResult;
        return baseResult;
    }

    private FeatureResolutionResult EvaluateBase(
        FeatureDefinition def,
        Guid? branchId,
        TenantFeatureSnapshot snapshot,
        DateTime utcNow)
    {
        var hasEntitlement = snapshot.SubscriptionEntitlements.Contains(def.Key);

        // 1. Feature lifecycle eligibility
        if (def.LifecycleStatus == FeatureLifecycleStatus.Planned)
        {
            return BuildResult(def.Key, FeatureAccessMode.Unavailable, FeatureReasonCodes.PlannedFeature,
                hasEntitlement, false, false, null, def.LifecycleStatus, snapshot.SubscriptionAccessMode, null);
        }

        if (def.LifecycleStatus == FeatureLifecycleStatus.Retired)
        {
            return BuildResult(def.Key, FeatureAccessMode.Unavailable, FeatureReasonCodes.RetiredFeature,
                hasEntitlement, false, false, null, def.LifecycleStatus, snapshot.SubscriptionAccessMode, null);
        }

        // Tenant lifecycle guard
        if (!snapshot.TenantExists || snapshot.TenantIsDeleted || snapshot.TenantStatus != TenantStatus.Active)
        {
            return BuildResult(def.Key, FeatureAccessMode.Unavailable, FeatureReasonCodes.TenantDenied,
                hasEntitlement, false, false, null, def.LifecycleStatus, SubscriptionAccessMode.Denied, null);
        }

        // 2. Platform-wide release gate & restrictions (absolute precedence)
        if (snapshot.GlobalFlags.TryGetValue(def.Key, out var globalFlag))
        {
            if (globalFlag.IsRestrictionActive(utcNow))
            {
                if (globalFlag.RestrictionMode == FeatureRestrictionMode.FullDisable ||
                    (globalFlag.RestrictionMode == FeatureRestrictionMode.None && !globalFlag.IsEnabled))
                {
                    return BuildResult(def.Key, FeatureAccessMode.FullDisable, FeatureReasonCodes.GloballyFullDisabled,
                        hasEntitlement, false, false, null, def.LifecycleStatus, snapshot.SubscriptionAccessMode, globalFlag.ExpiresAt);
                }

                if (globalFlag.RestrictionMode == FeatureRestrictionMode.Restricted)
                {
                    var mode = def.SupportsRestrictedMode ? FeatureAccessMode.Restricted : FeatureAccessMode.FullDisable;
                    return BuildResult(def.Key, mode, FeatureReasonCodes.GloballyRestricted,
                        hasEntitlement, false, false, null, def.LifecycleStatus, snapshot.SubscriptionAccessMode, globalFlag.ExpiresAt);
                }
            }
        }
        else if (!def.DefaultGlobalEnabled)
        {
            // Newly developed features remain globally disabled until explicitly released by an administrator.
            return BuildResult(def.Key, FeatureAccessMode.FullDisable, FeatureReasonCodes.GloballyFullDisabled,
                hasEntitlement, false, false, null, def.LifecycleStatus, snapshot.SubscriptionAccessMode, null);
        }

        // 3. Explicit tenant-level restrictions (cannot be weakened by branch override)
        snapshot.TenantOverrides.TryGetValue(def.Key, out var tenantOverride);
        var activeTenantOverride = tenantOverride is not null && tenantOverride.IsEffectivelyActive(utcNow)
            ? tenantOverride
            : null;

        if (activeTenantOverride?.State == FeatureOverrideState.Disabled)
        {
            if (activeTenantOverride.RestrictionMode == FeatureRestrictionMode.FullDisable)
            {
                return BuildResult(def.Key, FeatureAccessMode.FullDisable, FeatureReasonCodes.TenantFullDisabled,
                    hasEntitlement, false, false, null, def.LifecycleStatus, snapshot.SubscriptionAccessMode, activeTenantOverride.ExpiresAt);
            }

            var mode = def.SupportsRestrictedMode ? FeatureAccessMode.Restricted : FeatureAccessMode.FullDisable;
            return BuildResult(def.Key, mode, FeatureReasonCodes.TenantRestricted,
                hasEntitlement, false, false, null, def.LifecycleStatus, snapshot.SubscriptionAccessMode, activeTenantOverride.ExpiresAt);
        }

        // 4. Branch-level overrides for branch-scoped operations
        FeatureOverride? activeBranchOverride = null;
        if (branchId.HasValue && def.SupportsBranchOverride &&
            snapshot.BranchOverrides.TryGetValue((def.Key, branchId.Value), out var branchOverride) &&
            branchOverride.IsEffectivelyActive(utcNow))
        {
            activeBranchOverride = branchOverride;
            if (activeBranchOverride.State == FeatureOverrideState.Disabled)
            {
                if (activeBranchOverride.RestrictionMode == FeatureRestrictionMode.FullDisable)
                {
                    return BuildResult(def.Key, FeatureAccessMode.FullDisable, FeatureReasonCodes.BranchFullDisabled,
                        hasEntitlement, false, false, null, def.LifecycleStatus, snapshot.SubscriptionAccessMode, activeBranchOverride.ExpiresAt);
                }

                var mode = def.SupportsRestrictedMode ? FeatureAccessMode.Restricted : FeatureAccessMode.FullDisable;
                return BuildResult(def.Key, mode, FeatureReasonCodes.BranchRestricted,
                    hasEntitlement, false, false, null, def.LifecycleStatus, snapshot.SubscriptionAccessMode, activeBranchOverride.ExpiresAt);
            }
        }

        // 5 & 6. Branch enabling override OR Tenant enabling override OR Subscription entitlement snapshot
        var isEnabledByBranch = activeBranchOverride?.State == FeatureOverrideState.Enabled;
        var isEnabledByTenant = activeTenantOverride?.State == FeatureOverrideState.Enabled;
        var isEnabledByOverride = isEnabledByBranch || isEnabledByTenant;

        if (!isEnabledByOverride && !hasEntitlement)
        {
            return BuildResult(def.Key, FeatureAccessMode.Unavailable, FeatureReasonCodes.NotInSubscription,
                false, false, false, null, def.LifecycleStatus, snapshot.SubscriptionAccessMode, null);
        }

        // Subscription Access Mode clamping: feature resolution must never convert Restricted/Denied into Normal
        if (snapshot.SubscriptionAccessMode == SubscriptionAccessMode.Restricted)
        {
            var restrictedMode = def.SupportsRestrictedMode ? FeatureAccessMode.Restricted : FeatureAccessMode.Unavailable;
            return BuildResult(def.Key, restrictedMode, FeatureReasonCodes.SubscriptionRestricted,
                hasEntitlement, isEnabledByOverride, false, null, def.LifecycleStatus, snapshot.SubscriptionAccessMode, null);
        }

        return BuildResult(def.Key, FeatureAccessMode.Normal, FeatureReasonCodes.Available,
            hasEntitlement, isEnabledByOverride, false, null, def.LifecycleStatus, snapshot.SubscriptionAccessMode,
            isEnabledByBranch ? activeBranchOverride?.ExpiresAt : activeTenantOverride?.ExpiresAt);
    }

    private FeatureResolutionResult BuildResult(
        string key,
        FeatureAccessMode mode,
        string reasonCode,
        bool hasEntitlement,
        bool isEnabledByOverride,
        bool isRestrictedByDep,
        string? blockingDepKey,
        FeatureLifecycleStatus? lifecycle,
        SubscriptionAccessMode subMode,
        DateTime? expiresAt) => new(
            FeatureKey: key,
            EffectiveAccessMode: mode,
            ReasonCode: reasonCode,
            LocalizedMessage: localizer.GetReasonMessage(reasonCode),
            HasContractualEntitlement: hasEntitlement,
            IsEnabledByOverride: isEnabledByOverride,
            IsRestrictedByDependency: isRestrictedByDep,
            BlockingDependencyKey: blockingDepKey,
            LifecycleStatus: lifecycle,
            SubscriptionAccessMode: subMode,
            RestrictionExpiresAt: expiresAt);

    private async Task<TenantFeatureSnapshot> GetOrLoadSnapshotAsync(Guid tenantId, DateTime utcNow, CancellationToken ct)
    {
        var (globalVer, tenantVer) = await cacheService.GetVersionsAsync(tenantId, ct);
        var cacheKey = $"feat-snap:g{globalVer}:t{tenantVer}:{tenantId}";

        if (memoryCache.TryGetValue(cacheKey, out TenantFeatureSnapshot? cached) && cached is not null)
        {
            // Ensure expired records are never served as active even within cache TTL
            if (!cached.EarliestExpiryUtc.HasValue || cached.EarliestExpiryUtc.Value > utcNow)
            {
                return cached;
            }
        }

        var tenant = await context.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new { t.Id, t.IsDeleted, t.Status })
            .FirstOrDefaultAsync(ct);

        if (tenant is null)
        {
            return new TenantFeatureSnapshot(
                false, true, TenantStatus.Suspended, SubscriptionAccessMode.Denied,
                [], [], [], [], null);
        }

        var currentSub = await context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .OrderByDescending(s => s.StartDate)
            .ThenByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(ct);

        var subMode = SubscriptionAccessPolicy.Evaluate(
            tenant.IsDeleted,
            tenant.Status,
            currentSub,
            utcNow);

        var entitlements = currentSub is not null
            ? (await context.TenantSubscriptionFeatureEntitlements
                .AsNoTracking()
                .Where(e => e.TenantSubscriptionId == currentSub.Id)
                .Select(e => e.FeatureKey)
                .ToListAsync(ct))
                .ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var globalFlags = (await context.GlobalFeatureFlags
            .AsNoTracking()
            .ToListAsync(ct))
            .ToDictionary(f => f.FeatureKey, StringComparer.OrdinalIgnoreCase);

        var overrides = await context.FeatureOverrides
            .AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.IsActive && (!o.ExpiresAt.HasValue || o.ExpiresAt.Value > utcNow))
            .ToListAsync(ct);

        var tenantOverrides = new Dictionary<string, FeatureOverride>(StringComparer.OrdinalIgnoreCase);
        var branchOverrides = new Dictionary<(string, Guid), FeatureOverride>();

        foreach (var ov in overrides)
        {
            if (ov.Scope == FeatureOverrideScope.Tenant)
            {
                tenantOverrides[ov.FeatureKey] = ov;
            }
            else if (ov.Scope == FeatureOverrideScope.Branch && ov.BranchId.HasValue)
            {
                branchOverrides[(ov.FeatureKey, ov.BranchId.Value)] = ov;
            }
        }

        var expiryCandidates = globalFlags.Values
            .Where(f => f.ExpiresAt.HasValue && f.ExpiresAt.Value > utcNow)
            .Select(f => f.ExpiresAt!.Value)
            .Concat(overrides.Where(o => o.ExpiresAt.HasValue && o.ExpiresAt.Value > utcNow).Select(o => o.ExpiresAt!.Value))
            .ToList();

        if (currentSub is not null && currentSub.IsActiveOrInTrial(utcNow))
        {
            var subExpiry = currentSub.GetEffectiveExpirationUtc();
            if (subExpiry > utcNow)
            {
                expiryCandidates.Add(subExpiry);
            }
        }

        DateTime? earliestExpiry = expiryCandidates.Count > 0 ? expiryCandidates.Min() : null;

        var snapshot = new TenantFeatureSnapshot(
            TenantExists: true,
            TenantIsDeleted: tenant.IsDeleted,
            TenantStatus: tenant.Status,
            SubscriptionAccessMode: subMode,
            SubscriptionEntitlements: entitlements,
            GlobalFlags: globalFlags,
            TenantOverrides: tenantOverrides,
            BranchOverrides: branchOverrides,
            EarliestExpiryUtc: earliestExpiry);

        var ttl = TimeSpan.FromSeconds(60);
        if (earliestExpiry.HasValue)
        {
            var untilExpiry = earliestExpiry.Value - utcNow;
            if (untilExpiry > TimeSpan.Zero && untilExpiry < ttl)
            {
                ttl = untilExpiry;
            }
        }

        memoryCache.Set(cacheKey, snapshot, ttl);
        return snapshot;
    }
}
