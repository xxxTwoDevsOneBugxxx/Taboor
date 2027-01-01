namespace Taboor_Domain.Entities;

/// <summary>
/// Administrative lifecycle status of a tenant organization.
/// </summary>
public enum TenantStatus
{
    /// <summary>
    /// Company is awaiting onboarding completion (e.g., owner invitation acceptance) and has no operational access.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// Company is administratively enabled (operational access also requires valid membership and subscription).
    /// </summary>
    Active = 1,

    /// <summary>
    /// Company is administratively suspended; operational mutations are blocked while data is preserved.
    /// </summary>
    Suspended = 2
}
