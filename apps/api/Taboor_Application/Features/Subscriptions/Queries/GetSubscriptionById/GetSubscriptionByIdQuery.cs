using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Application.Features.Subscriptions.Common;
using Taboor_Application.Features.Subscriptions.DTOs;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Subscriptions.Queries.GetSubscriptionById;

public record GetSubscriptionByIdQuery(Guid SubscriptionId) : IRequest<PlatformSubscriptionDetailDto>;

public class GetSubscriptionByIdQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
    : IRequestHandler<GetSubscriptionByIdQuery, PlatformSubscriptionDetailDto>
{
    public async Task<PlatformSubscriptionDetailDto> Handle(
        GetSubscriptionByIdQuery request,
        CancellationToken ct)
    {
        var userId = currentUserService.UserId
            ?? throw AppException.Unauthorized("Authentication is required.");

        var includeUsage = await permissionService.HasPermissionAsync(userId, Permissions.Subscriptions.ViewUsage, ct)
            || await permissionService.HasPermissionAsync(userId, Permissions.Tenants.ViewUsage, ct);
        var includeHistory = await permissionService.HasPermissionAsync(userId, Permissions.Subscriptions.ViewHistory, ct);

        var now = DateTime.UtcNow;

        var sub = await context.TenantSubscriptions
            .AsNoTracking()
            .Include(s => s.Tenant)
            .Include(s => s.Plan)
            .FirstOrDefaultAsync(s => s.Id == request.SubscriptionId, ct);

        if (sub is null)
        {
            throw AppException.NotFound($"Subscription with ID ({request.SubscriptionId}) was not found.");
        }

        TenantUsageDto? usage = null;
        if (includeUsage)
        {
            usage = await TenantUsageCalculator.CalculateAsync(context, sub.TenantId, sub, ct);
        }

        IReadOnlyList<SubscriptionTermHistoryDto>? termHistory = null;
        if (includeHistory)
        {
            termHistory = await context.TenantSubscriptionTermHistories
                .AsNoTracking()
                .Where(h => h.TenantSubscriptionId == sub.Id)
                .OrderByDescending(h => h.SupersededAt)
                .Select(h => new SubscriptionTermHistoryDto(
                    h.Id,
                    h.TenantSubscriptionId,
                    h.PlanId,
                    !string.IsNullOrEmpty(h.PlanNameSnapshot)
                        ? h.PlanNameSnapshot
                        : context.Plans.Where(p => p.Id == h.PlanId).Select(p => p.Name).FirstOrDefault() ?? $"Plan #{h.PlanId}",
                    h.PlanPriceId,
                    h.AgreedPrice,
                    h.Currency,
                    h.BillingCycle,
                    h.MaxBranches,
                    h.MaxStaff,
                    h.MaxStaffPerBranch,
                    h.MaxServices,
                    h.MaxServicesPerBranch,
                    h.MaxCounters,
                    h.MaxCountersPerBranch,
                    h.MaxMonthlyTickets,
                    h.MaxMonthlyAppointments,
                    h.PeriodStartDate,
                    h.PeriodEndDate,
                    h.TermsCapturedAt,
                    h.SupersededAt,
                    h.ChangeType,
                    h.ActorUserId,
                    h.Reason,
                    context.TenantSubscriptionTermFeatureEntitlements
                        .Where(e => e.TenantSubscriptionTermHistoryId == h.Id)
                        .Select(e => e.FeatureKey)
                        .ToList()))
                .ToListAsync(ct);
        }

        var entitledFeatureKeys = await context.TenantSubscriptionFeatureEntitlements
            .AsNoTracking()
            .Where(e => e.TenantSubscriptionId == sub.Id)
            .OrderBy(e => e.FeatureKey)
            .Select(e => e.FeatureKey)
            .ToListAsync(ct);

        var isEffective = sub.IsActiveOrInTrial(now);
        var effectiveStatus = !isEffective && (sub.Status == SubscriptionStatus.Active || sub.Status == SubscriptionStatus.Trialing)
            ? SubscriptionStatus.Expired
            : sub.Status;
        var accessMode = SubscriptionAccessPolicy.Evaluate(sub.Tenant, sub, now);
        var planName = !string.IsNullOrEmpty(sub.PlanNameSnapshot) ? sub.PlanNameSnapshot : sub.Plan.Name;

        var tenantActive = !sub.Tenant.IsDeleted;
        var isTrialActive = sub.Status == SubscriptionStatus.Trialing && sub.TrialEndsAt.HasValue && sub.TrialEndsAt.Value >= now;
        var isNormalActive = sub.Status == SubscriptionStatus.Active && sub.EndDate >= now;

        return new PlatformSubscriptionDetailDto(
            sub.Id,
            sub.TenantId,
            sub.Tenant.Name,
            sub.Tenant.Slug,
            sub.Tenant.LogoUrl,
            sub.Tenant.Status,
            sub.Tenant.IsDeleted,
            sub.PlanId,
            planName,
            sub.Plan.IsActive,
            sub.PlanPriceId,
            sub.AgreedPrice,
            sub.Currency,
            sub.BillingCycle,
            effectiveStatus,
            sub.StartDate,
            sub.EndDate,
            sub.TrialEndsAt,
            sub.WasTrial,
            sub.AutoRenew,
            sub.CancelAtPeriodEnd,
            sub.ScheduledCancellationRequestedAt,
            sub.ScheduledCancellationRequestedByUserId,
            sub.ScheduledCancellationReason,
            sub.ScheduledCancellationEffectiveAt,
            sub.CanceledAt,
            sub.CancellationReason,
            sub.ExternalSubscriptionId,
            sub.TermsCapturedAt,
            sub.AutoRenew && isNormalActive ? sub.EndDate : null,
            !isEffective,
            accessMode,
            sub.ConcurrencyStamp,
            sub.CreatedAt,
            sub.UpdatedAt,
            new PlanLimitsDto(
                sub.MaxBranches,
                sub.MaxStaff,
                sub.MaxStaffPerBranch,
                sub.MaxServices,
                sub.MaxServicesPerBranch,
                sub.MaxCounters,
                sub.MaxCountersPerBranch,
                sub.MaxMonthlyTickets,
                sub.MaxMonthlyAppointments),
            usage,
            termHistory,
            CanRenew: tenantActive && sub.Status != SubscriptionStatus.Trialing,
            CanChangePlan: tenantActive && isNormalActive,
            CanExtendTrial: tenantActive && isTrialActive,
            CanConvertTrial: tenantActive && isTrialActive,
            CanScheduleCancellation: tenantActive && isEffective && !sub.CancelAtPeriodEnd,
            CanUndoCancellation: tenantActive && isEffective && sub.CancelAtPeriodEnd,
            EntitledFeatureKeys: entitledFeatureKeys);
    }
}
