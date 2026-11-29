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
/// Resolves and enforces the active tenant context for authenticated business requests.
/// </summary>
public interface ITenantContext
{
    /// <summary>
    /// Resolves the current user's active tenant membership, ensuring the tenant is Active,
    /// has an operational subscription (Active or Trialing), and optionally satisfies the required role.
    /// </summary>
    Task<ResolvedTenantContext> GetRequiredActiveTenantAsync(
        TenantRole? requiredRole = null,
        CancellationToken ct = default);
}
