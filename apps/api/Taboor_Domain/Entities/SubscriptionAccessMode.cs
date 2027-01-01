namespace Taboor_Domain.Entities;

/// <summary>
/// Centralized operational access mode derived from Tenant administrative status
/// and effective TenantSubscription state.
/// </summary>
public enum SubscriptionAccessMode
{
    /// <summary>
    /// Full operational access: Tenant is Active and has an effective Active or Trialing subscription.
    /// </summary>
    Normal = 1,

    /// <summary>
    /// Restricted mode: Tenant is Active, but subscription is missing, expired, canceled, or past due.
    /// Allows reading existing business data, completing/canceling existing obligations, and renewing;
    /// disallows creating new resources, bookings, or tickets.
    /// </summary>
    Restricted = 2,

    /// <summary>
    /// Denied mode: Tenant is Deleted, Pending, or Suspended due to independent administrative restrictions.
    /// </summary>
    Denied = 3
}
