namespace Taboor_Domain.Entities;

/// <summary>
/// Persistent platform-wide availability and restriction configuration for a registered feature.
/// </summary>
public class GlobalFeatureFlag
{
    public Guid Id { get; private set; }
    public string FeatureKey { get; private set; } = null!;
    public bool IsEnabled { get; private set; } = true;
    public FeatureRestrictionMode RestrictionMode { get; private set; } = FeatureRestrictionMode.None;
    public string? Reason { get; private set; }
    public DateTime EffectiveFrom { get; private set; }
    public DateTime? ExpiresAt { get; private set; }
    public DateTime? ExpiredProcessedAt { get; private set; }
    public string? UpdatedByUserId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public string ConcurrencyStamp { get; private set; } = Guid.NewGuid().ToString("N");

    private GlobalFeatureFlag() { }

    public static GlobalFeatureFlag Create(
        string featureKey,
        bool isEnabled,
        FeatureRestrictionMode restrictionMode,
        string? reason,
        DateTime? expiresAt,
        string? updatedByUserId,
        DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        return new GlobalFeatureFlag
        {
            Id = Guid.NewGuid(),
            FeatureKey = featureKey.Trim(),
            IsEnabled = isEnabled,
            RestrictionMode = restrictionMode,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            EffectiveFrom = now,
            ExpiresAt = expiresAt,
            ExpiredProcessedAt = null,
            UpdatedByUserId = updatedByUserId,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void Update(
        bool isEnabled,
        FeatureRestrictionMode restrictionMode,
        string? reason,
        DateTime? expiresAt,
        string? updatedByUserId,
        DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        IsEnabled = isEnabled;
        RestrictionMode = restrictionMode;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        EffectiveFrom = now;
        ExpiresAt = expiresAt;
        ExpiredProcessedAt = null;
        UpdatedByUserId = updatedByUserId;
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public bool IsRestrictionActive(DateTime utcNow)
    {
        if (IsEnabled && RestrictionMode == FeatureRestrictionMode.None)
        {
            return false;
        }

        return !ExpiresAt.HasValue || ExpiresAt.Value > utcNow;
    }

    public void MarkExpiredProcessed(DateTime utcNow)
    {
        IsEnabled = true;
        RestrictionMode = FeatureRestrictionMode.None;
        ExpiredProcessedAt = utcNow;
        UpdatedAt = utcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}
