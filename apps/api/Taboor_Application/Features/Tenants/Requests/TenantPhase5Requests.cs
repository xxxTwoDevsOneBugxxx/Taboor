using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Requests;

public record SoftDeleteTenantRequest(string? Reason = null);

public record PermanentDeleteTenantRequest(string ConfirmationText);

public record AddOrInviteTenantMemberRequest(
    TenantRole Role,
    string? JobTitle = null,
    string? ExistingUserId = null,
    string? FullName = null,
    string? Email = null,
    string? PhoneNumber = null
);

public record UpdateTenantMemberRequest(
    TenantRole Role,
    string? JobTitle = null
);

public record TransferTenantOwnershipRequest(
    string TargetUserId,
    string? PreviousOwnerUserId = null,
    TenantRole? DemotePreviousOwnerToRole = TenantRole.Admin
);

public record AssignTenantSubscriptionRequest(
    int PlanId,
    bool IsTrial = true,
    int? TrialDays = 14,
    BillingCycle? BillingCycle = null,
    Guid? PlanPriceId = null
);
