namespace Taboor_Application.Common.Interfaces;

/// <summary>
/// Resolves effective platform permissions for an authenticated user from trusted
/// server-side state (active roles only), supporting immediate permission revocation
/// even when the user holds a previously issued JWT access token.
/// </summary>
public interface IPlatformPermissionService
{
    Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(string userId, CancellationToken ct = default);
    Task<bool> HasPermissionAsync(string userId, string permission, CancellationToken ct = default);
    Task<bool> IsPlatformAdminAsync(string userId, CancellationToken ct = default);
    void InvalidateAll();
}
