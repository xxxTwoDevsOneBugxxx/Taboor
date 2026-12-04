using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Services.DTOs;

namespace Taboor_Application.Features.Services.Commands.ActivateService;

public class ActivateServiceCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context) : IRequestHandler<ActivateServiceCommand, ServiceDto>
{
    public async Task<ServiceDto> Handle(ActivateServiceCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(
            ServiceSliceHelper.ServiceManagerRoles,
            ct);

        var service = await context.Services
            .Include(s => s.BranchServices)
                .ThenInclude(bs => bs.Branch)
            .FirstOrDefaultAsync(s => s.TenantId == ctx.TenantId && s.Id == request.Id, ct);

        if (service is null)
        {
            throw AppException.NotFound("Service not found.");
        }

        if (!service.IsActive)
        {
            var maxServices = ctx.ActiveSubscription.Plan.MaxServices;
            var activeServicesCount = await context.Services
                .CountAsync(s => s.TenantId == ctx.TenantId && s.IsActive, ct);

            if (activeServicesCount >= maxServices)
            {
                throw AppException.Conflict(
                    $"Your current plan allows up to {maxServices} active services. Upgrade your plan or deactivate an existing service first.");
            }

            var assignedActiveBranches = service.BranchServices
                .Where(bs => bs.IsActive)
                .ToList();

            if (assignedActiveBranches.Count > 0)
            {
                var maxPerBranch = ctx.ActiveSubscription.Plan.MaxServicesPerBranch;
                var branchIds = assignedActiveBranches
                    .Select(bs => bs.BranchId)
                    .Distinct()
                    .ToList();

                var activeCountsByBranch = await context.BranchServices
                    .AsNoTracking()
                    .Where(bs =>
                        branchIds.Contains(bs.BranchId)
                        && bs.IsActive
                        && bs.Service.IsActive
                        && bs.ServiceId != service.Id)
                    .GroupBy(bs => bs.BranchId)
                    .Select(g => new { BranchId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.BranchId, x => x.Count, ct);

                var fullBranchNames = assignedActiveBranches
                    .Where(bs => activeCountsByBranch.GetValueOrDefault(bs.BranchId) >= maxPerBranch)
                    .Select(bs => bs.Branch?.Name ?? bs.BranchId.ToString())
                    .Distinct()
                    .OrderBy(name => name)
                    .ToList();

                if (fullBranchNames.Count > 0)
                {
                    throw AppException.Conflict(
                        $"Cannot reactivate this service because the following branch(es) already reached the plan limit of {maxPerBranch} active services: {string.Join(", ", fullBranchNames)}. Unassign a service from those branch(es) first.");
                }
            }

            service.Activate();
            await context.SaveChangesAsync(ct);
        }

        return ServiceSliceHelper.ToDto(service);
    }
}
