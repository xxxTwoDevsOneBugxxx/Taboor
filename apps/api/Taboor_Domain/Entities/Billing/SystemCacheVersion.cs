namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Durable SQL Server-backed cache version counter for cross-worker invalidation
/// (e.g., platform permissions and billing settings) without external Redis infrastructure.
/// </summary>
public class SystemCacheVersion
{
    public const string PlatformPermissionsKey = "platform-permissions";
    public const string BillingSettingsKey = "billing-settings";

    public string CacheKey { get; private set; } = null!;
    public long Version { get; private set; } = 1;
    public DateTime UpdatedAtUtc { get; private set; }

    private SystemCacheVersion() { }

    public static SystemCacheVersion Create(string cacheKey, long initialVersion = 1)
    {
        if (string.IsNullOrWhiteSpace(cacheKey))
            throw new ArgumentException("CacheKey is required.", nameof(cacheKey));
        if (initialVersion < 1)
            throw new ArgumentOutOfRangeException(nameof(initialVersion), "Initial version must be at least 1.");

        return new SystemCacheVersion
        {
            CacheKey = cacheKey.Trim(),
            Version = initialVersion,
            UpdatedAtUtc = DateTime.UtcNow
        };
    }
}
