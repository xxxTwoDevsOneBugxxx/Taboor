using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;

namespace Taboor_Application.Features.Settings.Services;

public sealed record CachedSectionSnapshot(
    string SectionKey,
    long Version,
    string ConcurrencyStamp,
    DateTime? UpdatedAtUtc,
    string? UpdatedByDisplayName,
    IReadOnlyDictionary<string, CachedSettingOverride> Overrides);

public sealed record CachedSettingOverride(
    string SettingKey,
    string SerializedValue,
    DateTime UpdatedAtUtc,
    string? UpdatedByDisplayName);

public interface IPlatformSettingsCache
{
    TimeSpan CacheLifetime { get; }
    bool TryGetSection(string sectionKey, out CachedSectionSnapshot? snapshot);
    void SetSection(string sectionKey, CachedSectionSnapshot snapshot);
    void InvalidateSection(string sectionKey);
    void InvalidateAll();
    int GetCachedEntryCount();
}

/// <summary>
/// In-process IMemoryCache wrapper for Platform Settings with bounded TTL and
/// post-commit section-level invalidation.
/// Note: Without a distributed backplane, other application instances observe committed
/// updates within the bounded <see cref="CacheLifetime"/> or upon restart.
/// </summary>
public sealed class PlatformSettingsCache(IMemoryCache memoryCache) : IPlatformSettingsCache
{
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromMinutes(5);
    private const string Prefix = "platform_settings:section:";

    private readonly ConcurrentDictionary<string, byte> _trackedKeys = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource _globalResetToken = new();
    private readonly object _sync = new();

    public TimeSpan CacheLifetime => DefaultLifetime;

    public bool TryGetSection(string sectionKey, out CachedSectionSnapshot? snapshot)
    {
        var key = BuildKey(sectionKey);
        return memoryCache.TryGetValue(key, out snapshot);
    }

    public void SetSection(string sectionKey, CachedSectionSnapshot snapshot)
    {
        var key = BuildKey(sectionKey);
        CancellationTokenSource resetCts;
        lock (_sync)
        {
            resetCts = _globalResetToken;
        }

        var options = new MemoryCacheEntryOptions()
            .SetAbsoluteExpiration(DefaultLifetime)
            .AddExpirationToken(new CancellationChangeToken(resetCts.Token));

        memoryCache.Set(key, snapshot, options);
        _trackedKeys.TryAdd(key, 0);
    }

    public void InvalidateSection(string sectionKey)
    {
        var key = BuildKey(sectionKey);
        memoryCache.Remove(key);
        _trackedKeys.TryRemove(key, out _);
    }

    public void InvalidateAll()
    {
        CancellationTokenSource oldCts;
        lock (_sync)
        {
            oldCts = _globalResetToken;
            _globalResetToken = new CancellationTokenSource();
        }

        oldCts.Cancel();
        oldCts.Dispose();

        foreach (var key in _trackedKeys.Keys)
        {
            memoryCache.Remove(key);
            _trackedKeys.TryRemove(key, out _);
        }
    }

    public int GetCachedEntryCount()
    {
        var count = 0;
        foreach (var key in _trackedKeys.Keys)
        {
            if (memoryCache.TryGetValue(key, out _))
            {
                count++;
            }
            else
            {
                _trackedKeys.TryRemove(key, out _);
            }
        }

        return count;
    }

    private static string BuildKey(string sectionKey)
        => $"{Prefix}{sectionKey.Trim().ToLowerInvariant()}";
}
