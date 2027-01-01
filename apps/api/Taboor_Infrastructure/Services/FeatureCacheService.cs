using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Services;

/// <summary>
/// Provides DB-backed versioned cache keys for immediate consistency across requests and processes,
/// combined with in-process IMemoryCache version tracking.
/// </summary>
public sealed class FeatureCacheService(
    IApplicationDbContext context,
    IMemoryCache memoryCache) : IFeatureCacheService
{
    private const string GlobalScopeKey = "global";
    private static string TenantScopeKey(Guid tenantId) => $"tenant:{tenantId}";

    private long _localGlobalVersion;

    public async Task<(long GlobalVersion, long TenantVersion)> GetVersionsAsync(Guid? tenantId, CancellationToken ct)
    {
        var keys = tenantId.HasValue
            ? new[] { GlobalScopeKey, TenantScopeKey(tenantId.Value) }
            : new[] { GlobalScopeKey };

        var rows = await context.FeatureConfigVersions
            .AsNoTracking()
            .Where(v => keys.Contains(v.ScopeKey))
            .ToListAsync(ct);

        var dbGlobal = rows.FirstOrDefault(r => r.ScopeKey == GlobalScopeKey)?.Version ?? 0L;
        var dbTenant = tenantId.HasValue
            ? rows.FirstOrDefault(r => r.ScopeKey == TenantScopeKey(tenantId.Value))?.Version ?? 0L
            : 0L;

        var localGlobal = Interlocked.Read(ref _localGlobalVersion);
        var localTenant = tenantId.HasValue && memoryCache.TryGetValue($"feat-ver:{tenantId.Value}", out long tv) ? tv : 0L;

        return (dbGlobal + localGlobal, dbTenant + localTenant);
    }

    public async Task BumpGlobalVersionAsync(CancellationToken ct)
    {
        await UpsertAndBumpAsync(GlobalScopeKey, ct);
        InvalidateLocalGlobal();
    }

    public async Task BumpTenantVersionAsync(Guid tenantId, CancellationToken ct)
    {
        await UpsertAndBumpAsync(TenantScopeKey(tenantId), ct);
        InvalidateLocalTenant(tenantId);
    }

    public void InvalidateLocalGlobal()
    {
        Interlocked.Increment(ref _localGlobalVersion);
    }

    public void InvalidateLocalTenant(Guid tenantId)
    {
        var key = $"feat-ver:{tenantId}";
        var current = memoryCache.TryGetValue(key, out long v) ? v : 0L;
        memoryCache.Set(key, current + 1, TimeSpan.FromHours(1));
    }

    private async Task UpsertAndBumpAsync(string scopeKey, CancellationToken ct)
    {
        var updated = await context.FeatureConfigVersions
            .Where(v => v.ScopeKey == scopeKey)
            .ExecuteUpdateAsync(s => s
                .SetProperty(v => v.Version, v => v.Version + 1)
                .SetProperty(v => v.UpdatedAt, _ => DateTime.UtcNow), ct);

        if (updated == 0)
        {
            context.FeatureConfigVersions.Add(FeatureConfigVersion.Create(scopeKey, 1, DateTime.UtcNow));
            try
            {
                await context.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Concurrent insert won the race; bump the existing row.
                await context.FeatureConfigVersions
                    .Where(v => v.ScopeKey == scopeKey)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(v => v.Version, v => v.Version + 1)
                        .SetProperty(v => v.UpdatedAt, _ => DateTime.UtcNow), ct);
            }
        }
    }
}
