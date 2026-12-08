using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Requests;

public record CreatePlatformUserRequest(
    string FullName,
    string Email,
    string? PhoneNumber,
    string? NationalId,
    string? PreferredLanguage,
    IReadOnlyList<string>? RoleIds
);

public record UpdatePlatformUserRequest(
    string FullName,
    string? PhoneNumber,
    string? NationalId,
    string? PreferredLanguage,
    IReadOnlyList<string>? RoleIds
);

public record UpdateUserRolesRequest(
    IReadOnlyList<string> RoleIds
);

public record RequestUserEmailChangeRequest(
    string NewEmail
);

public record BlockUserRequest(
    string Reason,
    DateTime? BlockedUntil
);

public record PermanentDeleteUserRequest(
    string ConfirmEmail
);

public record AddUserMembershipRequest(
    Guid TenantId,
    TenantRole Role,
    string? JobTitle
);

public record UpdateUserMembershipRequest(
    TenantRole Role,
    string? JobTitle
);

public record AcceptInvitationRequest(
    string Token,
    string NewPassword
);

public record VerifyEmailChangeRequest(
    string Token
);
