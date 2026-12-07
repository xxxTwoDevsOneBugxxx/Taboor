using MediatR;

namespace Taboor_Application.Features.Roles.Queries.GetRolePermissions;

public record GetRolePermissionsQuery(string RoleId) : IRequest<IReadOnlyList<string>>;
