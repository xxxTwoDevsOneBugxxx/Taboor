using System.Globalization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Branches.DTOs;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;

namespace Taboor_Application.Features.Branches.Queries.GetBranches;

public class GetBranchesQueryHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution) : IRequestHandler<GetBranchesQuery, IReadOnlyList<BranchDto>>
{
    public async Task<IReadOnlyList<BranchDto>> Handle(GetBranchesQuery request, CancellationToken ct)
    {
        var tenantCtx = await tenantContext.GetRequiredTenantForReadAsync(ct);
        await featureResolution.EnsureFeatureAccessAsync(FeatureKeys.BranchManagement, tenantCtx.TenantId, FeatureOperationType.Read, ct: ct);

        var query = context.Branches
            .AsNoTracking()
            .Where(b => b.TenantId == tenantCtx.TenantId);

        if (request.IsActive.HasValue)
        {
            query = query.Where(b => b.IsActive == request.IsActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(b =>
                b.Name.ToLower().Contains(term)
                || b.Address.ToLower().Contains(term)
                || (b.City != null && b.City.ToLower().Contains(term)));
        }

        var rows = await query
            .OrderByDescending(b => b.IsActive)
            .ThenBy(b => b.Name)
            .Select(b => new
            {
                b.Id,
                b.TenantId,
                b.Name,
                b.Address,
                b.City,
                b.Phone,
                b.Latitude,
                b.Longitude,
                b.GoogleMapsUrl,
                b.IsActive,
                b.CreatedAt,
                b.UpdatedAt,
                ActiveServicesCount = b.BranchServices.Count(bs => bs.IsActive && bs.Service.IsActive),
                WorkingHours = b.WorkingHours
                    .OrderBy(h => h.DayOfWeek)
                    .Select(h => new
                    {
                        h.DayOfWeek,
                        h.IsOpen,
                        h.OpenTime,
                        h.CloseTime
                    })
                    .ToList()
            })
            .ToListAsync(ct);

        return rows
            .Select(b => new BranchDto(
                b.Id,
                b.TenantId,
                b.Name,
                b.Address,
                b.City,
                b.Phone,
                b.Latitude,
                b.Longitude,
                b.GoogleMapsUrl,
                b.IsActive,
                b.CreatedAt,
                b.UpdatedAt,
                b.WorkingHours
                    .Select(h => new BranchWorkingHourDto(
                        h.DayOfWeek,
                        h.IsOpen,
                        h.OpenTime.HasValue ? h.OpenTime.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : null,
                        h.CloseTime.HasValue ? h.CloseTime.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : null))
                    .ToList(),
                b.ActiveServicesCount))
            .ToList();
    }
}
