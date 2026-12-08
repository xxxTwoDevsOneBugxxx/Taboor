namespace Taboor_Domain.Entities;

/// <summary>
/// Represents a commercial subscription contract binding a business Tenant to a specific Plan,
/// storing an immutable-at-capture snapshot of agreed pricing and resource limits.
/// </summary>
public class TenantSubscription
{
    private readonly List<TenantSubscriptionTermHistory> _termHistory = [];

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Tenant Tenant { get; private set; } = null!;

    public int PlanId { get; private set; }

    public Plan Plan { get; private set; } = null!;

    public Guid? PlanPriceId { get; private set; }

    public PlanPrice? PlanPrice { get; private set; }

    public decimal AgreedPrice { get; private set; }

    public string Currency { get; private set; } = "EGP";

    public BillingCycle BillingCycle { get; private set; }

    public int? MaxBranches { get; private set; }

    public int? MaxStaff { get; private set; }

    public int? MaxStaffPerBranch { get; private set; }

    public int? MaxServices { get; private set; }

    public int? MaxServicesPerBranch { get; private set; }

    public int? MaxCounters { get; private set; }

    public int? MaxCountersPerBranch { get; private set; }

    public int? MaxMonthlyTickets { get; private set; }

    public int? MaxMonthlyAppointments { get; private set; }

    public DateTime TermsCapturedAt { get; private set; }

    public SubscriptionStatus Status { get; private set; }

    public DateTime StartDate { get; private set; }

    public DateTime EndDate { get; private set; }

    public DateTime? TrialEndsAt { get; private set; }

    public bool AutoRenew { get; private set; } = true;

    public string? ExternalSubscriptionId { get; private set; }

    public DateTime? CanceledAt { get; private set; }

