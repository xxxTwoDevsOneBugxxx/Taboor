namespace Taboor_Domain.Entities;

/// <summary>
/// Preserves superseded commercial terms for a TenantSubscription whenever
/// a plan change or ApplyCurrentPlanTerms renewal replaces the previous contract snapshot.
/// </summary>
public class TenantSubscriptionTermHistory
{
    public Guid Id { get; private set; }

    public Guid TenantSubscriptionId { get; private set; }

    public TenantSubscription TenantSubscription { get; private set; } = null!;

    public Guid TenantId { get; private set; }

    public int PlanId { get; private set; }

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

    private TenantSubscriptionTermHistory() { }

    public static TenantSubscriptionTermHistory FromSubscription(
        TenantSubscription subscription,
        string changeType,
        string? actorUserId)
    {
        return new TenantSubscriptionTermHistory
        {
            Id = Guid.NewGuid(),
            TenantSubscriptionId = subscription.Id,
            TenantId = subscription.TenantId,
            PlanId = subscription.PlanId,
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
            PeriodEndDate = subscription.EndDate,
            TermsCapturedAt = subscription.TermsCapturedAt,
            SupersededAt = DateTime.UtcNow,
            ChangeType = changeType,
            ActorUserId = actorUserId
        };
    }
}
