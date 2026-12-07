using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Infrastructure.DB;

namespace Taboor_Infrastructure.Services;

/// <summary>
/// Resolves effective platform permissions from the database with short-lived in-memory caching
/// and immediate version-based invalidation on role or permission mutations.
/// </summary>
public class PlatformPermissionService(
    ApplicationDbContext dbContext,
    IMemoryCache memoryCache) : IPlatformPermissionService
{
    private static long _cacheVersion;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    public async Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var version = Interlocked.Read(ref _cacheVersion);
        var cacheKey = $"platform-perms:v{version}:{userId}";

        if (memoryCache.TryGetValue(cacheKey, out IReadOnlySet<string>? cached) && cached != null)
        {
            return cached;
        }

        var resolved = await LoadFromDatabaseAsync(userId, ct);

        memoryCache.Set(cacheKey, resolved, CacheDuration);
        return resolved;
    }

    public async Task<bool> HasPermissionAsync(string userId, string permission, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(permission))
        {
            return false;
        }

        var permissions = await GetEffectivePermissionsAsync(userId, ct);
        return permissions.Contains(permission);
    }

    public async Task<bool> IsPlatformAdminAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var activeRoleNames = await (
            from ur in dbContext.UserRoles.AsNoTracking()
            join r in dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == userId && r.IsActive && r.Name != null
            select r.Name!
        ).ToListAsync(ct);

        return activeRoleNames.Any(SD.IsPlatformAdminRoleName);
    }

    public void InvalidateAll()
    {
        Interlocked.Increment(ref _cacheVersion);
    }

    private async Task<IReadOnlySet<string>> LoadFromDatabaseAsync(string userId, CancellationToken ct)
    {
        var user = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.IsBlocked, u.LockoutEnd })
            .FirstOrDefaultAsync(ct);

        if (user == null || user.IsBlocked || (user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow))
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var activeRoles = await (
            from ur in dbContext.UserRoles.AsNoTracking()
            join r in dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == userId && r.IsActive
            select new { r.Id, r.Name }
        ).ToListAsync(ct);

        if (activeRoles.Count == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        if (activeRoles.Any(r => SD.IsPlatformAdminRoleName(r.Name)))
        {
            return PermissionRegistry.Default.AllKeys;
        }

        var activeRoleIds = activeRoles.Select(r => r.Id).ToList();

        var claimValues = await dbContext.RoleClaims
            .AsNoTracking()
            .Where(rc => activeRoleIds.Contains(rc.RoleId)
                && rc.ClaimType == Permissions.ClaimType
                && rc.ClaimValue != null)
            .Select(rc => rc.ClaimValue!)
            .ToListAsync(ct);

        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in claimValues)
        {
            if (PermissionRegistry.Default.IsPlatformPermission(value))
            {
                result.Add(value);
            }
        }

        return result;
    }
}
