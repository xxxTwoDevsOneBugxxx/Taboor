using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.Services.DTOs;

namespace Taboor_Application.Features.Services.Queries.GetServices;

public class GetServicesQueryHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution) : IRequestHandler<GetServicesQuery, IReadOnlyList<ServiceDto>>
{
    public async Task<IReadOnlyList<ServiceDto>> Handle(GetServicesQuery request, CancellationToken ct)
    {
        var tenantCtx = await tenantContext.GetRequiredTenantForReadAsync(ct);
        await featureResolution.EnsureFeatureAccessAsync(FeatureKeys.ServiceManagement, tenantCtx.TenantId, FeatureOperationType.Read, branchId: request.BranchId, ct: ct);

        var query = context.Services
            .AsNoTracking()
            .Where(s => s.TenantId == tenantCtx.TenantId);

        if (request.IsActive.HasValue)
        {
            query = query.Where(s => s.IsActive == request.IsActive.Value);
        }

        if (request.BranchId.HasValue)
        {
            query = query.Where(s => s.BranchServices.Any(bs => bs.BranchId == request.BranchId.Value && bs.IsActive));
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(s =>
                s.Name.ToLower().Contains(term)
                || (s.Description != null && s.Description.ToLower().Contains(term))
                || s.TicketPrefix.ToLower().Contains(term));
        }

        return await query
            .OrderByDescending(s => s.IsActive)
            .ThenBy(s => s.TicketPrefix)
            .ThenBy(s => s.Name)
            .Select(s => new ServiceDto(
                s.Id,
                s.TenantId,
                s.Name,
                s.Description,
                s.TicketPrefix,
                s.EstimatedDurationMinutes,
                s.Price,
                s.IsActive,
                s.CreatedAt,
                s.UpdatedAt,
                s.BranchServices
                    .OrderBy(bs => bs.Branch.Name)
                    .Select(bs => new ServiceBranchAssignmentDto(
                        bs.BranchId,
                        bs.Branch.Name,
                        bs.Branch.IsActive,
                        bs.IsActive))
                    .ToList()))
            .ToListAsync(ct);
    }
}
