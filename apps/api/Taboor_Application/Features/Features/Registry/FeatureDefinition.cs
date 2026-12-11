using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Registry;

/// <summary>
/// Immutable developer-controlled metadata for a registered commercial or operational feature.
/// </summary>
public sealed record FeatureDefinition(
    string Key,
    string Category,
    FeatureLifecycleStatus LifecycleStatus,
    bool SupportsPlanEntitlement,
    bool SupportsTenantOverride,
    bool SupportsBranchOverride,
    bool SupportsRestrictedMode,
    IReadOnlyList<string> Dependencies,
    string NameResourceKey,
    string DescriptionResourceKey,
    string CategoryResourceKey,
    bool DefaultGlobalEnabled = false)
{
    public bool IsEligibleForNewCommercialGrant =>
        LifecycleStatus == FeatureLifecycleStatus.Available;

    public bool IsEligibleForExistingContractualUse =>
        LifecycleStatus is FeatureLifecycleStatus.Available or FeatureLifecycleStatus.Deprecated;

    public bool IsOperationallyUsable =>
        LifecycleStatus is FeatureLifecycleStatus.Available or FeatureLifecycleStatus.Deprecated;
}
