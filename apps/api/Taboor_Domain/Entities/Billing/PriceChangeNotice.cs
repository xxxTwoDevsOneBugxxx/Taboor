namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Records advance customer notice for grandfathering changes (ApplyCurrentPlanTerms),
/// enforcing >= 30 days (or configured minimum) advance notice before price increases take effect.
/// </summary>
public class PriceChangeNotice
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid TenantSubscriptionId { get; private set; }
    public Guid? NewPlanPriceId { get; private set; }
    public decimal CurrentAgreedPrice { get; private set; }
    public decimal NewAgreedPrice { get; private set; }
    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;
    public DateTime NotifiedAtUtc { get; private set; }
    public DateTime EarliestEffectiveAtUtc { get; private set; }
    public string? SentByUserId { get; private set; }
    public string? Notes { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public Tenant Tenant { get; private set; } = null!;
    public TenantSubscription TenantSubscription { get; private set; } = null!;

    private PriceChangeNotice() { }

    public static PriceChangeNotice Create(
        Guid tenantId,
        Guid tenantSubscriptionId,
        Guid? newPlanPriceId,
        decimal currentAgreedPrice,
        decimal newAgreedPrice,
        string currency,
        int minimumNoticeDays,
        DateTime? notifiedAtUtc = null,
        string? sentByUserId = null,
        string? notes = null)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId is required.", nameof(tenantId));
        if (tenantSubscriptionId == Guid.Empty) throw new ArgumentException("TenantSubscriptionId is required.", nameof(tenantSubscriptionId));

        var effectiveDays = Math.Max(30, minimumNoticeDays);
        var now = notifiedAtUtc ?? DateTime.UtcNow;

        return new PriceChangeNotice
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            TenantSubscriptionId = tenantSubscriptionId,
            NewPlanPriceId = newPlanPriceId,
            CurrentAgreedPrice = BillingMoney.Round(Math.Max(0m, currentAgreedPrice)),
            NewAgreedPrice = BillingMoney.Round(Math.Max(0m, newAgreedPrice)),
            Currency = BillingMoney.NormalizeCurrency(currency),
            NotifiedAtUtc = now,
            EarliestEffectiveAtUtc = now.AddDays(effectiveDays),
            SentByUserId = string.IsNullOrWhiteSpace(sentByUserId) ? null : sentByUserId.Trim(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }
}
