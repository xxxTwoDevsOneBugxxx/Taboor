namespace Taboor_Domain.Entities;

/// <summary>
/// Represents a specific billing option (BillingCycle + Currency + Amount) for a Plan.
/// </summary>
public class PlanPrice
{
    public Guid Id { get; private set; }

    public int PlanId { get; private set; }

    public Plan Plan { get; private set; } = null!;

    public BillingCycle BillingCycle { get; private set; }

    public decimal Amount { get; private set; }

    /// <summary>
    /// ISO 4217 3-letter currency code (e.g., EGP).
    /// </summary>
    public string Currency { get; private set; } = "EGP";

    public bool IsActive { get; private set; } = true;

    public DateTime CreatedAt { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    public string ConcurrencyStamp { get; private set; } = Guid.NewGuid().ToString("N");

    private PlanPrice() { }

    public static PlanPrice Create(
        int planId,
        BillingCycle billingCycle,
        decimal amount,
        string currency = "EGP",
        bool isActive = true)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Price amount cannot be negative.");
        }

        var normalizedCurrency = NormalizeCurrency(currency);
        return new PlanPrice
        {
            Id = Guid.NewGuid(),
            PlanId = planId,
            BillingCycle = billingCycle,
            Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero),
            Currency = normalizedCurrency,
            IsActive = isActive,
            CreatedAt = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void Update(decimal amount, bool isActive)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Price amount cannot be negative.");
        }

        Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        IsActive = isActive;
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Activate()
    {
        if (IsActive) return;
        IsActive = true;
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Deactivate()
    {
        if (!IsActive) return;
        IsActive = false;
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public static string NormalizeCurrency(string? currency)
    {
        var normalized = (currency ?? "EGP").Trim().ToUpperInvariant();
        if (normalized.Length != 3)
        {
            throw new ArgumentException("Currency must be a 3-letter ISO 4217 code.", nameof(currency));
        }
        return normalized;
    }
}
