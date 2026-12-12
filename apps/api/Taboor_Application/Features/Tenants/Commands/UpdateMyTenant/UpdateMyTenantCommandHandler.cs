using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.UpdateMyTenant;

/// <summary>
/// Updates the current active tenant's commercial profile, enforcing Owner role and active subscription.
/// </summary>
public class UpdateMyTenantCommandHandler(
    ITenantContext tenantContext,
    IApplicationDbContext context,
    IFeatureResolutionService featureResolution,
    IAnalyticsInstrumentationService? analytics = null) : IRequestHandler<UpdateMyTenantCommand, MyTenantDto>
{
    public async Task<MyTenantDto> Handle(UpdateMyTenantCommand request, CancellationToken ct)
    {
        var ctx = await tenantContext.GetRequiredActiveTenantAsync(TenantRole.Owner, ct);

        var normalizedNewLogo = string.IsNullOrWhiteSpace(request.LogoUrl) ? null : request.LogoUrl.Trim();
        var normalizedCurrentLogo = string.IsNullOrWhiteSpace(ctx.Tenant.LogoUrl) ? null : ctx.Tenant.LogoUrl.Trim();
        if (!string.Equals(normalizedNewLogo, normalizedCurrentLogo, StringComparison.Ordinal))
        {
            var operation = normalizedNewLogo is not null
                ? FeatureOperationType.NewUsage
                : FeatureOperationType.ManageExisting;
            await featureResolution.EnsureFeatureAccessAsync(
                FeatureKeys.CustomBranding,
                ctx.TenantId,
                operation,
                ct: ct);
        }

        ctx.Tenant.UpdateProfile(
            request.Name,
            request.ContactEmail,
            request.ContactPhone,
            request.LogoUrl);

        await context.SaveChangesAsync(ct);

        if (analytics is not null && !string.Equals(normalizedNewLogo, normalizedCurrentLogo, StringComparison.Ordinal) && normalizedNewLogo is not null)
        {
            await analytics.RecordFeatureUsageAsync(FeatureKeys.CustomBranding, ctx.TenantId, null, ct);
        }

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
