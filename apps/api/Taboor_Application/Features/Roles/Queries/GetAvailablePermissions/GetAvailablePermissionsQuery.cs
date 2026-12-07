using MediatR;
using Taboor_Application.Features.Roles.DTOs;

namespace Taboor_Application.Features.Roles.Queries.GetAvailablePermissions;

public record GetAvailablePermissionsQuery : IRequest<IReadOnlyList<PermissionItemDto>>;

public record GetGroupedPermissionsQuery : IRequest<IReadOnlyList<PermissionGroupDto>>;
