using MediatR;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Roles.DTOs;

namespace Taboor_Application.Features.Roles.Queries.GetPlatformRoles;

public record GetPlatformRolesQuery(
    int PageNumber = 1,
    int PageSize = 10,
    string? Search = null,
    bool? IsActive = null,
    bool? IsSystemRole = null,
    string? SortBy = null,
    bool SortDescending = false
) : IRequest<PagedResult<RoleListItemDto>>;
