using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Branches.DTOs;

namespace Taboor_Application.Features.Branches.Commands.ActivateBranch;

public class ActivateBranchCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context) : IRequestHandler<ActivateBranchCommand, BranchDto>
{
    public async Task<BranchDto> Handle(ActivateBranchCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(
            BranchWorkingHoursHelper.BranchManagerRoles,
            ct);

        var branch = await context.Branches
            .Include(b => b.WorkingHours)
            .FirstOrDefaultAsync(b => b.TenantId == ctx.TenantId && b.Id == request.Id, ct);

        if (branch is null)
        {
            throw AppException.NotFound("Branch not found.");
        }

        if (!branch.IsActive)
        {
            var maxBranches = ctx.ActiveSubscription.Plan.MaxBranches;
            var activeBranchesCount = await context.Branches
                .CountAsync(b => b.TenantId == ctx.TenantId && b.IsActive, ct);

            if (activeBranchesCount >= maxBranches)
            {
                throw AppException.Conflict(
                    $"Your current plan allows up to {maxBranches} active branches. Upgrade your plan or deactivate an existing branch first.");
            }

            branch.Activate();
            await context.SaveChangesAsync(ct);
        }

        return BranchWorkingHoursHelper.ToDto(branch);
    }
}
