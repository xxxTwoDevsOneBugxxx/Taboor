using MediatR;
using Taboor_Application.Features.Roles.DTOs;

namespace Taboor_Application.Features.Roles.Commands.CreateRole;

public record CreateRoleCommand(
    string Name,
    string? Description,
    IReadOnlyList<string>? Permissions = null
) : IRequest<RoleDetailDto>;