    public string? CancellationReason { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    public string ConcurrencyStamp { get; private set; } = Guid.NewGuid().ToString("N");

    public IReadOnlyCollection<TenantSubscriptionTermHistory> TermHistory => _termHistory.AsReadOnly();

    private TenantSubscription() { }

    public static TenantSubscription CreateTrial(
        Guid tenantId,
        int planId,
        Guid? planPriceId,
        decimal agreedPrice,
        string currency,
        BillingCycle billingCycle,
        PlanResourceLimits limits,
        int trialDays = 14,
        string? externalSubscriptionId = null)
    {
        var now = DateTime.UtcNow;
        var trialEnd = now.AddDays(trialDays);

        return new TenantSubscription
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PlanId = planId,
            PlanPriceId = planPriceId,
            AgreedPrice = decimal.Round(agreedPrice, 2, MidpointRounding.AwayFromZero),
            Currency = PlanPrice.NormalizeCurrency(currency),
            BillingCycle = billingCycle,
            MaxBranches = limits.MaxBranches,
            MaxStaff = limits.MaxStaff,
            MaxStaffPerBranch = limits.MaxStaffPerBranch,
            MaxServices = limits.MaxServices,
            MaxServicesPerBranch = limits.MaxServicesPerBranch,
            MaxCounters = limits.MaxCounters,
            MaxCountersPerBranch = limits.MaxCountersPerBranch,
            MaxMonthlyTickets = limits.MaxMonthlyTickets,
            MaxMonthlyAppointments = limits.MaxMonthlyAppointments,
            TermsCapturedAt = now,
            Status = SubscriptionStatus.Trialing,
            StartDate = now,
            EndDate = trialEnd,
            TrialEndsAt = trialEnd,
            AutoRenew = false,
            ExternalSubscriptionId = externalSubscriptionId?.Trim(),
            CreatedAt = now,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public static TenantSubscription CreateActive(
        Guid tenantId,
        int planId,
        Guid? planPriceId,
        decimal agreedPrice,
        string currency,
        BillingCycle billingCycle,
        PlanResourceLimits limits,
        DateTime startDate,
        DateTime endDate,
        string? externalSubscriptionId = null,
        bool autoRenew = true)
    {
        var now = DateTime.UtcNow;

        return new TenantSubscription
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PlanId = planId,
            PlanPriceId = planPriceId,
            AgreedPrice = decimal.Round(agreedPrice, 2, MidpointRounding.AwayFromZero),
            Currency = PlanPrice.NormalizeCurrency(currency),
            BillingCycle = billingCycle,
            MaxBranches = limits.MaxBranches,
            MaxStaff = limits.MaxStaff,
            MaxStaffPerBranch = limits.MaxStaffPerBranch,
            MaxServices = limits.MaxServices,
            MaxServicesPerBranch = limits.MaxServicesPerBranch,
            MaxCounters = limits.MaxCounters,
            MaxCountersPerBranch = limits.MaxCountersPerBranch,
            MaxMonthlyTickets = limits.MaxMonthlyTickets,
            MaxMonthlyAppointments = limits.MaxMonthlyAppointments,
            TermsCapturedAt = now,
            Status = SubscriptionStatus.Active,
            StartDate = startDate,
            EndDate = endDate,
            TrialEndsAt = null,
            AutoRenew = autoRenew,
            ExternalSubscriptionId = externalSubscriptionId?.Trim(),
            CreatedAt = now,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public PlanResourceLimits GetEffectiveLimits() => new(
        MaxBranches,
        MaxStaff,
        MaxStaffPerBranch,
        MaxServices,
        MaxServicesPerBranch,
        MaxCounters,
        MaxCountersPerBranch,
        MaxMonthlyTickets,
        MaxMonthlyAppointments);

    public void UpdateExternalSubscriptionId(string externalSubscriptionId)
    {
        ExternalSubscriptionId = externalSubscriptionId.Trim();
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void RenewKeepingTerms(DateTime newEndDate, string? externalSubscriptionId = null)
    {
        var now = DateTime.UtcNow;
        Status = SubscriptionStatus.Active;
        StartDate = EndDate > now ? EndDate : now;
        EndDate = newEndDate;
        TrialEndsAt = null;
        CanceledAt = null;
        CancellationReason = null;
        if (!string.IsNullOrWhiteSpace(externalSubscriptionId))
        {
            ExternalSubscriptionId = externalSubscriptionId.Trim();
        }
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public TenantSubscriptionTermHistory RenewApplyingCurrentTerms(
        DateTime newEndDate,
        Guid? newPlanPriceId,
        decimal newAgreedPrice,
        string newCurrency,
        BillingCycle newBillingCycle,
        PlanResourceLimits newLimits,
        string? externalSubscriptionId = null,
        string? actorUserId = null)
    {
        var history = TenantSubscriptionTermHistory.FromSubscription(this, "RenewedWithCurrentTerms", actorUserId);
        _termHistory.Add(history);

        var now = DateTime.UtcNow;
        PlanPriceId = newPlanPriceId;
        AgreedPrice = decimal.Round(newAgreedPrice, 2, MidpointRounding.AwayFromZero);
        Currency = PlanPrice.NormalizeCurrency(newCurrency);
        BillingCycle = newBillingCycle;
        MaxBranches = newLimits.MaxBranches;
        MaxStaff = newLimits.MaxStaff;
        MaxStaffPerBranch = newLimits.MaxStaffPerBranch;
        MaxServices = newLimits.MaxServices;
        MaxServicesPerBranch = newLimits.MaxServicesPerBranch;
        MaxCounters = newLimits.MaxCounters;
        MaxCountersPerBranch = newLimits.MaxCountersPerBranch;
        MaxMonthlyTickets = newLimits.MaxMonthlyTickets;
        MaxMonthlyAppointments = newLimits.MaxMonthlyAppointments;
        TermsCapturedAt = now;

        Status = SubscriptionStatus.Active;
        StartDate = EndDate > now ? EndDate : now;
        EndDate = newEndDate;
        TrialEndsAt = null;
        CanceledAt = null;
        CancellationReason = null;
        if (!string.IsNullOrWhiteSpace(externalSubscriptionId))
        {
            ExternalSubscriptionId = externalSubscriptionId.Trim();
        }
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
        return history;
    }

    public TenantSubscriptionTermHistory ChangePlan(
        int newPlanId,
        Guid? newPlanPriceId,
        decimal newAgreedPrice,
        string newCurrency,
        BillingCycle newBillingCycle,
        PlanResourceLimits newLimits,
        DateTime newEndDate,
        string? actorUserId = null)
    {
        var history = TenantSubscriptionTermHistory.FromSubscription(this, "PlanChanged", actorUserId);
        _termHistory.Add(history);

        var now = DateTime.UtcNow;
        PlanId = newPlanId;
        PlanPriceId = newPlanPriceId;
        AgreedPrice = decimal.Round(newAgreedPrice, 2, MidpointRounding.AwayFromZero);
        Currency = PlanPrice.NormalizeCurrency(newCurrency);
        BillingCycle = newBillingCycle;
        MaxBranches = newLimits.MaxBranches;
        MaxStaff = newLimits.MaxStaff;
        MaxStaffPerBranch = newLimits.MaxStaffPerBranch;
        MaxServices = newLimits.MaxServices;
        MaxServicesPerBranch = newLimits.MaxServicesPerBranch;
        MaxCounters = newLimits.MaxCounters;
        MaxCountersPerBranch = newLimits.MaxCountersPerBranch;
        MaxMonthlyTickets = newLimits.MaxMonthlyTickets;
        MaxMonthlyAppointments = newLimits.MaxMonthlyAppointments;
        TermsCapturedAt = now;

        Status = SubscriptionStatus.Active;
        EndDate = newEndDate;
        TrialEndsAt = null;
        CanceledAt = null;
        CancellationReason = null;
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
        return history;
    }

    public void Cancel(string? reason = null)
    {
        Status = SubscriptionStatus.Canceled;
        AutoRenew = false;
        CanceledAt = DateTime.UtcNow;
        CancellationReason = reason?.Trim();
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkPastDue()
    {
        Status = SubscriptionStatus.PastDue;
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Expire()
    {
        Status = SubscriptionStatus.Expired;
        AutoRenew = false;
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public bool IsActiveOrInTrial()
    {
        var now = DateTime.UtcNow;
        if (Status == SubscriptionStatus.Active && EndDate >= now)
            return true;

        if (Status == SubscriptionStatus.Trialing && TrialEndsAt.HasValue && TrialEndsAt.Value >= now)
            return true;

        return false;
    }
}
