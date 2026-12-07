using MediatR;
using Taboor_Application.Features.Roles.DTOs;

namespace Taboor_Application.Features.Roles.Commands.UpdateRole;

public record UpdateRoleCommand(
    string RoleId,
    string Name,
    string? Description
) : IRequest<RoleDetailDto>;
