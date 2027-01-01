using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Roles.Queries.GetPlatformRoleById;

public class GetPlatformRoleByIdQueryHandler(
    IApplicationDbContext context,
    IPermissionLocalizer localizer)
    : IRequestHandler<GetPlatformRoleByIdQuery, RoleDetailDto>
{
    public async Task<RoleDetailDto> Handle(GetPlatformRoleByIdQuery request, CancellationToken ct)
    {
        var role = await context.Roles
            .AsNoTracking()
            .Where(r => r.Id == request.RoleId)
            .Select(r => new
            {
                r.Id,
                Name = r.Name ?? string.Empty,
                r.Description,
                r.IsActive,
                r.IsSystemRole,
                r.CreatedAt,
                r.UpdatedAt
            })
            .FirstOrDefaultAsync(ct);

        if (role == null)
        {
            throw AppException.NotFound(
                localizer.GetMessage("Errors.RoleNotFound"),
                RoleErrorCodes.RoleNotFound);
        }

        var assignedUsersCount = await context.UserRoles
            .AsNoTracking()
            .CountAsync(ur => ur.RoleId == role.Id, ct);

        var permissions = await context.RoleClaims
            .AsNoTracking()
            .Where(rc => rc.RoleId == role.Id && rc.ClaimType == Permissions.ClaimType && rc.ClaimValue != null)
            .Select(rc => rc.ClaimValue!)
            .Distinct()
            .OrderBy(p => p)
            .ToListAsync(ct);

        return new RoleDetailDto(
            role.Id,
            role.Name,
            role.Description,
            role.IsActive,
            role.IsSystemRole,
            assignedUsersCount,
            permissions,
            role.CreatedAt,
            role.UpdatedAt);
    }
}
