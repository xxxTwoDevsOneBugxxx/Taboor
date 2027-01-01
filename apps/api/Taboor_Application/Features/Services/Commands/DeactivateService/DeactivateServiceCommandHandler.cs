using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.Services.DTOs;

namespace Taboor_Application.Features.Services.Commands.DeactivateService;

public class DeactivateServiceCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution) : IRequestHandler<DeactivateServiceCommand, ServiceDto>
{
    public async Task<ServiceDto> Handle(DeactivateServiceCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(
            ServiceSliceHelper.ServiceManagerRoles,
            ct);
        await featureResolution.EnsureFeatureAccessAsync(FeatureKeys.ServiceManagement, ctx.TenantId, FeatureOperationType.ManageExisting, ct: ct);

        var service = await context.Services
            .Include(s => s.BranchServices)
                .ThenInclude(bs => bs.Branch)
            .FirstOrDefaultAsync(s => s.TenantId == ctx.TenantId && s.Id == request.Id, ct);

        if (service is null)
        {
            throw AppException.NotFound("Service not found.");
        }

        if (service.IsActive)
        {
            service.Deactivate();
            await context.SaveChangesAsync(ct);
        }

        return ServiceSliceHelper.ToDto(service);
    }
}
