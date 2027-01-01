using MediatR;

namespace Taboor_Application.Features.Roles.Commands.UpdateRolePermissions;

public record UpdateRolePermissionsCommand(
    string RoleId,
    IReadOnlyList<string> Permissions
) : IRequest<IReadOnlyList<string>>;
