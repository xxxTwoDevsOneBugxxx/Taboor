using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;

namespace Taboor_Infrastructure.Services;

/// <summary>
/// Resolves effective platform permissions from the database with short-lived in-memory caching,
/// SQL Server-backed atomic version invalidation, and bounded fail-closed contention handling.
/// </summary>
public class PlatformPermissionService(
    ApplicationDbContext dbContext,
    IMemoryCache memoryCache,
    ILogger<PlatformPermissionService>? logger = null) : IPlatformPermissionService
{
    private const int MaxConsistencyAttempts = 3;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    private static readonly ConditionalWeakTable<IMemoryCache, CacheVersionBox> VersionBoxes = new();

    // Optional test seams for deterministic in-flight concurrency and fault-injection verification.
    internal Func<Task>? OnBeforePostLoadRevalidationAsync { get; set; }
    internal Func<Task>? OnBeforeIncrementVersionAsync { get; set; }

    private sealed class CacheVersionBox
    {
        public long Version;
    }

    private CacheVersionBox GetVersionBox()
        => VersionBoxes.GetValue(memoryCache, static _ => new CacheVersionBox());

    public async Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var box = GetVersionBox();

        for (var attempt = 0; attempt < MaxConsistencyAttempts; attempt++)
        {
            var dbVersion = await GetAuthoritativeVersionAsync(ct);
            var localVersion = Interlocked.Read(ref box.Version);
            var cacheKey = $"platform-perms:v{dbVersion}:l{localVersion}:{userId}";

            if (memoryCache.TryGetValue(cacheKey, out IReadOnlySet<string>? cached) && cached != null)
            {
                return cached;
            }

            var resolved = await LoadFromDatabaseAsync(userId, ct);

            if (OnBeforePostLoadRevalidationAsync is not null)
            {
                await OnBeforePostLoadRevalidationAsync();
            }

            var postDbVersion = await GetAuthoritativeVersionAsync(ct);
            var postLocalVersion = Interlocked.Read(ref box.Version);

            if (postDbVersion == dbVersion && postLocalVersion == localVersion)
            {
                memoryCache.Set(cacheKey, resolved, CacheDuration);
                return resolved;
            }
        }

        logger?.LogWarning(
            "Failed closed on permission evaluation after {MaxAttempts} attempts due to concurrent permission version changes.",
            MaxConsistencyAttempts);

        throw AppException.ServiceUnavailable(
            "Authorization state is temporarily updating due to concurrent permission changes. Please retry.",
            "AUTH_STATE_CONTENTION");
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

    public async Task IncrementVersionAsync(CancellationToken ct = default)
    {
        if (OnBeforeIncrementVersionAsync is not null)
        {
            await OnBeforeIncrementVersionAsync();
        }

        var updated = await dbContext.SystemCacheVersions
            .Where(x => x.CacheKey == SystemCacheVersion.PlatformPermissionsKey)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Version, x => x.Version + 1)
                .SetProperty(x => x.UpdatedAtUtc, _ => DateTime.UtcNow), ct);

        if (updated == 0)
        {
            throw new InvalidOperationException(
                "Authoritative platform permission version row is missing from SystemCacheVersions.");
        }
    }

    public void InvalidateLocalCache()
    {
        Interlocked.Increment(ref GetVersionBox().Version);
    }

    private async Task<long> GetAuthoritativeVersionAsync(CancellationToken ct)
    {
        var existing = await dbContext.SystemCacheVersions
            .AsNoTracking()
            .Where(x => x.CacheKey == SystemCacheVersion.PlatformPermissionsKey)
            .Select(x => (long?)x.Version)
            .FirstOrDefaultAsync(ct);

        if (!existing.HasValue)
        {
            throw new InvalidOperationException(
                "Authoritative platform permission version row is missing from SystemCacheVersions.");
        }

        return existing.Value;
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
