using Taboor_Application.Features.History.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.DTOs;

public enum UserAccountStatus
{
    Active = 1,
    Invited = 2,
    InvitationExpired = 3,
    InvitationCancelled = 4,
    Blocked = 5,
    Deleted = 6
}

public record UserRoleSummaryDto(
    string Id,
    string Name,
    bool IsActive,
    bool IsSystemRole
);

public record UserMembershipSummaryDto(
    Guid MembershipId,
    Guid TenantId,
    string TenantName,
    string TenantSlug,
    TenantRole Role,
    string? JobTitle,
    bool IsActive,
    DateTime JoinedAt
);

public record UserInvitationSummaryDto(
    Guid Id,
    string InvitedEmail,
    InvitationStatus Status,
    bool IsExpired,
    DateTime ExpiresAt,
    DateTime CreatedAt,
    DateTime? SentAt,
    DateTime? AcceptedAt,
    DateTime? CancelledAt,
    string? InvitedByUserId,
    string? InvitedByName,
    bool DeliveryFailed,
    string? DeliveryError
);

public record UserSessionDto(
    Guid SessionId,
    string? ClientType,
    string? DeviceName,
    string? OperatingSystem,
    string? Browser,
    string? IpAddress,
    DateTime CreatedAt,
    DateTime LastActiveAt,
    DateTime ExpiresAt
);

public record UserAuditLogDto(
    Guid Id,
    string? ActorUserId,
    string? ActorEmailSnapshot,
    string? ActorNameSnapshot,
    string Action,
    string EntityType,
    string EntityId,
    string? PreviousValuesJson,
    string? NewValuesJson,
    string? MetadataJson,
    string? IpAddress,
    string Outcome,
    DateTime CreatedAt,
    string? EventKey = null,
    string? ActionKey = null,
    string? EventTitle = null,
    string? ActionLabel = null,
    IReadOnlyList<HistoryChangeItemDto>? Changes = null
);

public record UserListItemDto(
    string Id,
    string FullName,
    string Email,
    string? PhoneNumber,
    UserAccountStatus Status,
    bool EmailConfirmed,
    bool IsActivated,
    bool IsBlocked,
    DateTime? BlockedUntil,
    bool IsDeleted,
    DateTime? DeletedAt,
    string? DeletedByUserId,
    string? DeletedByName,
    IReadOnlyList<UserRoleSummaryDto> Roles,
    int MembershipsCount,
    DateTime? LastLoginAt,
    DateTime CreatedAt
);

public record UserDetailDto(
    string Id,
    string FullName,
    string Email,
    string? PendingEmail,
    string? PhoneNumber,
    string? MaskedNationalId,
    string? PreferredLanguage,
    UserAccountStatus Status,
    bool EmailConfirmed,
    bool HasPassword,
    bool IsActivated,
    bool IsBlocked,
    DateTime? BlockedAt,
    DateTime? BlockedUntil,
    string? BlockedByUserId,
    string? BlockReason,
    bool IsLockedOut,
    DateTimeOffset? LockoutEnd,
    int AccessFailedCount,
    bool IsDeleted,
    DateTime? DeletedAt,
    string? DeletedByUserId,
    DateTime? LastLoginAt,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    IReadOnlyList<UserRoleSummaryDto> Roles,
    IReadOnlyList<string> EffectivePermissions,
    IReadOnlyList<UserMembershipSummaryDto> Memberships,
    UserInvitationSummaryDto? LatestInvitation
);

public record CreateUserResultDto(
    UserDetailDto User,
    bool EmailDelivered,
    string? DeliveryError
);

public record InvitationValidationDto(
    bool IsValid,
    string? Reason,
    string? Email,
    string? FullName,
    DateTime? ExpiresAt
);

public record TenantLookupDto(
    Guid Id,
    string Name,
    string Slug,
    TenantStatus Status
);

public record BlockingDependencyDto(
    string Code,
    string MessageEn,
    string MessageAr,
    string? ResourceName = null
);

public record RemovableMembershipDisclosureDto(
    Guid MembershipId,
    Guid TenantId,
    string TenantName,
    TenantRole Role,
    bool IsActive
);

public record PermanentDeleteEligibilityDto(
    bool CanPermanentlyDelete,
    IReadOnlyList<BlockingDependencyDto> BlockingReasons,
    IReadOnlyList<RemovableMembershipDisclosureDto> RemovableMemberships,
    int RolesCount,
    int SessionsCount,
    int InvitationsCount,
    int PendingEmailChangesCount
);

public record UsersSummaryDto(
    int TotalUsers,
    int ActiveUsers,
    int PendingInvitations,
    int BlockedUsers
);
