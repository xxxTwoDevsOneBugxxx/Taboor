using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.DTOs;

/// <summary>
/// Privacy-safe detailed DTO representing a tenant for Platform Admin inspection.
/// Internal branch schedules, service prices, and operational records are intentionally excluded.
/// </summary>
public record TenantDetailDto(
    Guid Id,
    string Name,
    string Slug,
    string? LogoUrl,
    BusinessCategory Category,
    string? Description,
    string? HeadquartersAddress,
    string? WebsiteUrl,
    string CountryCode,
    string DefaultLanguage,
    string TimeZone,
    string Currency,
    TenantCreationSource CreationSource,
    string? ContactEmail,
    string? ContactPhone,
    TenantStatus Status,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    DateTime? SuspendedAt,
    string? SuspensionReason,
    bool IsDeleted,
    DateTime? DeletedAt,
    string? DeletionReason,
    string ConcurrencyStamp,
    TenantSubscriptionDto? CurrentSubscription,
    IReadOnlyList<TenantSubscriptionDto> Subscriptions,
    IReadOnlyList<TenantMemberDto> Members,
    TenantUsageDto? Usage
);

/// <summary>
/// DTO representing a tenant subscription contract and its full 9-limit commercial snapshot.
/// </summary>
public record TenantSubscriptionDto(
    Guid Id,
    int PlanId,
    string PlanName,
    decimal Price,
    BillingCycle BillingCycle,
    SubscriptionStatus Status,
    DateTime StartDate,
    DateTime EndDate,
    DateTime? TrialEndsAt,
    bool AutoRenew,
    string? ExternalSubscriptionId,
    DateTime? CanceledAt,
    string? CancellationReason,
    int? MaxBranches,
    int? MaxServices = null,
    int? MaxServicesPerBranch = null,
    string Currency = "EGP",
    Guid? PlanPriceId = null,
    int? MaxStaff = null,
    int? MaxStaffPerBranch = null,
    int? MaxCounters = null,
    int? MaxCountersPerBranch = null,
    int? MaxMonthlyTickets = null,
    int? MaxMonthlyAppointments = null,
    bool CancelAtPeriodEnd = false,
    DateTime? ScheduledCancellationEffectiveAt = null,
    string? ScheduledCancellationReason = null,
    bool WasTrial = false,
    string? ConcurrencyStamp = null
);

/// <summary>
/// DTO representing an organizational member attached to a tenant.
/// </summary>
public record TenantMemberDto(
    Guid Id,
    string UserId,
    string FullName,
    string? Email,
    string? PhoneNumber,
    TenantRole Role,
    string? JobTitle,
    bool IsActive,
    bool HasPendingInvitation,
    DateTime JoinedAt
);

/// <summary>
/// Aggregate resource usage summary across all 9 plan limits without exposing internal tenant operational records.
/// </summary>
public record TenantUsageDto(
    IReadOnlyList<TenantQuotaMetricDto> Metrics
);

public record TenantQuotaMetricDto(
    string Key,
    int? Used,
    int? Limit,
    int? Remaining,
    bool IsUnlimited,
    bool IsSupported,
    string Status
);
