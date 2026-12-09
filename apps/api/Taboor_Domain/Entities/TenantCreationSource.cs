namespace Taboor_Domain.Entities;

/// <summary>
/// Identifies how a tenant organization was originally onboarded.
/// </summary>
public enum TenantCreationSource
{
    Unknown = 0,
    PlatformAdmin = 1,
    SelfService = 2
}
