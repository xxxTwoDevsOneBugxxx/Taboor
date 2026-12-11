using Taboor_Application.Features.Plans.DTOs;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Subscriptions.DTOs;

public record PlatformSubscriptionListItemDto(
    Guid Id,
    Guid TenantId,
    string TenantName,
    string TenantSlug,
    string? TenantLogoUrl,
    TenantStatus TenantStatus,
    bool TenantIsDeleted,
    int PlanId,
    string PlanName,
    bool PlanIsActive,
    Guid? PlanPriceId,
    decimal AgreedPrice,
    string Currency,
    BillingCycle BillingCycle,
    SubscriptionStatus Status,
    DateTime StartDate,
    DateTime EndDate,
    DateTime? TrialEndsAt,
    bool WasTrial,
    bool AutoRenew,
    bool CancelAtPeriodEnd,
    DateTime? ScheduledCancellationEffectiveAt,
    DateTime? CanceledAt,
    string? CancellationReason,
    bool IsEffectivelyExpired,
    SubscriptionAccessMode EffectiveAccessMode,
    string ConcurrencyStamp,
    DateTime CreatedAt,
    DateTime? UpdatedAt
);

public record PlatformSubscriptionsSummaryDto(
    int TotalSubscriptions,
    int ActiveCount,
    int TrialingCount,
    int ExpiringSoonCount,
    int ExpiredCount,
    int CanceledCount,
    int PastDueCount
);

public record SubscriptionTermHistoryDto(
    Guid Id,
    Guid TenantSubscriptionId,
    int PlanId,
    string PlanName,
    Guid? PlanPriceId,
    decimal AgreedPrice,
    string Currency,
    BillingCycle BillingCycle,
    int? MaxBranches,
    int? MaxStaff,
    int? MaxStaffPerBranch,
    int? MaxServices,
    int? MaxServicesPerBranch,
    int? MaxCounters,
    int? MaxCountersPerBranch,
    int? MaxMonthlyTickets,
    int? MaxMonthlyAppointments,
    DateTime PeriodStartDate,
    DateTime PeriodEndDate,
    DateTime TermsCapturedAt,
    DateTime SupersededAt,
    string ChangeType,
    string? ActorUserId,
    string? Reason,
    IReadOnlyList<string>? EntitledFeatureKeys = null
);

public record PlatformSubscriptionDetailDto(
    Guid Id,
    Guid TenantId,
    string TenantName,
    string TenantSlug,
    string? TenantLogoUrl,
    TenantStatus TenantStatus,
    bool TenantIsDeleted,
    int PlanId,
    string PlanName,
    bool PlanIsActive,
    Guid? PlanPriceId,
    decimal AgreedPrice,
    string Currency,
    BillingCycle BillingCycle,
    SubscriptionStatus Status,
    DateTime StartDate,
    DateTime EndDate,
    DateTime? TrialEndsAt,
    bool WasTrial,
    bool AutoRenew,
    bool CancelAtPeriodEnd,
    DateTime? ScheduledCancellationRequestedAt,
    string? ScheduledCancellationRequestedByUserId,
    string? ScheduledCancellationReason,
    DateTime? ScheduledCancellationEffectiveAt,
    DateTime? CanceledAt,
    string? CancellationReason,
    string? ExternalSubscriptionId,
    DateTime TermsCapturedAt,
    DateTime? NextRenewalEligibleAt,
    bool IsEffectivelyExpired,
    SubscriptionAccessMode EffectiveAccessMode,
    string ConcurrencyStamp,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    PlanLimitsDto Limits,
    TenantUsageDto? Usage,
    IReadOnlyList<SubscriptionTermHistoryDto>? TermHistory,
    bool CanRenew,
    bool CanChangePlan,
    bool CanExtendTrial,
    bool CanConvertTrial,
    bool CanScheduleCancellation,
    bool CanUndoCancellation,
    IReadOnlyList<string>? EntitledFeatureKeys = null
);

public record QuotaViolationDto(
    string ResourceKey,
    Guid? BranchId,
    string? BranchName,
    int CurrentUsage,
    int TargetLimit,
    int ExcessUsage
);

public record PlanChangeEligibilityDto(
    bool IsEligible,
    string Direction,
    int CurrentPlanId,
    string CurrentPlanName,
    int TargetPlanId,
    string TargetPlanName,
    Guid TargetPlanPriceId,
    decimal TargetPrice,
    string TargetCurrency,
    BillingCycle TargetBillingCycle,
    DateTime EffectiveAt,
    DateTime CurrentEndDate,
    IReadOnlyList<QuotaViolationDto> Violations,
    IReadOnlyList<string> UnavailableResources,
    IReadOnlyList<string>? AddedFeatureKeys = null,
    IReadOnlyList<string>? RemovedFeatureKeys = null
);

public record SubscriptionPlanOptionDto(
    int Id,
    string Name,
    bool IsActive
);

public record SubscriptionFilterMetadataDto(
    IReadOnlyList<SubscriptionPlanOptionDto> Plans
);
