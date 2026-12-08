using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.DTOs;

/// <summary>
/// Represents an accessible tenant workspace for the currently authenticated business user,
/// including their role, active subscription plan quotas, and current usage counts.
/// </summary>
public record MyTenantDto(
    Guid Id,
    string Name,
    string Slug,
    string? LogoUrl,
    string ContactEmail,
    string ContactPhone,
    TenantStatus Status,
    TenantRole Role,
    string? JobTitle,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    MyTenantSubscriptionDto? Subscription,
    MyTenantUsageDto Usage
);

/// <summary>
/// Subscription status, billing period, and plan quota limits for the current tenant workspace.
/// </summary>
public record MyTenantSubscriptionDto(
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
    bool IsOperational,
    int? MaxBranches,
    int? MaxServices,
    int? MaxServicesPerBranch,
    string Currency = "EGP",
    int? MaxStaff = null
)
{
    public static MyTenantSubscriptionDto FromEntity(TenantSubscription subscription)
        => new(
            subscription.Id,
            subscription.PlanId,
            subscription.Plan.Name,
            subscription.AgreedPrice,
            subscription.BillingCycle,
            subscription.Status,
            subscription.StartDate,
            subscription.EndDate,
            subscription.TrialEndsAt,
            subscription.AutoRenew,
            subscription.IsActiveOrInTrial(),
            subscription.MaxBranches,
            subscription.MaxServices,
            subscription.MaxServicesPerBranch,
            subscription.Currency,
            subscription.MaxStaff);
}

/// <summary>
/// Live usage counts compared against the tenant's plan quotas.
/// </summary>
public record MyTenantUsageDto(
    int BranchesCount,
    int ServicesCount,
    int MembersCount
);
