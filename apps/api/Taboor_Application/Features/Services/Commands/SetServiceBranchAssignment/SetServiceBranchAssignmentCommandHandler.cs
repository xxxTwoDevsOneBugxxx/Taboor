using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Services.DTOs;

namespace Taboor_Application.Features.Services.Commands.SetServiceBranchAssignment;

public class SetServiceBranchAssignmentCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context) : IRequestHandler<SetServiceBranchAssignmentCommand, ServiceDto>
{
    public async Task<ServiceDto> Handle(SetServiceBranchAssignmentCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(
            ServiceSliceHelper.ServiceManagerRoles,
            ct);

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

        if (request.IsActive && !isAlreadyActive && service.IsActive)
        {
            var maxPerBranch = ctx.ActiveSubscription.Plan.MaxServicesPerBranch;
            var activeBranchServicesCount = await context.BranchServices
                .CountAsync(
                    bs => bs.BranchId == request.BranchId
                          && bs.IsActive
                          && bs.Service.IsActive
                          && bs.ServiceId != service.Id,
                    ct);

            if (activeBranchServicesCount >= maxPerBranch)
            {
                throw AppException.Conflict(
                    $"Branch '{branch.Name}' has reached the maximum of {maxPerBranch} active services allowed by your plan.");
            }
        }

        service.SetBranchAssignment(request.BranchId, request.IsActive);
        await context.SaveChangesAsync(ct);

        var branchesById = service.BranchServices
            .Where(bs => bs.Branch is not null)
            .ToDictionary(bs => bs.BranchId, bs => (bs.Branch.Name, bs.Branch.IsActive));
        branchesById[branch.Id] = (branch.Name, branch.IsActive);

        return ServiceSliceHelper.ToDto(service, branchesById);
    }
}
