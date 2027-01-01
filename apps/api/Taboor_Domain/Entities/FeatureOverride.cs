namespace Taboor_Domain.Entities;

/// <summary>
/// Tenant-scoped or branch-scoped feature override with expiration, reason, and concurrency tracking.
/// </summary>
public class FeatureOverride
{
    public Guid Id { get; private set; }
    public string FeatureKey { get; private set; } = null!;
    public FeatureOverrideScope Scope { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid? BranchId { get; private set; }
    public FeatureOverrideState State { get; private set; }
    public FeatureRestrictionMode RestrictionMode { get; private set; }
    public string Reason { get; private set; } = null!;
    public DateTime EffectiveFrom { get; private set; }
    public DateTime? ExpiresAt { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTime? RevokedAt { get; private set; }
    public string? RevokedByUserId { get; private set; }
    public string? RevocationReason { get; private set; }
    public DateTime? ExpiredProcessedAt { get; private set; }
    public string? CreatedByUserId { get; private set; }
    public string? UpdatedByUserId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public string ConcurrencyStamp { get; private set; } = Guid.NewGuid().ToString("N");

    public Tenant Tenant { get; private set; } = null!;
    public Branch? Branch { get; private set; }

    private FeatureOverride() { }

    public static FeatureOverride Create(
        string featureKey,
        FeatureOverrideScope scope,
        Guid tenantId,
        Guid? branchId,
        FeatureOverrideState state,
        FeatureRestrictionMode restrictionMode,
        string reason,
        DateTime? expiresAt,
        string? actorUserId,
        DateTime? utcNow = null)
    {
        if (scope == FeatureOverrideScope.Branch && !branchId.HasValue)
        {
            throw new ArgumentException("BranchId is required for branch-scoped overrides.", nameof(branchId));
        }

        if (scope == FeatureOverrideScope.Tenant && branchId.HasValue)
        {
            throw new ArgumentException("BranchId must be null for tenant-scoped overrides.", nameof(branchId));
        }

        var now = utcNow ?? DateTime.UtcNow;
        var normalizedRestriction = state == FeatureOverrideState.Disabled
            ? (restrictionMode == FeatureRestrictionMode.None ? FeatureRestrictionMode.Restricted : restrictionMode)
            : FeatureRestrictionMode.None;

        return new FeatureOverride
        {
            Id = Guid.NewGuid(),
            FeatureKey = featureKey.Trim(),
            Scope = scope,
            TenantId = tenantId,
            BranchId = branchId,
            State = state,
            RestrictionMode = normalizedRestriction,
            Reason = reason.Trim(),
            EffectiveFrom = now,
            ExpiresAt = expiresAt,
            IsActive = true,
            CreatedByUserId = actorUserId,
            UpdatedByUserId = actorUserId,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void Update(
        FeatureOverrideState state,
        FeatureRestrictionMode restrictionMode,
        string reason,
        DateTime? expiresAt,
        string? actorUserId,
        DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        State = state;
        RestrictionMode = state == FeatureOverrideState.Disabled
            ? (restrictionMode == FeatureRestrictionMode.None ? FeatureRestrictionMode.Restricted : restrictionMode)
            : FeatureRestrictionMode.None;
        Reason = reason.Trim();
        EffectiveFrom = now;
        ExpiresAt = expiresAt;
        IsActive = true;
        RevokedAt = null;
        RevokedByUserId = null;
        RevocationReason = null;
        ExpiredProcessedAt = null;
        UpdatedByUserId = actorUserId;
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Revoke(string reason, string? actorUserId, DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        IsActive = false;
        RevokedAt = now;
        RevokedByUserId = actorUserId;
        RevocationReason = reason.Trim();
        UpdatedByUserId = actorUserId;
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkExpired(DateTime utcNow)
    {
        IsActive = false;
        ExpiredProcessedAt = utcNow;
        UpdatedAt = utcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public bool IsEffectivelyActive(DateTime utcNow) =>
        IsActive && (!ExpiresAt.HasValue || ExpiresAt.Value > utcNow);
}
