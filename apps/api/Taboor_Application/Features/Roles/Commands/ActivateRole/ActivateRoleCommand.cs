using MediatR;

namespace Taboor_Application.Features.Roles.Commands.ActivateRole;

public record ActivateRoleCommand(string RoleId) : IRequest<Unit>;
