namespace Taboor_Application.Features.Roles.Requests;

public record UpdateRoleRequest(
    string Name,
    string? Description
);

public record UpdateRolePermissionsRequest(
    IReadOnlyList<string> Permissions
);
