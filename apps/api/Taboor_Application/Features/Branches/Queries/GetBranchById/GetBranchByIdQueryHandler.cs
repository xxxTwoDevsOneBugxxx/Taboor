using System.Globalization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Branches.DTOs;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;

namespace Taboor_Application.Features.Branches.Queries.GetBranchById;

public class GetBranchByIdQueryHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution) : IRequestHandler<GetBranchByIdQuery, BranchDto>
{
    public async Task<BranchDto> Handle(GetBranchByIdQuery request, CancellationToken ct)
    {
        var tenantCtx = await tenantContext.GetRequiredTenantForReadAsync(ct);
        await featureResolution.EnsureFeatureAccessAsync(FeatureKeys.BranchManagement, tenantCtx.TenantId, FeatureOperationType.Read, ct: ct);

        var branch = await context.Branches
            .AsNoTracking()
            .Where(b => b.TenantId == tenantCtx.TenantId && b.Id == request.Id)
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
            .FirstOrDefaultAsync(ct);

        if (branch is null)
        {
            throw AppException.NotFound("Branch not found.");
        }

        return new BranchDto(
            branch.Id,
            branch.TenantId,
            branch.Name,
            branch.Address,
            branch.City,
            branch.Phone,
            branch.Latitude,
            branch.Longitude,
            branch.GoogleMapsUrl,
            branch.IsActive,
            branch.CreatedAt,
            branch.UpdatedAt,
            branch.WorkingHours
                .Select(h => new BranchWorkingHourDto(
                    h.DayOfWeek,
                    h.IsOpen,
                    h.OpenTime.HasValue ? h.OpenTime.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : null,
                    h.CloseTime.HasValue ? h.CloseTime.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : null))
                .ToList(),
            branch.ActiveServicesCount);
    }
}
