using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.UpdateMyTenant;

/// <summary>
/// Updates the current active tenant's commercial profile, enforcing Owner role and active subscription.
/// </summary>
public class UpdateMyTenantCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context) : IRequestHandler<UpdateMyTenantCommand, MyTenantDto>
{
    public async Task<MyTenantDto> Handle(UpdateMyTenantCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(TenantRole.Owner, ct);

        ctx.Tenant.UpdateProfile(
            request.Name,
            request.ContactEmail,
            request.ContactPhone,
            request.LogoUrl);

        await context.SaveChangesAsync(ct);

        var membersCount = await context.TenantMembers
            .AsNoTracking()
            .CountAsync(m => m.TenantId == ctx.TenantId && m.IsActive, ct);

        var branchesCount = await context.Branches
            .AsNoTracking()
            .CountAsync(b => b.TenantId == ctx.TenantId && b.IsActive, ct);

        var servicesCount = await context.Services
            .AsNoTracking()
            .CountAsync(s => s.TenantId == ctx.TenantId && s.IsActive, ct);

        return new MyTenantDto(
            ctx.Tenant.Id,
            ctx.Tenant.Name,
            ctx.Tenant.Slug,
            ctx.Tenant.LogoUrl,
            ctx.Tenant.ContactEmail,
            ctx.Tenant.ContactPhone,
            ctx.Tenant.Status,
            ctx.Role,
            ctx.JobTitle,
            ctx.Tenant.CreatedAt,
            ctx.Tenant.UpdatedAt,
            MyTenantSubscriptionDto.FromEntity(ctx.ActiveSubscription),
            new MyTenantUsageDto(
                BranchesCount: branchesCount,
                ServicesCount: servicesCount,
                MembersCount: membersCount));
    }
}
