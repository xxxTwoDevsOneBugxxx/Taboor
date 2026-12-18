using Taboor_Domain.Entities.Billing;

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

    public string PlanNameSnapshot { get; private set; } = string.Empty;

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

    public bool WasTrial { get; private set; }

    public bool AutoRenew { get; private set; } = true;

    public string? ExternalSubscriptionId { get; private set; }

    public bool CancelAtPeriodEnd { get; private set; }

    public DateTime? ScheduledCancellationRequestedAt { get; private set; }

    public string? ScheduledCancellationRequestedByUserId { get; private set; }

    public string? ScheduledCancellationReason { get; private set; }

    public DateTime? ScheduledCancellationEffectiveAt { get; private set; }

    public DateTime? CanceledAt { get; private set; }

    public string? CancellationReason { get; private set; }

    public SubscriptionCancellationSource CancellationSource { get; private set; } = SubscriptionCancellationSource.Unknown;

    public Guid? CanceledEntitlementId { get; private set; }

    public Guid? CancellationInvoiceId { get; private set; }

    public Guid? CancellationTriggerPaymentId { get; private set; }

    public Guid? CancellationTriggerDisputeId { get; private set; }

    public Guid? CancellationTriggerRefundId { get; private set; }

    public DateTime? LastFinancialTerminationAtUtc { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    public DateTime? GracePeriodEndsAtUtc { get; private set; }

    public Guid? LastRenewalInvoiceId { get; private set; }

    public DateTime? LastRenewalBilledPeriodEndUtc { get; private set; }

    public Guid CurrentEntitlementId { get; private set; }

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
        string? externalSubscriptionId = null,
        string? planNameSnapshot = null,
        string? actorUserId = null)
    {
        var now = DateTime.UtcNow;
        var trialEnd = now.AddDays(trialDays);

        var subscription = new TenantSubscription
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PlanId = planId,
            PlanNameSnapshot = planNameSnapshot?.Trim() ?? string.Empty,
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
            WasTrial = true,
            AutoRenew = false,
            CancelAtPeriodEnd = false,
            ExternalSubscriptionId = externalSubscriptionId?.Trim(),
            CreatedAt = now,
            CurrentEntitlementId = Guid.NewGuid(),
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };

        subscription._termHistory.Add(
            TenantSubscriptionTermHistory.FromSubscription(
                subscription,
                SubscriptionTermChangeTypes.TrialCreated,
                actorUserId));

        return subscription;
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
        bool autoRenew = true,
        string? planNameSnapshot = null,
        string? actorUserId = null)
    {
        var now = DateTime.UtcNow;

        var subscription = new TenantSubscription
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PlanId = planId,
            PlanNameSnapshot = planNameSnapshot?.Trim() ?? string.Empty,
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
            WasTrial = false,
            AutoRenew = autoRenew,
            CancelAtPeriodEnd = false,
            ExternalSubscriptionId = externalSubscriptionId?.Trim(),
            CreatedAt = now,
            CurrentEntitlementId = Guid.NewGuid(),
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };

        subscription._termHistory.Add(
            TenantSubscriptionTermHistory.FromSubscription(
                subscription,
                SubscriptionTermChangeTypes.SubscriptionCreated,
                actorUserId));

        return subscription;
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

    public static DateTime AddBillingCycle(DateTime baseDate, BillingCycle cycle) =>
        cycle == BillingCycle.Yearly
            ? baseDate.AddYears(1)
            : baseDate.AddMonths(1);

    public TenantSubscriptionTermHistory RenewKeepingTerms(
        DateTime newEndDate,
        string? externalSubscriptionId = null,
        string? actorUserId = null)
    {
        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            SubscriptionTermChangeTypes.RenewedKeepingTerms,
            actorUserId);
        _termHistory.Add(history);

        var now = DateTime.UtcNow;
        Status = SubscriptionStatus.Active;
        StartDate = EndDate > now ? EndDate : now;
        EndDate = newEndDate;
        TrialEndsAt = null;
        AutoRenew = true;
        CurrentEntitlementId = Guid.NewGuid();
        ClearScheduledCancellationFields();
        ClearCancellationProvenance();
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

    public TenantSubscriptionTermHistory RenewApplyingCurrentTerms(
        DateTime newEndDate,
        Guid? newPlanPriceId,
        decimal newAgreedPrice,
        string newCurrency,
        BillingCycle newBillingCycle,
        PlanResourceLimits newLimits,
        string? externalSubscriptionId = null,
        string? actorUserId = null,
        string? newPlanNameSnapshot = null)
    {
        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            SubscriptionTermChangeTypes.RenewedWithCurrentTerms,
            actorUserId);
        _termHistory.Add(history);

        var now = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(newPlanNameSnapshot))
        {
            PlanNameSnapshot = newPlanNameSnapshot.Trim();
        }
        PlanPriceId = newPlanPriceId;
        AgreedPrice = decimal.Round(newAgreedPrice, 2, MidpointRounding.AwayFromZero);
        Currency = PlanPrice.NormalizeCurrency(newCurrency);
        BillingCycle = newBillingCycle;
        ApplyLimits(newLimits);
        TermsCapturedAt = now;

        Status = SubscriptionStatus.Active;
        StartDate = EndDate > now ? EndDate : now;
        EndDate = newEndDate;
        TrialEndsAt = null;
        AutoRenew = true;
        CurrentEntitlementId = Guid.NewGuid();
        ClearScheduledCancellationFields();
        ClearCancellationProvenance();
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
        DateTime? newEndDate = null,
        string? actorUserId = null,
        string? newPlanNameSnapshot = null,
        string changeType = SubscriptionTermChangeTypes.PlanChanged,
        string? reason = null)
    {
        var now = DateTime.UtcNow;
        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            changeType,
            actorUserId,
            periodEndOverride: EndDate > now ? now : EndDate,
            reason: reason);
        _termHistory.Add(history);

        PlanId = newPlanId;
        if (!string.IsNullOrWhiteSpace(newPlanNameSnapshot))
        {
            PlanNameSnapshot = newPlanNameSnapshot.Trim();
        }
        PlanPriceId = newPlanPriceId;
        AgreedPrice = decimal.Round(newAgreedPrice, 2, MidpointRounding.AwayFromZero);
        Currency = PlanPrice.NormalizeCurrency(newCurrency);
        BillingCycle = newBillingCycle;
        ApplyLimits(newLimits);
        TermsCapturedAt = now;

        Status = SubscriptionStatus.Active;
        if (newEndDate.HasValue)
        {
            EndDate = newEndDate.Value;
        }
        TrialEndsAt = null;
        CurrentEntitlementId = Guid.NewGuid();
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
        return history;
    }

    public TenantSubscriptionTermHistory ExtendTrial(
        int additionalDays,
        string reason,
        string? actorUserId = null)
    {
        var now = DateTime.UtcNow;
        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            SubscriptionTermChangeTypes.TrialExtended,
            actorUserId,
            reason: reason);
        _termHistory.Add(history);

        var currentTrialEnd = TrialEndsAt ?? EndDate;
        var baseDate = currentTrialEnd > now ? currentTrialEnd : now;
        var newTrialEnd = baseDate.AddDays(additionalDays);

        TrialEndsAt = newTrialEnd;
        EndDate = newTrialEnd;
        if (CancelAtPeriodEnd)
        {
            ScheduledCancellationEffectiveAt = newTrialEnd;
        }
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
        return history;
    }

    public TenantSubscriptionTermHistory ConvertTrialToActive(
        Guid? newPlanPriceId,
        decimal newAgreedPrice,
        string newCurrency,
        BillingCycle newBillingCycle,
        PlanResourceLimits newLimits,
        DateTime newStartDate,
        DateTime newEndDate,
        string? newPlanNameSnapshot = null,
        string? actorUserId = null,
        bool autoRenew = true,
        string? externalSubscriptionId = null,
        int? newPlanId = null)
    {
        var now = DateTime.UtcNow;
        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            SubscriptionTermChangeTypes.TrialConverted,
            actorUserId,
            periodEndOverride: now);
        _termHistory.Add(history);

        if (newPlanId.HasValue)
        {
            PlanId = newPlanId.Value;
        }
        if (!string.IsNullOrWhiteSpace(newPlanNameSnapshot))
        {
            PlanNameSnapshot = newPlanNameSnapshot.Trim();
        }
        PlanPriceId = newPlanPriceId;
        AgreedPrice = decimal.Round(newAgreedPrice, 2, MidpointRounding.AwayFromZero);
        Currency = PlanPrice.NormalizeCurrency(newCurrency);
        BillingCycle = newBillingCycle;
        ApplyLimits(newLimits);
        TermsCapturedAt = now;

        Status = SubscriptionStatus.Active;
        StartDate = newStartDate;
        EndDate = newEndDate;
        TrialEndsAt = null;
        WasTrial = true;
        AutoRenew = autoRenew;
        CurrentEntitlementId = Guid.NewGuid();
        ClearScheduledCancellationFields();
        ClearCancellationProvenance();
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

    public TenantSubscriptionTermHistory ScheduleCancellation(string reason, string? actorUserId = null)
    {
        var now = DateTime.UtcNow;
        var effectiveAt = GetEffectiveExpirationUtc();

        CancelAtPeriodEnd = true;
        AutoRenew = false;
        ScheduledCancellationRequestedAt = now;
        ScheduledCancellationRequestedByUserId = actorUserId;
        ScheduledCancellationReason = reason.Trim();
        ScheduledCancellationEffectiveAt = effectiveAt;
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");

        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            SubscriptionTermChangeTypes.CancellationScheduled,
            actorUserId,
            reason: reason);
        _termHistory.Add(history);
        return history;
    }

    public TenantSubscriptionTermHistory UndoScheduledCancellation(bool restoreAutoRenew, string? actorUserId = null)
    {
        var now = DateTime.UtcNow;
        ClearScheduledCancellationFields();
        AutoRenew = Status == SubscriptionStatus.Active && restoreAutoRenew;
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");

        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            SubscriptionTermChangeTypes.CancellationUndone,
            actorUserId);
        _termHistory.Add(history);
        return history;
    }

    public TenantSubscriptionTermHistory ExecuteScheduledCancellation(string? actorUserId = null)
    {
        var now = DateTime.UtcNow;
        Status = SubscriptionStatus.Canceled;
        AutoRenew = false;
        CancelAtPeriodEnd = false;
        CanceledAt = ScheduledCancellationEffectiveAt ?? now;
        CancellationReason = ScheduledCancellationReason;
        CancellationSource = SubscriptionCancellationSource.ScheduledPeriodEnd;
        CanceledEntitlementId = CurrentEntitlementId;
        CancellationInvoiceId = null;
        CancellationTriggerPaymentId = null;
        CancellationTriggerDisputeId = null;
        CancellationTriggerRefundId = null;
        LastFinancialTerminationAtUtc = null;
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");

        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            SubscriptionTermChangeTypes.CancellationExecuted,
            actorUserId ?? ScheduledCancellationRequestedByUserId,
            reason: CancellationReason);
        _termHistory.Add(history);
        return history;
    }

    public void Cancel(string? reason = null)
    {
        var now = DateTime.UtcNow;
        Status = SubscriptionStatus.Canceled;
        AutoRenew = false;
        CancelAtPeriodEnd = false;
        CanceledAt = now;
        CancellationReason = reason?.Trim();
        CancellationSource = SubscriptionCancellationSource.ManualAdmin;
        CanceledEntitlementId = CurrentEntitlementId;
        CancellationInvoiceId = null;
        CancellationTriggerPaymentId = null;
        CancellationTriggerDisputeId = null;
        CancellationTriggerRefundId = null;
        LastFinancialTerminationAtUtc = null;
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public TenantSubscriptionTermHistory TerminateByFinancialReversal(
        SubscriptionCancellationSource source,
        Guid invoiceId,
        Guid? triggerPaymentId,
        Guid? triggerDisputeId,
        Guid? triggerRefundId,
        string reason,
        string? actorUserId = null,
        DateTime? utcNow = null)
    {
        if (source is not (SubscriptionCancellationSource.FinancialRefundReversal or SubscriptionCancellationSource.FinancialDisputeReversal))
            throw new ArgumentException("Financial reversal termination requires FinancialRefundReversal or FinancialDisputeReversal source.", nameof(source));
        if (invoiceId == Guid.Empty)
            throw new ArgumentException("InvoiceId is required for financial reversal termination.", nameof(invoiceId));
        if (source == SubscriptionCancellationSource.FinancialDisputeReversal && (!triggerDisputeId.HasValue || triggerDisputeId.Value == Guid.Empty))
            throw new ArgumentException("TriggerDisputeId is required for FinancialDisputeReversal termination.", nameof(triggerDisputeId));
        if (source == SubscriptionCancellationSource.FinancialRefundReversal && (!triggerRefundId.HasValue || triggerRefundId.Value == Guid.Empty))
            throw new ArgumentException("TriggerRefundId is required for FinancialRefundReversal termination.", nameof(triggerRefundId));
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Cancellation reason is required.", nameof(reason));

        var now = utcNow ?? DateTime.UtcNow;
        Status = SubscriptionStatus.Canceled;
        AutoRenew = false;
        CancelAtPeriodEnd = false;
        CanceledAt = now;
        CancellationReason = reason.Trim();
        CancellationSource = source;
        CanceledEntitlementId = CurrentEntitlementId;
        CancellationInvoiceId = invoiceId;
        CancellationTriggerPaymentId = triggerPaymentId;
        CancellationTriggerDisputeId = triggerDisputeId;
        CancellationTriggerRefundId = triggerRefundId;
        LastFinancialTerminationAtUtc = now;
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");

        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            "FinancialReversalTermination",
            actorUserId,
            reason: CancellationReason);
        _termHistory.Add(history);
        return history;
    }

    public TenantSubscriptionTermHistory RestoreIncorrectlyTerminatedEntitlement(
        string reason,
        string actorUserId,
        DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        if (Status != SubscriptionStatus.Canceled)
            throw new InvalidOperationException($"Only Canceled subscriptions can be restored (current: '{Status}').");
        if (CancellationSource is not (SubscriptionCancellationSource.FinancialRefundReversal or SubscriptionCancellationSource.FinancialDisputeReversal))
            throw new InvalidOperationException($"Only subscriptions terminated by financial reversal can be restored (current source: '{CancellationSource}').");
        if (!CanceledEntitlementId.HasValue || CanceledEntitlementId.Value != CurrentEntitlementId || !CancellationInvoiceId.HasValue)
            throw new InvalidOperationException("Subscription lacks matching financial cancellation provenance for restoration.");
        if (EndDate <= now)
            throw new InvalidOperationException("Cannot restore an expired subscription whose period end date has passed.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 5)
            throw new ArgumentException("Restoration reason must be at least 5 characters.", nameof(reason));
        if (string.IsNullOrWhiteSpace(actorUserId))
            throw new ArgumentException("ActorUserId is required.", nameof(actorUserId));

        Status = SubscriptionStatus.Active;
        AutoRenew = false; // Owner policy: do not automatically re-enable AutoRenew on manual restoration.
        ClearScheduledCancellationFields();
        ClearCancellationProvenance();
        CanceledAt = null;
        CancellationReason = null;
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");

        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            "EntitlementRestoredAfterReversalCorrection",
            actorUserId.Trim(),
            reason: reason.Trim());
        _termHistory.Add(history);
        return history;
    }

    private void ClearCancellationProvenance()
    {
        CancellationSource = SubscriptionCancellationSource.Unknown;
        CanceledEntitlementId = null;
        CancellationInvoiceId = null;
        CancellationTriggerPaymentId = null;
        CancellationTriggerDisputeId = null;
        CancellationTriggerRefundId = null;
        LastFinancialTerminationAtUtc = null;
    }

    public void SetAutoRenew(bool autoRenew)
    {
        AutoRenew = autoRenew;
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkPastDue()
    {
        Status = SubscriptionStatus.PastDue;
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public TenantSubscriptionTermHistory ActivateByOverride(string reason, string? actorUserId = null)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Override reason is required.", nameof(reason));

        var now = DateTime.UtcNow;
        Status = SubscriptionStatus.Active;
        if (EndDate <= now)
        {
            EndDate = AddBillingCycle(now, BillingCycle);
        }
        CurrentEntitlementId = Guid.NewGuid();
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");

        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            "AdminActivationOverride",
            actorUserId,
            reason: reason.Trim());
        _termHistory.Add(history);
        return history;
    }

    public TenantSubscriptionTermHistory Expire(string? actorUserId = null)
    {
        var changeType = Status == SubscriptionStatus.Trialing
            ? SubscriptionTermChangeTypes.TrialExpired
            : SubscriptionTermChangeTypes.Expired;

        Status = SubscriptionStatus.Expired;
        AutoRenew = false;
        CancelAtPeriodEnd = false;
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");

        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            changeType,
            actorUserId);
        _termHistory.Add(history);
        return history;
    }

    public DateTime GetEffectiveExpirationUtc() =>
        Status == SubscriptionStatus.Trialing && TrialEndsAt.HasValue
            ? TrialEndsAt.Value
            : EndDate;

    public bool IsActiveOrInTrial(DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        if (Status == SubscriptionStatus.Active && EndDate >= now)
            return true;

        if (Status == SubscriptionStatus.Trialing && TrialEndsAt.HasValue && TrialEndsAt.Value >= now)
            return true;

        return false;
    }

    public bool IsEffectivelyExpired(DateTime? utcNow = null) => !IsActiveOrInTrial(utcNow);

    public bool IsInGracePeriod(DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        return Status == SubscriptionStatus.PastDue
            && GracePeriodEndsAtUtc.HasValue
            && GracePeriodEndsAtUtc.Value > now;
    }

    public void EnterPastDueGracePeriod(DateTime gracePeriodEndsAtUtc)
    {
        if (Status == SubscriptionStatus.Canceled)
            throw new InvalidOperationException("Canceled subscriptions cannot enter grace period.");

        Status = SubscriptionStatus.PastDue;
        GracePeriodEndsAtUtc = gracePeriodEndsAtUtc;
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkRenewalInvoiceIssued(Guid invoiceId, DateTime billedPeriodEndUtc)
    {
        LastRenewalInvoiceId = invoiceId;
        LastRenewalBilledPeriodEndUtc = billedPeriodEndUtc;
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public TenantSubscriptionTermHistory CompletePaidRenewal(string? actorUserId = null, DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        var baseEnd = Status == SubscriptionStatus.PastDue ? EndDate : (EndDate > now ? EndDate : now);
        StartDate = Status == SubscriptionStatus.Trialing ? now : EndDate;
        EndDate = AddBillingCycle(baseEnd, BillingCycle);
        Status = SubscriptionStatus.Active;
        GracePeriodEndsAtUtc = null;
        CurrentEntitlementId = Guid.NewGuid();
        ClearCancellationProvenance();
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");

        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            "PaidRenewal",
            actorUserId,
            reason: "Subscription renewed upon confirmed invoice payment.");
        _termHistory.Add(history);
        return history;
    }

    public TenantSubscriptionTermHistory ApplyPaidUpgrade(
        int targetPlanId,
        Guid? targetPlanPriceId,
        string targetPlanName,
        BillingCycle targetBillingCycle,
        decimal targetAgreedPrice,
        string targetCurrency,
        PlanResourceLimits targetLimits,
        DateTime? utcNow = null,
        string? actorUserId = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        PlanId = targetPlanId;
        PlanPriceId = targetPlanPriceId;
        PlanNameSnapshot = targetPlanName;
        BillingCycle = targetBillingCycle;
        AgreedPrice = BillingMoney.Round(Math.Max(0m, targetAgreedPrice));
        Currency = BillingMoney.NormalizeCurrency(targetCurrency);
        ApplyLimits(targetLimits);

        StartDate = now;
        EndDate = AddBillingCycle(now, targetBillingCycle);
        Status = SubscriptionStatus.Active;
        GracePeriodEndsAtUtc = null;
        CurrentEntitlementId = Guid.NewGuid();
        ClearCancellationProvenance();
        UpdatedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");

        var history = TenantSubscriptionTermHistory.FromSubscription(
            this,
            "PaidPlanUpgrade",
            actorUserId,
            reason: $"Paid upgrade to {targetPlanName} ({targetBillingCycle}).");
        _termHistory.Add(history);
        return history;
    }

    private void ApplyLimits(PlanResourceLimits newLimits)
    {
        MaxBranches = newLimits.MaxBranches;
        MaxStaff = newLimits.MaxStaff;
        MaxStaffPerBranch = newLimits.MaxStaffPerBranch;
        MaxServices = newLimits.MaxServices;
        MaxServicesPerBranch = newLimits.MaxServicesPerBranch;
        MaxCounters = newLimits.MaxCounters;
        MaxCountersPerBranch = newLimits.MaxCountersPerBranch;
        MaxMonthlyTickets = newLimits.MaxMonthlyTickets;
        MaxMonthlyAppointments = newLimits.MaxMonthlyAppointments;
    }

    private void ClearScheduledCancellationFields()
    {
        CancelAtPeriodEnd = false;
        ScheduledCancellationRequestedAt = null;
        ScheduledCancellationRequestedByUserId = null;
        ScheduledCancellationReason = null;
        ScheduledCancellationEffectiveAt = null;
    }
}
