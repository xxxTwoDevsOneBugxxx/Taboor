using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Branches.DTOs;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;

namespace Taboor_Application.Features.Branches.Commands.UpdateBranch;

public class UpdateBranchCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution) : IRequestHandler<UpdateBranchCommand, BranchDto>
{
    public async Task<BranchDto> Handle(UpdateBranchCommand request, CancellationToken ct)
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

        var normalizedName = request.Name.Trim().ToLower();
        if (await context.Branches.AnyAsync(
                b => b.TenantId == ctx.TenantId && b.Id != request.Id && b.Name.ToLower() == normalizedName,
                ct))
        {
            throw AppException.Conflict("A branch with this name already exists.");
        }

        branch.Update(
            request.Name,
            request.Address,
            request.City,
            request.Phone,
            request.Latitude,
            request.Longitude,
            request.GoogleMapsUrl);

        branch.SetWorkingHours(BranchWorkingHoursHelper.ToSchedule(request.WorkingHours));

        await context.SaveChangesAsync(ct);

        return BranchWorkingHoursHelper.ToDto(branch);
    }
}
