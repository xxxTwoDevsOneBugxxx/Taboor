namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Represents an end-of-period scheduled plan downgrade or Yearly -> Monthly cycle switch.
/// </summary>
public class ScheduledPlanChange
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid TenantSubscriptionId { get; private set; }
    public int TargetPlanId { get; private set; }
    public Guid? TargetPlanPriceId { get; private set; }
    public BillingCycle TargetBillingCycle { get; private set; }
    public decimal TargetAgreedPrice { get; private set; }
    public string TargetCurrency { get; private set; } = BillingMoney.DefaultCurrency;
    public DateTime EffectiveAtUtc { get; private set; }
    public ScheduledPlanChangeStatus Status { get; private set; }
    public string? Reason { get; private set; }
    public string? RequestedByUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? ExecutedAtUtc { get; private set; }
    public DateTime? CanceledAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public Tenant Tenant { get; private set; } = null!;
    public TenantSubscription TenantSubscription { get; private set; } = null!;

    private ScheduledPlanChange() { }

    public static ScheduledPlanChange Create(
        Guid tenantId,
        Guid tenantSubscriptionId,
        int targetPlanId,
        Guid? targetPlanPriceId,
        BillingCycle targetBillingCycle,
        decimal targetAgreedPrice,
        string targetCurrency,
        DateTime effectiveAtUtc,
        string? reason = null,
        string? requestedByUserId = null)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId is required.", nameof(tenantId));
        if (tenantSubscriptionId == Guid.Empty) throw new ArgumentException("TenantSubscriptionId is required.", nameof(tenantSubscriptionId));
        if (targetPlanId <= 0) throw new ArgumentOutOfRangeException(nameof(targetPlanId));

        return new ScheduledPlanChange
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            TenantSubscriptionId = tenantSubscriptionId,
            TargetPlanId = targetPlanId,
            TargetPlanPriceId = targetPlanPriceId,
            TargetBillingCycle = targetBillingCycle,
            TargetAgreedPrice = BillingMoney.Round(Math.Max(0m, targetAgreedPrice)),
            TargetCurrency = BillingMoney.NormalizeCurrency(targetCurrency),
            EffectiveAtUtc = effectiveAtUtc,
            Status = ScheduledPlanChangeStatus.Pending,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            RequestedByUserId = string.IsNullOrWhiteSpace(requestedByUserId) ? null : requestedByUserId.Trim(),
            CreatedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void MarkExecuted()
    {
        if (Status != ScheduledPlanChangeStatus.Pending)
            throw new InvalidOperationException($"Cannot execute scheduled change in '{Status}' status.");
        Status = ScheduledPlanChangeStatus.Executed;
        ExecutedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Cancel()
    {
        if (Status != ScheduledPlanChangeStatus.Pending)
            throw new InvalidOperationException($"Cannot cancel scheduled change in '{Status}' status.");
        Status = ScheduledPlanChangeStatus.Canceled;
        CanceledAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Supersede()
    {
        if (Status != ScheduledPlanChangeStatus.Pending) return;
        Status = ScheduledPlanChangeStatus.Superseded;
        CanceledAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}
