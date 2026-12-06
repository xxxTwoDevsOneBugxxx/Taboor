using MediatR;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Roles.DTOs;

namespace Taboor_Application.Features.Roles.Queries.GetRoleAssignedUsers;

public record GetRoleAssignedUsersQuery(
    string RoleId,
    int PageNumber = 1,
    int PageSize = 20,
    string? Search = null
) : IRequest<PagedResult<RoleAssignedUserDto>>;
