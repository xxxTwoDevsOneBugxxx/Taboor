using MediatR;

namespace Taboor_Application.Features.Roles.Commands.DeactivateRole;

public record DeactivateRoleCommand(string RoleId) : IRequest<Unit>;
