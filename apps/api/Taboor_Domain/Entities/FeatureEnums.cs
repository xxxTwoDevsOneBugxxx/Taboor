namespace Taboor_Domain.Entities;

/// <summary>
/// Developer-controlled lifecycle status of a registered feature.
/// </summary>
public enum FeatureLifecycleStatus
{
    Planned = 1,
    Available = 2,
    Deprecated = 3,
    Retired = 4
}

/// <summary>
/// Effective operational access mode returned by the feature resolution engine.
/// </summary>
public enum FeatureAccessMode
{
    Normal = 1,
    Restricted = 2,
    FullDisable = 3,
    Unavailable = 4
}

/// <summary>
/// Administrative override state for tenant and branch feature overrides.
/// </summary>
public enum FeatureOverrideState
{
    Inherit = 0,
    Enabled = 1,
    Disabled = 2
}

/// <summary>
/// Restriction mode applied by global flags or disabling overrides.
/// </summary>
public enum FeatureRestrictionMode
{
    None = 0,
    Restricted = 1,
    FullDisable = 2
}

/// <summary>
/// Target scope for an explicit feature override.
/// </summary>
public enum FeatureOverrideScope
{
    Tenant = 1,
    Branch = 2
}
