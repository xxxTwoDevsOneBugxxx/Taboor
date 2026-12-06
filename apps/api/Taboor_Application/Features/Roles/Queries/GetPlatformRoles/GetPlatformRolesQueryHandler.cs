using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Roles.DTOs;

namespace Taboor_Application.Features.Roles.Queries.GetPlatformRoles;

public class GetPlatformRolesQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetPlatformRolesQuery, PagedResult<RoleListItemDto>>
{
    public async Task<PagedResult<RoleListItemDto>> Handle(GetPlatformRolesQuery request, CancellationToken ct)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = context.Roles.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(r =>
                (r.Name != null && r.Name.ToLower().Contains(term)) ||
                (r.Description != null && r.Description.ToLower().Contains(term)));
        }

        if (request.IsActive.HasValue)
        {
            query = query.Where(r => r.IsActive == request.IsActive.Value);
        }

        if (request.IsSystemRole.HasValue)
        {
            query = query.Where(r => r.IsSystemRole == request.IsSystemRole.Value);
        }

        var totalCount = await query.CountAsync(ct);

        var projected = query.Select(r => new
        {
            r.Id,
            Name = r.Name ?? string.Empty,
            r.Description,
            r.IsActive,
            r.IsSystemRole,
            AssignedUsersCount = context.UserRoles.Count(ur => ur.RoleId == r.Id),
            PermissionsCount = context.RoleClaims.Count(rc => rc.RoleId == r.Id && rc.ClaimType == Permissions.ClaimType),
            r.CreatedAt,
            r.UpdatedAt
        });

        projected = (request.SortBy?.Trim().ToLowerInvariant()) switch
        {
            "name" => request.SortDescending
                ? projected.OrderByDescending(r => r.Name)
                : projected.OrderBy(r => r.Name),
            "isactive" => request.SortDescending
                ? projected.OrderByDescending(r => r.IsActive).ThenBy(r => r.Name)
                : projected.OrderBy(r => r.IsActive).ThenBy(r => r.Name),
            "assigneduserscount" => request.SortDescending
                ? projected.OrderByDescending(r => r.AssignedUsersCount).ThenBy(r => r.Name)
                : projected.OrderBy(r => r.AssignedUsersCount).ThenBy(r => r.Name),
            "permissionscount" => request.SortDescending
                ? projected.OrderByDescending(r => r.PermissionsCount).ThenBy(r => r.Name)
                : projected.OrderBy(r => r.PermissionsCount).ThenBy(r => r.Name),
            "createdat" => request.SortDescending
                ? projected.OrderByDescending(r => r.CreatedAt)
                : projected.OrderBy(r => r.CreatedAt),
            _ => request.SortDescending
                ? projected.OrderByDescending(r => r.IsSystemRole).ThenByDescending(r => r.Name)
                : projected.OrderByDescending(r => r.IsSystemRole).ThenBy(r => r.Name)
        };

        var rows = await projected
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows
            .Select(r => new RoleListItemDto(
                r.Id,
                r.Name,
                r.Description,
                r.IsActive,
                r.IsSystemRole,
                r.AssignedUsersCount,
                r.PermissionsCount,
                r.CreatedAt,
                r.UpdatedAt))
            .ToList();

        return new PagedResult<RoleListItemDto>(items, pageNumber, pageSize, totalCount);
    }
}
