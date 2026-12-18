namespace Taboor_Domain.Entities;

public static class SubscriptionTermChangeTypes
{
    public const string SubscriptionCreated = "SubscriptionCreated";
    public const string TrialCreated = "TrialCreated";
    public const string TrialExtended = "TrialExtended";
    public const string TrialConverted = "TrialConverted";
    public const string RenewedKeepingTerms = "RenewedKeepingTerms";
    public const string RenewedWithCurrentTerms = "RenewedWithCurrentTerms";
    public const string PlanUpgraded = "PlanUpgraded";
    public const string PlanDowngraded = "PlanDowngraded";
    public const string PlanChanged = "PlanChanged";
    public const string CancellationScheduled = "CancellationScheduled";
    public const string CancellationUndone = "CancellationUndone";
    public const string CancellationExecuted = "CancellationExecuted";
    public const string Expired = "Expired";
    public const string TrialExpired = "TrialExpired";
}

/// <summary>
/// Preserves immutable historical subscription periods and commercial terms transitions
/// for a TenantSubscription.
/// </summary>
public class TenantSubscriptionTermHistory
{
    public Guid Id { get; private set; }

    public Guid TenantSubscriptionId { get; private set; }

    public Guid? EntitlementId { get; private set; }

    public TenantSubscription TenantSubscription { get; private set; } = null!;

    public Guid TenantId { get; private set; }

    public int PlanId { get; private set; }

    public string? PlanNameSnapshot { get; private set; }

    public Guid? PlanPriceId { get; private set; }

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

    public DateTime PeriodStartDate { get; private set; }

    public DateTime PeriodEndDate { get; private set; }

    public DateTime TermsCapturedAt { get; private set; }

    public DateTime SupersededAt { get; private set; }

    public string ChangeType { get; private set; } = null!;

    public string? ActorUserId { get; private set; }

    public string? Reason { get; private set; }

    private TenantSubscriptionTermHistory() { }

    public static TenantSubscriptionTermHistory FromSubscription(
        TenantSubscription subscription,
        string changeType,
        string? actorUserId,
        DateTime? periodEndOverride = null,
        string? reason = null)
    {
        return new TenantSubscriptionTermHistory
        {
            Id = Guid.NewGuid(),
            TenantSubscriptionId = subscription.Id,
            EntitlementId = subscription.CurrentEntitlementId,
            TenantId = subscription.TenantId,
            PlanId = subscription.PlanId,
            PlanNameSnapshot = string.IsNullOrWhiteSpace(subscription.PlanNameSnapshot)
                ? null
                : subscription.PlanNameSnapshot,
            PlanPriceId = subscription.PlanPriceId,
            AgreedPrice = subscription.AgreedPrice,
            Currency = subscription.Currency,
            BillingCycle = subscription.BillingCycle,
            MaxBranches = subscription.MaxBranches,
            MaxStaff = subscription.MaxStaff,
            MaxStaffPerBranch = subscription.MaxStaffPerBranch,
            MaxServices = subscription.MaxServices,
            MaxServicesPerBranch = subscription.MaxServicesPerBranch,
            MaxCounters = subscription.MaxCounters,
            MaxCountersPerBranch = subscription.MaxCountersPerBranch,
            MaxMonthlyTickets = subscription.MaxMonthlyTickets,
            MaxMonthlyAppointments = subscription.MaxMonthlyAppointments,
            PeriodStartDate = subscription.StartDate,
            PeriodEndDate = periodEndOverride ?? subscription.EndDate,
            TermsCapturedAt = subscription.TermsCapturedAt,
            SupersededAt = DateTime.UtcNow,
            ChangeType = changeType,
            ActorUserId = actorUserId,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()
        };
    }
}
