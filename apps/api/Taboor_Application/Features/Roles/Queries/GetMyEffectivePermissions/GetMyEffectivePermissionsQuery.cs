using MediatR;

namespace Taboor_Application.Features.Roles.Queries.GetMyEffectivePermissions;

public record GetMyEffectivePermissionsQuery : IRequest<IReadOnlyList<string>>;
