using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.Services.DTOs;

namespace Taboor_Application.Features.Services.Queries.GetServiceById;

public class GetServiceByIdQueryHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution) : IRequestHandler<GetServiceByIdQuery, ServiceDto>
{
    public async Task<ServiceDto> Handle(GetServiceByIdQuery request, CancellationToken ct)
    {
        var tenantCtx = await tenantContext.GetRequiredTenantForReadAsync(ct);
        await featureResolution.EnsureFeatureAccessAsync(FeatureKeys.ServiceManagement, tenantCtx.TenantId, FeatureOperationType.Read, ct: ct);

        var service = await context.Services
            .AsNoTracking()
            .Where(s => s.TenantId == tenantCtx.TenantId && s.Id == request.Id)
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
            .FirstOrDefaultAsync(ct);

        if (service is null)
        {
            throw AppException.NotFound("Service not found.");
        }

        return service;
    }
}
