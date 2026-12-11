using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Branches.Commands.DeleteBranch;

public class DeleteBranchCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution) : IRequestHandler<DeleteBranchCommand>
{
    public async Task Handle(DeleteBranchCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(TenantRole.Owner, ct);
        await featureResolution.EnsureFeatureAccessAsync(FeatureKeys.BranchManagement, ctx.TenantId, FeatureOperationType.ManageExisting, ct: ct);

        var branch = await context.Branches
            .FirstOrDefaultAsync(b => b.TenantId == ctx.TenantId && b.Id == request.Id, ct);

        if (branch is null)
        {
            throw AppException.NotFound("Branch not found.");
        }

        if (branch.IsActive)
        {
            throw AppException.Conflict(
                "Only inactive branches can be deleted. Please deactivate the branch first.");
        }

        context.Branches.Remove(branch);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw AppException.Conflict(
                "This branch cannot be deleted because it has linked data. Keep it deactivated instead.");
        }
    }
}
