using MediatR;
using Taboor_Application.Features.Roles.DTOs;

namespace Taboor_Application.Features.Roles.Queries.GetPlatformRoleById;

public record GetPlatformRoleByIdQuery(string RoleId) : IRequest<RoleDetailDto>;
