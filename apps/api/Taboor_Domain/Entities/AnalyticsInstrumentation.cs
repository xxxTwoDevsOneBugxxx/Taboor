namespace Taboor_Domain.Entities;

/// <summary>
/// Lightweight, privacy-conscious daily user engagement record deduplicated per (UserId, ActivityDateCairo).
/// Independent of administrative History audit logs and stores no request payloads, tokens, or PII.
/// </summary>
public class UserDailyActivity
{
    public Guid Id { get; private set; }
    public string UserId { get; private set; } = null!;
    public DateOnly ActivityDateCairo { get; private set; }
    public DateTime FirstSeenAtUtc { get; private set; }
    public DateTime LastSeenAtUtc { get; private set; }
    public int TouchCount { get; private set; }

    private UserDailyActivity() { }

    public static UserDailyActivity Create(string userId, DateOnly activityDateCairo, DateTime utcNow)
    {
        return new UserDailyActivity
        {
            Id = Guid.NewGuid(),
            UserId = userId.Trim(),
            ActivityDateCairo = activityDateCairo,
            FirstSeenAtUtc = utcNow,
            LastSeenAtUtc = utcNow,
            TouchCount = 1
        };
    }

    public void RecordTouch(DateTime utcNow)
    {
        LastSeenAtUtc = utcNow;
        TouchCount++;
    }
}

/// <summary>
/// Lightweight, privacy-conscious daily feature adoption record deduplicated per (FeatureKey, TenantId, UsageDateCairo).
/// Records feature-level usage without storing private tenant operational content.
/// </summary>
public class FeatureDailyUsage
{
    public Guid Id { get; private set; }
    public string FeatureKey { get; private set; } = null!;
    public Guid TenantId { get; private set; }
    public Guid? LastBranchId { get; private set; }
    public DateOnly UsageDateCairo { get; private set; }
    public DateTime FirstUsedAtUtc { get; private set; }
    public DateTime LastUsedAtUtc { get; private set; }
    public int EventCount { get; private set; }

    private FeatureDailyUsage() { }

    public static FeatureDailyUsage Create(
        string featureKey,
        Guid tenantId,
        Guid? branchId,
        DateOnly usageDateCairo,
        DateTime utcNow)
    {
        return new FeatureDailyUsage
        {
            Id = Guid.NewGuid(),
            FeatureKey = featureKey.Trim(),
            TenantId = tenantId,
            LastBranchId = branchId,
            UsageDateCairo = usageDateCairo,
            FirstUsedAtUtc = utcNow,
            LastUsedAtUtc = utcNow,
            EventCount = 1
        };
    }

    public void RecordUsage(Guid? branchId, DateTime utcNow)
    {
        if (branchId.HasValue)
        {
            LastBranchId = branchId;
        }
        LastUsedAtUtc = utcNow;
        EventCount++;
    }
}

/// <summary>
/// Tracks when analytics instrumentation began so historical queries distinguish unavailable periods from zero activity.
/// </summary>
public class AnalyticsCoverageState
{
    public string Key { get; private set; } = null!;
    public DateTime StartedAtUtc { get; private set; }
    public string? Notes { get; private set; }

    private AnalyticsCoverageState() { }

    public static AnalyticsCoverageState Create(string key, DateTime startedAtUtc, string? notes = null)
    {
        return new AnalyticsCoverageState
        {
            Key = key.Trim(),
            StartedAtUtc = startedAtUtc,
            Notes = notes
        };
    }
}
