using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Services.Commands.DeleteService;

public class DeleteServiceCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution) : IRequestHandler<DeleteServiceCommand>
{
    public async Task Handle(DeleteServiceCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(TenantRole.Owner, ct);
        await featureResolution.EnsureFeatureAccessAsync(FeatureKeys.ServiceManagement, ctx.TenantId, FeatureOperationType.ManageExisting, ct: ct);

        var service = await context.Services
            .FirstOrDefaultAsync(s => s.TenantId == ctx.TenantId && s.Id == request.Id, ct);

        if (service is null)
        {
            throw AppException.NotFound("Service not found.");
        }

        if (service.IsActive)
        {
            throw AppException.Conflict(
                "Only inactive services can be deleted. Please deactivate the service first.");
        }

        var branchLinks = await context.BranchServices
            .Where(bs => bs.TenantId == ctx.TenantId && bs.ServiceId == service.Id)
            .ToListAsync(ct);

        if (branchLinks.Count > 0)
        {
            context.BranchServices.RemoveRange(branchLinks);
        }

        context.Services.Remove(service);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw AppException.Conflict(
                "This service cannot be deleted because it has linked data. Keep it deactivated instead.");
        }
    }
}
