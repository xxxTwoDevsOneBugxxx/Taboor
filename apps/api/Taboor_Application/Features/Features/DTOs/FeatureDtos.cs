using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.DTOs;

public sealed record FeatureRegistryItemDto(
    string Key,
    string Name,
    string Description,
    string Category,
    string CategoryLabel,
    FeatureLifecycleStatus LifecycleStatus,
    bool SupportsPlanEntitlement,
    bool SupportsTenantOverride,
    bool SupportsBranchOverride,
    bool SupportsRestrictedMode,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<string> Dependents,
    bool GlobalIsEnabled,
    FeatureRestrictionMode GlobalRestrictionMode,
    string? GlobalReason,
    DateTime? GlobalExpiresAt,
    DateTime? GlobalUpdatedAt,
    string? GlobalConcurrencyStamp,
    int? ContractualSubscriptionCount,
    int? AffectedTenantCount,
    int? AffectedBranchOverrideCount
);

public sealed record FeatureGlobalImpactDto(
    string FeatureKey,
    int ContractualSubscriptionCount,
    int AffectedActiveTenantCount,
    int AffectedBranchOverrideCount,
    IReadOnlyList<string> DependentFeatureKeys
);

public sealed record PlanEntitlementItemDto(
    string FeatureKey,
    string FeatureName,
    string CategoryLabel,
    FeatureLifecycleStatus LifecycleStatus,
    bool IsIncluded,
    IReadOnlyList<string> Dependencies
);

public sealed record PlanEntitlementsDto(
    int PlanId,
    string PlanName,
    bool PlanIsActive,
    string ConcurrencyStamp,
    IReadOnlyList<string> EntitledFeatureKeys,
    IReadOnlyList<PlanEntitlementItemDto> Features
);

public sealed record FeatureOverrideDto(
    Guid Id,
    string FeatureKey,
    string FeatureName,
    FeatureOverrideScope Scope,
    Guid TenantId,
    string TenantName,
    Guid? BranchId,
    string? BranchName,
    FeatureOverrideState State,
    FeatureRestrictionMode RestrictionMode,
    string Reason,
    DateTime EffectiveFrom,
    DateTime? ExpiresAt,
    bool IsActive,
    bool IsExpired,
    DateTime? RevokedAt,
    string? RevocationReason,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    string ConcurrencyStamp,
    FeatureAccessMode EffectiveAccessMode,
    string EffectiveReasonCode,
    string EffectiveReasonMessage
);

public sealed record TenantFeatureAvailabilityDto(
    string FeatureKey,
    string FeatureName,
    string Description,
    string Category,
    string CategoryLabel,
    FeatureLifecycleStatus LifecycleStatus,
    FeatureAccessMode EffectiveAccessMode,
    string ReasonCode,
    string ReasonMessage,
    bool HasContractualEntitlement,
    bool IsEnabledByOverride,
    bool IsRestrictedByDependency,
    string? BlockingDependencyKey,
    DateTime? RestrictionExpiresAt,
    IReadOnlyList<string> Dependencies
);

public sealed record TenantFeaturesOverviewDto(
    Guid TenantId,
    string TenantName,
    SubscriptionAccessMode SubscriptionAccessMode,
    IReadOnlyList<TenantFeatureAvailabilityDto> Features
);

public sealed record FeatureBranchOptionDto(
    Guid Id,
    string Name,
    bool IsActive
);

public sealed record FeatureTenantOptionDto(
    Guid Id,
    string Name,
    string Slug,
    TenantStatus Status
);

public sealed record FeatureSummaryDto(
    int TotalFeatures,
    int AvailableFeatures,
    int PlannedFeatures,
    int GloballyRestrictedCount,
    int ActiveTenantOverridesCount,
    int ActiveBranchOverridesCount
);

public sealed record BusinessFeatureAvailabilityItemDto(
    string FeatureKey,
    FeatureAccessMode AccessMode,
    string ReasonCode,
    string Message,
    bool UpgradeAvailable,
    DateTime? RestrictionExpiresAt
);

public sealed record BusinessFeaturesContractDto(
    Guid TenantId,
    Guid? BranchId,
    SubscriptionAccessMode SubscriptionAccessMode,
    IReadOnlyList<BusinessFeatureAvailabilityItemDto> Features
);
