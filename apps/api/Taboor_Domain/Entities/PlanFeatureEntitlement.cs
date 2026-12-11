namespace Taboor_Domain.Entities;

/// <summary>
/// Commercial feature entitlement configured on a subscription plan.
/// </summary>
public class PlanFeatureEntitlement
{
    public Guid Id { get; private set; }
    public int PlanId { get; private set; }
    public string FeatureKey { get; private set; } = null!;
    public DateTime CreatedAt { get; private set; }
    public string? CreatedByUserId { get; private set; }

    public Plan Plan { get; private set; } = null!;

    private PlanFeatureEntitlement() { }

    public static PlanFeatureEntitlement Create(int planId, string featureKey, string? createdByUserId = null, DateTime? utcNow = null)
    {
        return new PlanFeatureEntitlement
        {
            Id = Guid.NewGuid(),
            PlanId = planId,
            FeatureKey = featureKey.Trim(),
            CreatedAt = utcNow ?? DateTime.UtcNow,
            CreatedByUserId = createdByUserId
        };
    }
}
