using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Branches.DTOs;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;

namespace Taboor_Application.Features.Branches.Commands.DeactivateBranch;

public class DeactivateBranchCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution) : IRequestHandler<DeactivateBranchCommand, BranchDto>
{
    public async Task<BranchDto> Handle(DeactivateBranchCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(
            BranchWorkingHoursHelper.BranchManagerRoles,
            ct);
        await featureResolution.EnsureFeatureAccessAsync(FeatureKeys.BranchManagement, ctx.TenantId, FeatureOperationType.ManageExisting, ct: ct);

        var branch = await context.Branches
            .Include(b => b.WorkingHours)
            .FirstOrDefaultAsync(b => b.TenantId == ctx.TenantId && b.Id == request.Id, ct);

        if (branch is null)
        {
            throw AppException.NotFound("Branch not found.");
        }

        if (branch.IsActive)
        {
            branch.Deactivate();
            await context.SaveChangesAsync(ct);
        }

        return BranchWorkingHoursHelper.ToDto(branch);
    }
}
