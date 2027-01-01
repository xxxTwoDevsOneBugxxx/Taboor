using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.DTOs;

/// <summary>
/// Lightweight DTO for paginated Platform Admin tenant listings.
/// Sensitive fields and counts are projected permission-aware on the backend.
/// </summary>
public record TenantListItemDto(
    Guid Id,
    string Name,
    string Slug,
    string? LogoUrl,
    BusinessCategory Category,
    TenantCreationSource CreationSource,
    string? ContactEmail,
    string? ContactPhone,
    TenantStatus Status,
    bool IsDeleted,
    DateTime? DeletedAt,
    DateTime CreatedAt,
    string? OwnerName,
    int AdditionalOwnersCount,
    string? OwnerEmail,
    string? OwnerPhone,
    int? BranchesCount,
    int? MembersCount,
    int? PlanId,
    string? PlanName,
    decimal? PlanPrice,
    string? Currency,
    BillingCycle? BillingCycle,
    SubscriptionStatus? SubscriptionStatus,
    DateTime? SubscriptionStartDate,
    DateTime? SubscriptionEndDate,
    bool AutoRenew,
    string ConcurrencyStamp,
    string? SubscriptionConcurrencyStamp = null
);

/// <summary>
/// Global administrative summary statistics for non-deleted and deleted tenants.
/// </summary>
public record TenantSummaryDto(
    int TotalCompanies,
    int ActiveCompanies,
    int PendingCompanies,
    int SuspendedCompanies,
    int DeletedCompanies
);
