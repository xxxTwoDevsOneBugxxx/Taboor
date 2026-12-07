using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Roles.Queries.GetRolePermissions;

public class GetRolePermissionsQueryHandler(
    IApplicationDbContext context,
    IPermissionLocalizer localizer)
    : IRequestHandler<GetRolePermissionsQuery, IReadOnlyList<string>>
{
    public async Task<IReadOnlyList<string>> Handle(GetRolePermissionsQuery request, CancellationToken ct)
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

        return await context.RoleClaims
            .AsNoTracking()
            .Where(rc => rc.RoleId == request.RoleId && rc.ClaimType == Permissions.ClaimType && rc.ClaimValue != null)
            .Select(rc => rc.ClaimValue!)
            .Distinct()
            .OrderBy(p => p)
            .ToListAsync(ct);
    }
}
