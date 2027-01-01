using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Branches.DTOs;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Branches.Commands.CreateBranch;

public class CreateBranchCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution,
    IAnalyticsInstrumentationService? analytics = null) : IRequestHandler<CreateBranchCommand, BranchDto>
{
    public async Task<BranchDto> Handle(CreateBranchCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(
            BranchWorkingHoursHelper.BranchManagerRoles,
            ct);
        await featureResolution.EnsureFeatureAccessAsync(FeatureKeys.BranchManagement, ctx.TenantId, FeatureOperationType.NewUsage, ct: ct);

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
                        ? "Your current subscription does not permit creating branches."
                        : $"Your current subscription allows up to {maxBranches.Value} active branches. Upgrade your plan or deactivate an existing branch first.");
            }
        }

        var normalizedName = request.Name.Trim().ToLower();
        if (await context.Branches.AnyAsync(
                b => b.TenantId == ctx.TenantId && b.Name.ToLower() == normalizedName,
                ct))
        {
            throw AppException.Conflict("A branch with this name already exists.");
        }

        var branch = Branch.Create(
            ctx.TenantId,
            request.Name,
            request.Address,
            request.City,
            request.Phone,
            request.Latitude,
            request.Longitude,
            request.GoogleMapsUrl);

        branch.SetWorkingHours(BranchWorkingHoursHelper.ToSchedule(request.WorkingHours));

        context.Branches.Add(branch);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        if (analytics is not null)
        {
            await analytics.RecordFeatureUsageAsync(FeatureKeys.BranchManagement, ctx.TenantId, branch.Id, ct);
        }

        return BranchWorkingHoursHelper.ToDto(branch);
    }
}
