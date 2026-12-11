using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Common;

public enum FeatureOperationType
{
    Read = 1,
    ManageExisting = 2,
    NewUsage = 3
}

public static class FeatureReasonCodes
{
    public const string Available = "Available";
    public const string UnknownFeature = "UnknownFeature";
    public const string PlannedFeature = "PlannedFeature";
    public const string RetiredFeature = "RetiredFeature";
    public const string GloballyFullDisabled = "GloballyFullDisabled";
    public const string GloballyRestricted = "GloballyRestricted";
    public const string TenantFullDisabled = "TenantFullDisabled";
    public const string TenantRestricted = "TenantRestricted";
    public const string BranchFullDisabled = "BranchFullDisabled";
    public const string BranchRestricted = "BranchRestricted";
    public const string NotInSubscription = "NotInSubscription";
    public const string SubscriptionRestricted = "SubscriptionRestricted";
    public const string TenantDenied = "TenantDenied";
    public const string DependencyUnavailable = "DependencyUnavailable";
}

public sealed record FeatureResolutionResult(
    string FeatureKey,
    FeatureAccessMode EffectiveAccessMode,
    string ReasonCode,
    string LocalizedMessage,
    bool HasContractualEntitlement,
    bool IsEnabledByOverride,
    bool IsRestrictedByDependency,
    string? BlockingDependencyKey,
    FeatureLifecycleStatus? LifecycleStatus,
    SubscriptionAccessMode SubscriptionAccessMode,
    DateTime? RestrictionExpiresAt)
{
    public bool IsOperationPermitted(FeatureOperationType operation) => EffectiveAccessMode switch
    {
        FeatureAccessMode.Normal => true,
        FeatureAccessMode.Restricted => operation is FeatureOperationType.Read or FeatureOperationType.ManageExisting,
        _ => false
    };
}

public interface IFeatureResolutionService
{
    Task<FeatureResolutionResult> ResolveAsync(
        string featureKey,
        Guid tenantId,
        Guid? branchId = null,
        CancellationToken ct = default);

    Task<IReadOnlyDictionary<string, FeatureResolutionResult>> ResolveAllForTenantAsync(
        Guid tenantId,
        Guid? branchId = null,
        CancellationToken ct = default);

    Task EnsureFeatureAccessAsync(
        string featureKey,
        Guid tenantId,
        FeatureOperationType operation,
        Guid? branchId = null,
        CancellationToken ct = default);
}

public interface IFeatureCacheService
{
    Task<(long GlobalVersion, long TenantVersion)> GetVersionsAsync(Guid? tenantId, CancellationToken ct);
    Task BumpGlobalVersionAsync(CancellationToken ct);
    Task BumpTenantVersionAsync(Guid tenantId, CancellationToken ct);
    void InvalidateLocalGlobal();
    void InvalidateLocalTenant(Guid tenantId);
}
