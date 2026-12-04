using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Services.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Services.Commands.CreateService;

public class CreateServiceCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context) : IRequestHandler<CreateServiceCommand, ServiceDto>
{
    public async Task<ServiceDto> Handle(CreateServiceCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(
            ServiceSliceHelper.ServiceManagerRoles,
            ct);

        var maxServices = ctx.ActiveSubscription.Plan.MaxServices;
        var activeServicesCount = await context.Services
            .CountAsync(s => s.TenantId == ctx.TenantId && s.IsActive, ct);

        if (activeServicesCount >= maxServices)
        {
            throw AppException.Conflict(
                $"Your current plan allows up to {maxServices} active services. Upgrade your plan or deactivate an existing service first.");
        }

        var normalizedName = request.Name.Trim().ToLower();
        if (await context.Services.AnyAsync(
                s => s.TenantId == ctx.TenantId && s.Name.ToLower() == normalizedName,
                ct))
        {
            throw AppException.Conflict("A service with this name already exists.");
        }

        var normalizedPrefix = ServiceSliceHelper.NormalizePrefix(request.TicketPrefix);
        if (await context.Services.AnyAsync(
                s => s.TenantId == ctx.TenantId && s.TicketPrefix == normalizedPrefix,
                ct))
        {
            throw AppException.Conflict(
                $"Ticket prefix '{normalizedPrefix}' is already used by another service.");
        }

        var branchIds = request.BranchIds?.Distinct().ToList() ?? [];
        Dictionary<Guid, (string Name, bool IsActive)> branchesById = [];

        if (branchIds.Count > 0)
        {
            var branches = await context.Branches
                .AsNoTracking()
                .Where(b => b.TenantId == ctx.TenantId && branchIds.Contains(b.Id))
                .Select(b => new { b.Id, b.Name, b.IsActive })
                .ToListAsync(ct);

            if (branches.Count != branchIds.Count)
            {
                throw AppException.NotFound("One or more selected branches were not found.");
            }

            var maxPerBranch = ctx.ActiveSubscription.Plan.MaxServicesPerBranch;
            var activeCountsByBranch = await context.BranchServices
                .AsNoTracking()
                .Where(bs => branchIds.Contains(bs.BranchId) && bs.IsActive && bs.Service.IsActive)
                .GroupBy(bs => bs.BranchId)
                .Select(g => new { BranchId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.BranchId, x => x.Count, ct);

            foreach (var branch in branches)
            {
                if (activeCountsByBranch.GetValueOrDefault(branch.Id) >= maxPerBranch)
                {
                    throw AppException.Conflict(
                        $"Branch '{branch.Name}' has reached the maximum of {maxPerBranch} active services allowed by your plan.");
                }

                branchesById[branch.Id] = (branch.Name, branch.IsActive);
            }
        }

        var service = Service.Create(
            ctx.TenantId,
            request.Name,
            request.Description,
            request.TicketPrefix,
            request.EstimatedDurationMinutes,
            request.Price);

        foreach (var branchId in branchIds)
        {
            service.SetBranchAssignment(branchId, true);
        }

        context.Services.Add(service);
        await context.SaveChangesAsync(ct);

        return ServiceSliceHelper.ToDto(service, branchesById);
    }
}
