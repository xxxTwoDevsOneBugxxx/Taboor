namespace Taboor_Application.Common.Interfaces;

/// <summary>
/// Resolves effective platform permissions for an authenticated user from trusted
/// server-side state (active roles only), supporting immediate cross-worker permission
/// revocation via SQL Server-backed atomic version increments.
/// </summary>
public interface IPlatformPermissionService
{
    Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(string userId, CancellationToken ct = default);
    Task<bool> HasPermissionAsync(string userId, string permission, CancellationToken ct = default);
    Task<bool> IsPlatformAdminAsync(string userId, CancellationToken ct = default);

    /// <summary>
    /// Atomically increments the authoritative database permission version inside the
    /// caller's active database transaction/context. Must execute before transaction commit.
    /// </summary>
    Task IncrementVersionAsync(CancellationToken ct = default);

    /// <summary>
    /// Advances the process-local cache version counter after a permission-affecting
    /// transaction has committed. Never updates the authoritative database version.
    /// </summary>
    void InvalidateLocalCache();
}
