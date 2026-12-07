using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Roles.Queries.GetRoleAssignedUsers;

public class GetRoleAssignedUsersQueryHandler(
    IApplicationDbContext context,
    IPermissionLocalizer localizer)
    : IRequestHandler<GetRoleAssignedUsersQuery, PagedResult<RoleAssignedUserDto>>
{
    public async Task<PagedResult<RoleAssignedUserDto>> Handle(GetRoleAssignedUsersQuery request, CancellationToken ct)
    {
        var roleExists = await context.Roles
            .AsNoTracking()
            .AnyAsync(r => r.Id == request.RoleId, ct);

        if (!roleExists)
        {
            throw AppException.NotFound(
                localizer.GetMessage("Errors.RoleNotFound"),
                RoleErrorCodes.RoleNotFound);
        }

        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query =
            from ur in context.UserRoles.AsNoTracking()
            join u in context.ApplicationUsers.AsNoTracking() on ur.UserId equals u.Id
            where ur.RoleId == request.RoleId
            select u;

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(u =>
                u.FullName.ToLower().Contains(term) ||
                (u.Email != null && u.Email.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Email)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new RoleAssignedUserDto(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                u.IsBlocked,
                u.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<RoleAssignedUserDto>(items, pageNumber, pageSize, totalCount);
    }
}
