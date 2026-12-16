namespace Taboor_Domain.Entities.Billing;

public class PaymentDispute
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PaymentId { get; private set; }
    public BillingEnvironment Environment { get; private set; }
    public string ProviderKey { get; private set; } = null!;
    public string ProviderDisputeId { get; private set; } = null!;
    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;
    public decimal DisputedAmount { get; private set; }
    public decimal ChargebackFeeAmount { get; private set; }
    public DisputeStatus Status { get; private set; }
    public string Reason { get; private set; } = null!;
    public string? AdminNotes { get; private set; }
    public DateTime OpenedAtUtc { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public Tenant Tenant { get; private set; } = null!;
    public BillingPayment Payment { get; private set; } = null!;

    private PaymentDispute() { }

    public static PaymentDispute Open(
        BillingPayment payment,
        string providerDisputeId,
        decimal disputedAmount,
        decimal chargebackFeeAmount,
        string reason,
        string? adminNotes = null)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (string.IsNullOrWhiteSpace(providerDisputeId))
            throw new ArgumentException("ProviderDisputeId is required.", nameof(providerDisputeId));
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Dispute reason is required.", nameof(reason));
        if (chargebackFeeAmount < 0m)
            throw new ArgumentOutOfRangeException(nameof(chargebackFeeAmount), "ChargebackFeeAmount cannot be negative.");

        var amount = BillingMoney.RequirePositive(disputedAmount, nameof(disputedAmount));
        if (amount > payment.Amount)
            throw new InvalidOperationException("Disputed amount cannot exceed payment amount.");

        return new PaymentDispute
        {
            Id = Guid.NewGuid(),
            TenantId = payment.TenantId,
            PaymentId = payment.Id,
            Environment = payment.Environment,
            ProviderKey = payment.GatewayKey,
            ProviderDisputeId = providerDisputeId.Trim(),
            Currency = payment.Currency,
            DisputedAmount = amount,
            ChargebackFeeAmount = BillingMoney.Round(chargebackFeeAmount),
            Status = DisputeStatus.Opened,
            Reason = reason.Trim(),
            AdminNotes = string.IsNullOrWhiteSpace(adminNotes) ? null : adminNotes.Trim(),
            OpenedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void UpdateNotes(string? adminNotes, bool markUnderReview = false)
    {
        AdminNotes = string.IsNullOrWhiteSpace(adminNotes) ? null : adminNotes.Trim();
        if (markUnderReview && Status == DisputeStatus.Opened)
            Status = DisputeStatus.UnderReview;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Resolve(bool won, string? adminNotes = null)
    {
        if (Status is DisputeStatus.Won or DisputeStatus.Lost or DisputeStatus.Closed)
            throw new InvalidOperationException($"Dispute is already finalized in '{Status}' status.");

        Status = won ? DisputeStatus.Won : DisputeStatus.Lost;
        if (!string.IsNullOrWhiteSpace(adminNotes))
            AdminNotes = adminNotes.Trim();
        ResolvedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}
