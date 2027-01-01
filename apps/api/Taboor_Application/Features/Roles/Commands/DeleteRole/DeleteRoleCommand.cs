using MediatR;

namespace Taboor_Application.Features.Roles.Commands.DeleteRole;

public record DeleteRoleCommand(string RoleId) : IRequest<Unit>;
