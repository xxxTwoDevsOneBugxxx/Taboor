namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Explicit customer consent record for recurring/auto-renewal billing.
/// Pre-Phase-11 AutoRenew flags without an active consent record must never trigger automatic charges.
/// </summary>
public class SubscriptionBillingConsent
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid TenantSubscriptionId { get; private set; }
    public bool IsConsented { get; private set; }
    public DateTime ConsentedAtUtc { get; private set; }
    public string? ConsentedByUserId { get; private set; }
    public string ConsentSource { get; private set; } = null!;
    public DateTime? RevokedAtUtc { get; private set; }
    public string? RevokedByUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public Tenant Tenant { get; private set; } = null!;
    public TenantSubscription TenantSubscription { get; private set; } = null!;

    private SubscriptionBillingConsent() { }

    public static SubscriptionBillingConsent Grant(
        Guid tenantId,
        Guid tenantSubscriptionId,
        string consentSource,
        string? consentedByUserId = null)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId is required.", nameof(tenantId));
        if (tenantSubscriptionId == Guid.Empty)
            throw new ArgumentException("TenantSubscriptionId is required.", nameof(tenantSubscriptionId));
        if (string.IsNullOrWhiteSpace(consentSource))
            throw new ArgumentException("ConsentSource is required.", nameof(consentSource));

        var now = DateTime.UtcNow;
        return new SubscriptionBillingConsent
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            TenantSubscriptionId = tenantSubscriptionId,
            IsConsented = true,
            ConsentedAtUtc = now,
            ConsentedByUserId = string.IsNullOrWhiteSpace(consentedByUserId) ? null : consentedByUserId.Trim(),
            ConsentSource = consentSource.Trim(),
            CreatedAtUtc = now,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void Revoke(string? revokedByUserId = null)
    {
        if (!IsConsented) return;

        IsConsented = false;
        RevokedAtUtc = DateTime.UtcNow;
        RevokedByUserId = string.IsNullOrWhiteSpace(revokedByUserId) ? null : revokedByUserId.Trim();
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}
