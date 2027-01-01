using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.Services.DTOs;
using Taboor_Application.Features.Tenants.Common;

namespace Taboor_Application.Features.Services.Commands.UpdateService;

public class UpdateServiceCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution) : IRequestHandler<UpdateServiceCommand, ServiceDto>
{
    public async Task<ServiceDto> Handle(UpdateServiceCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(
            ServiceSliceHelper.ServiceManagerRoles,
            ct);
        await featureResolution.EnsureFeatureAccessAsync(FeatureKeys.ServiceManagement, ctx.TenantId, FeatureOperationType.ManageExisting, ct: ct);

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await TenantMembershipRules.LockTenantAsync(context, ctx.TenantId, ct);

        var service = await context.Services
            .Include(s => s.BranchServices)
                .ThenInclude(bs => bs.Branch)
            .FirstOrDefaultAsync(s => s.TenantId == ctx.TenantId && s.Id == request.Id, ct);

        if (service is null)
        {
            throw AppException.NotFound("Service not found.");
        }

        var normalizedName = request.Name.Trim().ToLower();
        if (await context.Services.AnyAsync(
                s => s.TenantId == ctx.TenantId
                     && s.Id != service.Id
                     && s.Name.ToLower() == normalizedName,
                ct))
        {
            throw AppException.Conflict("A service with this name already exists.");
        }

        var normalizedPrefix = ServiceSliceHelper.NormalizePrefix(request.TicketPrefix);
        if (await context.Services.AnyAsync(
                s => s.TenantId == ctx.TenantId
                     && s.Id != service.Id
                     && s.TicketPrefix == normalizedPrefix,
                ct))
        {
            throw AppException.Conflict(
                $"Ticket prefix '{normalizedPrefix}' is already used by another service.");
        }

        service.Update(
            request.Name,
            request.Description,
            request.TicketPrefix,
            request.EstimatedDurationMinutes,
            request.Price);

        var branchesById = service.BranchServices
            .Where(bs => bs.Branch is not null)
            .ToDictionary(bs => bs.BranchId, bs => (bs.Branch.Name, bs.Branch.IsActive));

        if (request.BranchIds is not null)
        {
            var targetBranchIds = request.BranchIds.Distinct().ToHashSet();

            if (targetBranchIds.Count > 0)
            {
                var targetBranches = await context.Branches
                    .AsNoTracking()
                    .Where(b => b.TenantId == ctx.TenantId && targetBranchIds.Contains(b.Id))
                    .Select(b => new { b.Id, b.Name, b.IsActive })
                    .ToListAsync(ct);

                if (targetBranches.Count != targetBranchIds.Count)
                {
                    throw AppException.NotFound("One or more selected branches were not found.");
                }

                foreach (var branch in targetBranches)
                {
                    branchesById[branch.Id] = (branch.Name, branch.IsActive);
                }
            }

            var currentlyActiveBranchIds = service.BranchServices
                .Where(bs => bs.IsActive)
                .Select(bs => bs.BranchId)
                .ToHashSet();

            var newlyEnabledBranchIds = targetBranchIds
                .Where(id => !currentlyActiveBranchIds.Contains(id))
                .ToList();

            var maxPerBranch = ctx.ActiveSubscription.MaxServicesPerBranch;
            if (service.IsActive && newlyEnabledBranchIds.Count > 0 && maxPerBranch.HasValue)
            {
                var activeCountsByBranch = await context.BranchServices
                    .AsNoTracking()
                    .Where(bs =>
                        newlyEnabledBranchIds.Contains(bs.BranchId)
                        && bs.IsActive
                        && bs.Service.IsActive
                        && bs.ServiceId != service.Id)
                    .GroupBy(bs => bs.BranchId)
                    .Select(g => new { BranchId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.BranchId, x => x.Count, ct);

                foreach (var branchId in newlyEnabledBranchIds)
                {
                    if (activeCountsByBranch.GetValueOrDefault(branchId) >= maxPerBranch.Value)
                    {
                        var branchName = branchesById.GetValueOrDefault(branchId).Name ?? branchId.ToString();
                        throw AppException.Conflict(
                            maxPerBranch.Value == 0
                                ? $"Branch '{branchName}' does not permit active services under your current subscription."
                                : $"Branch '{branchName}' has reached the maximum of {maxPerBranch.Value} active services allowed by your subscription.");
                    }
                }
            }

            foreach (var existing in service.BranchServices.ToList())
            {
                if (existing.IsActive && !targetBranchIds.Contains(existing.BranchId))
                {
                    service.SetBranchAssignment(existing.BranchId, false);
                }
            }

            foreach (var branchId in targetBranchIds)
            {
                service.SetBranchAssignment(branchId, true);
            }
        }

        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return ServiceSliceHelper.ToDto(service, branchesById);
    }
}
