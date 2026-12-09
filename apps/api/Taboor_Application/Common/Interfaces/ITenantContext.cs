using Taboor_Domain.Entities;

namespace Taboor_Application.Common.Interfaces;

/// <summary>
/// Represents the resolved active tenant workspace, user role, and subscription for the current request.
/// </summary>
public record ResolvedTenantContext(
    Guid TenantId,
    TenantRole Role,
    string? JobTitle,
    Tenant Tenant,
    TenantSubscription ActiveSubscription
);

/// <summary>
/// Lightweight tenant context for read-only operations that remain accessible
/// even when the tenant or subscription is suspended or expired.
/// </summary>
public record ReadOnlyTenantContext(
    Guid TenantId,
    TenantRole Role,
    string? JobTitle
);

/// <summary>
/// Resolves and enforces the active tenant context for authenticated business requests.
/// </summary>
public interface ITenantContext
{
    /// <summary>
    /// Resolves the current user's active tenant membership for read-only access,
    /// without blocking suspended tenants or expired subscriptions.
    /// </summary>
    Task<ReadOnlyTenantContext> GetRequiredTenantForReadAsync(CancellationToken ct = default);

    /// <summary>
    /// Resolves the current user's active tenant membership for operations permitted in both Normal
    /// and Restricted subscription modes (e.g., completing or canceling existing obligations, viewing reports),
    /// while still blocking Deleted, Pending, or Suspended tenants (Denied mode).
    /// </summary>
    Task<ResolvedTenantContext> GetRequiredRestrictedOrActiveTenantAsync(
        IReadOnlyCollection<TenantRole>? allowedRoles = null,
        CancellationToken ct = default);

    /// <summary>
    /// Resolves the current user's active tenant membership, ensuring the tenant is Active,
    /// has an operational subscription (Active or Trialing), and optionally satisfies the required role.
    /// </summary>
    Task<ResolvedTenantContext> GetRequiredActiveTenantAsync(
        TenantRole? requiredRole = null,
        CancellationToken ct = default);

    /// <summary>
    /// Resolves the current user's active tenant membership, ensuring the tenant is Active,
    /// has an operational subscription (Active or Trialing), and the member holds one of the allowed roles.
    /// </summary>
    Task<ResolvedTenantContext> GetRequiredActiveTenantAsync(
        IReadOnlyCollection<TenantRole> allowedRoles,
        CancellationToken ct = default);
}
