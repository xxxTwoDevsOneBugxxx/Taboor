using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Roles.DTOs;

namespace Taboor_Application.Features.Roles.Queries.GetRolesSummary;

public record GetRolesSummaryQuery : IRequest<RolesSummaryDto>;

public class GetRolesSummaryQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetRolesSummaryQuery, RolesSummaryDto>
{
    public async Task<RolesSummaryDto> Handle(
        GetRolesSummaryQuery request,
        CancellationToken ct)
    {
        var roles = context.Roles.AsNoTracking();

        var totalRoles = await roles.CountAsync(ct);
        var activeRoles = await roles.CountAsync(r => r.IsActive, ct);
        var inactiveRoles = await roles.CountAsync(r => !r.IsActive, ct);
        var systemRoles = await roles.CountAsync(r => r.IsSystemRole, ct);

        return new RolesSummaryDto(
            TotalRoles: totalRoles,
            ActiveRoles: activeRoles,
            InactiveRoles: inactiveRoles,
            SystemRoles: systemRoles);
    }
}
