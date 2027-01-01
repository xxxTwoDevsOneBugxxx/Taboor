using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.Services.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Services.Commands.CreateService;

public class CreateServiceCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution,
    IAnalyticsInstrumentationService? analytics = null) : IRequestHandler<CreateServiceCommand, ServiceDto>
{
    public async Task<ServiceDto> Handle(CreateServiceCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(
            ServiceSliceHelper.ServiceManagerRoles,
            ct);
        await featureResolution.EnsureFeatureAccessAsync(FeatureKeys.ServiceManagement, ctx.TenantId, FeatureOperationType.NewUsage, ct: ct);

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await context.Tenants
            .Where(t => t.Id == ctx.TenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);

        var maxServices = ctx.ActiveSubscription.MaxServices;
        if (maxServices.HasValue)
        {
            var activeServicesCount = await context.Services
                .CountAsync(s => s.TenantId == ctx.TenantId && s.IsActive, ct);

            if (activeServicesCount >= maxServices.Value)
            {
                throw AppException.Conflict(
                    maxServices.Value == 0
                        ? "Your current subscription does not permit creating services."
                        : $"Your current subscription allows up to {maxServices.Value} active services. Upgrade your plan or deactivate an existing service first.");
            }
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

            var maxPerBranch = ctx.ActiveSubscription.MaxServicesPerBranch;
            var activeCountsByBranch = maxPerBranch.HasValue
                ? await context.BranchServices
                    .AsNoTracking()
                    .Where(bs => branchIds.Contains(bs.BranchId) && bs.IsActive && bs.Service.IsActive)
                    .GroupBy(bs => bs.BranchId)
                    .Select(g => new { BranchId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.BranchId, x => x.Count, ct)
                : [];

            foreach (var branch in branches)
            {
                if (maxPerBranch.HasValue && activeCountsByBranch.GetValueOrDefault(branch.Id) >= maxPerBranch.Value)
                {
                    throw AppException.Conflict(
                        maxPerBranch.Value == 0
                            ? $"Branch '{branch.Name}' does not permit active services under your current subscription."
                            : $"Branch '{branch.Name}' has reached the maximum of {maxPerBranch.Value} active services allowed by your subscription.");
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
        await transaction.CommitAsync(ct);

        if (analytics is not null)
        {
            await analytics.RecordFeatureUsageAsync(FeatureKeys.ServiceManagement, ctx.TenantId, branchIds.FirstOrDefault(), ct);
        }

        return ServiceSliceHelper.ToDto(service, branchesById);
    }
}
