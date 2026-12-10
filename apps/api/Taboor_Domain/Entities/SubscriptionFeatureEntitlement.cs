namespace Taboor_Domain.Entities;

/// <summary>
/// Immutable commercial feature entitlement snapshot captured for a TenantSubscription.
/// </summary>
public class TenantSubscriptionFeatureEntitlement
{
    public Guid Id { get; private set; }
    public Guid TenantSubscriptionId { get; private set; }
    public Guid TenantId { get; private set; }
    public string FeatureKey { get; private set; } = null!;
    public bool IsMigrationInitialized { get; private set; }
    public DateTime CapturedAt { get; private set; }

    public TenantSubscription TenantSubscription { get; private set; } = null!;

    private TenantSubscriptionFeatureEntitlement() { }

    public static TenantSubscriptionFeatureEntitlement Create(
        Guid tenantSubscriptionId,
        Guid tenantId,
        string featureKey,
        bool isMigrationInitialized = false,
        DateTime? utcNow = null)
    {
        return new TenantSubscriptionFeatureEntitlement
        {
            Id = Guid.NewGuid(),
            TenantSubscriptionId = tenantSubscriptionId,
            TenantId = tenantId,
            FeatureKey = featureKey.Trim(),
            IsMigrationInitialized = isMigrationInitialized,
            CapturedAt = utcNow ?? DateTime.UtcNow
        };
    }
}

/// <summary>
/// Immutable historical feature entitlement snapshot linked to a TenantSubscriptionTermHistory record.
/// </summary>
public class TenantSubscriptionTermFeatureEntitlement
{
    public Guid Id { get; private set; }
    public Guid TenantSubscriptionTermHistoryId { get; private set; }
    public Guid TenantId { get; private set; }
    public string FeatureKey { get; private set; } = null!;
    public bool IsMigrationInitialized { get; private set; }
    public DateTime CapturedAt { get; private set; }

    public TenantSubscriptionTermHistory TermHistory { get; private set; } = null!;

    private TenantSubscriptionTermFeatureEntitlement() { }

    public static TenantSubscriptionTermFeatureEntitlement Create(
        Guid termHistoryId,
        Guid tenantId,
        string featureKey,
        bool isMigrationInitialized = false,
        DateTime? utcNow = null)
    {
        return new TenantSubscriptionTermFeatureEntitlement
        {
            Id = Guid.NewGuid(),
            TenantSubscriptionTermHistoryId = termHistoryId,
            TenantId = tenantId,
            FeatureKey = featureKey.Trim(),
            IsMigrationInitialized = isMigrationInitialized,
            CapturedAt = utcNow ?? DateTime.UtcNow
        };
    }
}
