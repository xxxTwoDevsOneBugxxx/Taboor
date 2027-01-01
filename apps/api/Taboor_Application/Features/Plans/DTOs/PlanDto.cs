using Taboor_Application.Features.History.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Plans.DTOs;

public record PlanPriceInput(
    BillingCycle BillingCycle,
    decimal Amount,
    string Currency = "EGP",
    bool IsActive = true
);

public record PlanLimitsInput(
    int? MaxBranches,
    int? MaxStaff,
    int? MaxStaffPerBranch,
    int? MaxServices,
    int? MaxServicesPerBranch,
    int? MaxCounters,
    int? MaxCountersPerBranch,
    int? MaxMonthlyTickets,
    int? MaxMonthlyAppointments
);

public record PlanPriceDto(
    Guid Id,
    BillingCycle BillingCycle,
    decimal Amount,
    string Currency,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    string ConcurrencyStamp
);

public record PlanLimitsDto(
    int? MaxBranches,
    int? MaxStaff,
    int? MaxStaffPerBranch,
    int? MaxServices,
    int? MaxServicesPerBranch,
    int? MaxCounters,
    int? MaxCountersPerBranch,
    int? MaxMonthlyTickets,
    int? MaxMonthlyAppointments
);

public record PlanDto(
    int Id,
    string Name,
    string? Description,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    string ConcurrencyStamp,
    PlanLimitsDto Limits,
    IReadOnlyList<PlanPriceDto> Prices,
    decimal? MonthlyPrice,
    decimal? YearlyPrice,
    decimal? YearlyMonthlyEquivalent,
    decimal? AnnualSavingsPercent,
    string Currency,
    int? ActiveSubscribersCount = null,
    int? TrialingSubscribersCount = null,
    int? TotalSubscriptionsCount = null
);

public record PlansSummaryDto(
    int TotalPlans,
    int ActivePlans,
    int InactivePlans,
    int? ActiveSubscribers
);

public record PlanDeletionEligibilityDto(
    int PlanId,
    bool CanDelete,
    bool IsActive,
    string? BlockingReasonCode,
    string? BlockingReason,
    int? ActiveSubscribersCount = null,
    int? TotalSubscriptionsCount = null
);

public record PlanSubscriberDto(
    Guid SubscriptionId,
    Guid TenantId,
    string TenantName,
    string TenantSlug,
    TenantStatus TenantStatus,
    SubscriptionStatus Status,
    BillingCycle BillingCycle,
    decimal AgreedPrice,
    string Currency,
    DateTime StartDate,
    DateTime EndDate,
    DateTime? TrialEndsAt,
    DateTime TermsCapturedAt
);

public record PlanActivityDto(
    Guid Id,
    string Action,
    string? ActorUserId,
    string? ActorName,
    string? ActorEmail,
    string? PreviousValuesJson,
    string? NewValuesJson,
    DateTime CreatedAt,
    string? EventKey = null,
    string? ActionKey = null,
    string? EventTitle = null,
    string? ActionLabel = null,
    IReadOnlyList<HistoryChangeItemDto>? Changes = null
);
