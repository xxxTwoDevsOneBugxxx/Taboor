using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Branches.DTOs;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;

namespace Taboor_Application.Features.Branches.Commands.ActivateBranch;

public class ActivateBranchCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution) : IRequestHandler<ActivateBranchCommand, BranchDto>
{
    public async Task<BranchDto> Handle(ActivateBranchCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(
            BranchWorkingHoursHelper.BranchManagerRoles,
            ct);
        await featureResolution.EnsureFeatureAccessAsync(FeatureKeys.BranchManagement, ctx.TenantId, FeatureOperationType.NewUsage, ct: ct);

        var branch = await context.Branches
            .Include(b => b.WorkingHours)
            .FirstOrDefaultAsync(b => b.TenantId == ctx.TenantId && b.Id == request.Id, ct);

        if (branch is null)
        {
            throw AppException.NotFound("Branch not found.");
        }

        if (!branch.IsActive)
        {
            await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await context.Tenants
                .Where(t => t.Id == ctx.TenantId)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);

            var maxBranches = ctx.ActiveSubscription.MaxBranches;
            if (maxBranches.HasValue)
            {
                var activeBranchesCount = await context.Branches
                    .CountAsync(b => b.TenantId == ctx.TenantId && b.IsActive, ct);

                if (activeBranchesCount >= maxBranches.Value)
                {
                    throw AppException.Conflict(
                        maxBranches.Value == 0
                            ? "Your current subscription does not permit active branches."
                            : $"Your current subscription allows up to {maxBranches.Value} active branches. Upgrade your plan or deactivate an existing branch first.");
                }
            }

            branch.Activate();
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        return BranchWorkingHoursHelper.ToDto(branch);
    }
}
