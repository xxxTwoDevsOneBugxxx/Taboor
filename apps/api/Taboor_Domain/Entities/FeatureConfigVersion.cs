namespace Taboor_Domain.Entities;

/// <summary>
/// Database-backed cache version marker for immediate cross-instance consistency of feature configuration.
/// </summary>
public class FeatureConfigVersion
{
    public string ScopeKey { get; private set; } = null!;
    public long Version { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private FeatureConfigVersion() { }

    public static FeatureConfigVersion Create(string scopeKey, long initialVersion = 1, DateTime? utcNow = null)
    {
        return new FeatureConfigVersion
        {
            ScopeKey = scopeKey.Trim(),
            Version = initialVersion,
            UpdatedAt = utcNow ?? DateTime.UtcNow
        };
    }

    public void Bump(DateTime? utcNow = null)
    {
        Version++;
        UpdatedAt = utcNow ?? DateTime.UtcNow;
    }
}
