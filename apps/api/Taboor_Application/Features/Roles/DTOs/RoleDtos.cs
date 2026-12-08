namespace Taboor_Application.Features.Roles.DTOs;

public record RoleListItemDto(
    string Id,
    string Name,
    string? Description,
    bool IsActive,
    bool IsSystemRole,
    int AssignedUsersCount,
    int PermissionsCount,
    DateTime CreatedAt,
    DateTime? UpdatedAt
);

public record RoleDetailDto(
    string Id,
    string Name,
    string? Description,
    bool IsActive,
    bool IsSystemRole,
    int AssignedUsersCount,
    IReadOnlyList<string> Permissions,
    DateTime CreatedAt,
    DateTime? UpdatedAt
);

public record RoleAssignedUserDto(
    string Id,
    string FullName,
    string Email,
    bool IsBlocked,
    DateTime CreatedAt
);

public record PermissionItemDto(
    string Key,
    string Group,
    string GroupName,
    string DisplayName,
    string? Description
);

public record PermissionGroupDto(
    string Group,
    string GroupName,
    IReadOnlyList<PermissionItemDto> Permissions
);

public record RolesSummaryDto(
    int TotalRoles,
    int ActiveRoles,
    int InactiveRoles,
    int SystemRoles
);
