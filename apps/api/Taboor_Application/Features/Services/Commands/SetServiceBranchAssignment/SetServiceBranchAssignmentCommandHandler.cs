using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.Services.DTOs;
using Taboor_Application.Features.Tenants.Common;

namespace Taboor_Application.Features.Services.Commands.SetServiceBranchAssignment;

public class SetServiceBranchAssignmentCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution) : IRequestHandler<SetServiceBranchAssignmentCommand, ServiceDto>
{
    public async Task<ServiceDto> Handle(SetServiceBranchAssignmentCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(
            ServiceSliceHelper.ServiceManagerRoles,
            ct);
        await featureResolution.EnsureFeatureAccessAsync(
            FeatureKeys.ServiceManagement,
            ctx.TenantId,
            request.IsActive ? FeatureOperationType.NewUsage : FeatureOperationType.ManageExisting,
            branchId: request.BranchId,
            ct: ct);

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await TenantMembershipRules.LockTenantAsync(context, ctx.TenantId, ct);

        var service = await context.Services
            .Include(s => s.BranchServices)
                .ThenInclude(bs => bs.Branch)
            .FirstOrDefaultAsync(s => s.TenantId == ctx.TenantId && s.Id == request.ServiceId, ct);

        if (service is null)
        {
            throw AppException.NotFound("Service not found.");
        }

        var branch = await context.Branches
            .AsNoTracking()
            .Where(b => b.TenantId == ctx.TenantId && b.Id == request.BranchId)
            .Select(b => new { b.Id, b.Name, b.IsActive })
            .FirstOrDefaultAsync(ct);

        if (branch is null)
        {
            throw AppException.NotFound("Branch not found.");
        }

        var existing = service.BranchServices.FirstOrDefault(bs => bs.BranchId == request.BranchId);
        var isAlreadyActive = existing?.IsActive == true;

        var maxPerBranch = ctx.ActiveSubscription.MaxServicesPerBranch;
        if (request.IsActive && !isAlreadyActive && service.IsActive && maxPerBranch.HasValue)
        {
            var activeBranchServicesCount = await context.BranchServices
                .CountAsync(
                    bs => bs.BranchId == request.BranchId
                          && bs.IsActive
                          && bs.Service.IsActive
                          && bs.ServiceId != service.Id,
                    ct);

            if (activeBranchServicesCount >= maxPerBranch.Value)
            {
                throw AppException.Conflict(
                    maxPerBranch.Value == 0
                        ? $"Branch '{branch.Name}' does not permit active services under your current subscription."
                        : $"Branch '{branch.Name}' has reached the maximum of {maxPerBranch.Value} active services allowed by your subscription.");
            }
        }

        service.SetBranchAssignment(request.BranchId, request.IsActive);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var branchesById = service.BranchServices
            .Where(bs => bs.Branch is not null)
            .ToDictionary(bs => bs.BranchId, bs => (bs.Branch.Name, bs.Branch.IsActive));
        branchesById[branch.Id] = (branch.Name, branch.IsActive);

        return ServiceSliceHelper.ToDto(service, branchesById);
    }
}
