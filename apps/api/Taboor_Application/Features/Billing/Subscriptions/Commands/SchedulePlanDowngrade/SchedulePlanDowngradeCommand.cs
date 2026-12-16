using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Subscriptions.Common;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Subscriptions.Commands.SchedulePlanDowngrade;

public sealed record ScheduledPlanChangeDto(
    Guid Id,
    Guid TenantId,
    Guid TenantSubscriptionId,
    int TargetPlanId,
    Guid? TargetPlanPriceId,
    BillingCycle TargetBillingCycle,
    decimal TargetAgreedPrice,
    string TargetCurrency,
    DateTime EffectiveAtUtc,
    ScheduledPlanChangeStatus Status,
    string? Reason,
    DateTime CreatedAtUtc);

public sealed record SchedulePlanDowngradeCommand(
    Guid SubscriptionId,
    int TargetPlanId,
    Guid TargetPlanPriceId,
    string? Reason = null) : IRequest<ScheduledPlanChangeDto>;

public sealed class SchedulePlanDowngradeCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService)
    : IRequestHandler<SchedulePlanDowngradeCommand, ScheduledPlanChangeDto>
{
    public async Task<ScheduledPlanChangeDto> Handle(SchedulePlanDowngradeCommand request, CancellationToken ct)
    {
        await BillingLockHelper.LockSubscriptionAsync(context, request.SubscriptionId, ct);

        var sub = await context.TenantSubscriptions
            .FirstOrDefaultAsync(s => s.Id == request.SubscriptionId, ct)
            ?? throw AppException.NotFound("Subscription was not found.");

        if (sub.Status is not (SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue))
            throw AppException.Conflict($"Cannot schedule downgrade for a subscription in '{sub.Status}' status.");

        var targetPlan = await context.Plans
            .FirstOrDefaultAsync(p => p.Id == request.TargetPlanId && p.IsActive, ct)
            ?? throw AppException.NotFound("Target plan was not found or is inactive.");

        var targetPrice = await context.PlanPrices
            .FirstOrDefaultAsync(pp => pp.Id == request.TargetPlanPriceId && pp.PlanId == targetPlan.Id && pp.IsActive, ct)
            ?? throw AppException.NotFound("Target plan price was not found or is inactive.");

        var eligibility = await SubscriptionPlanChangeEvaluator.EvaluateAsync(context, sub, targetPlan, targetPrice, ct);
        if (!eligibility.IsEligible)
        {
            throw AppException.Conflict(
                $"Target plan downgrade blocked by quota usage: {string.Join(", ", eligibility.Violations.Select(v => v.ResourceKey))}.");
        }

        // Supersede any existing pending scheduled changes.
        var existingPending = await context.ScheduledPlanChanges
            .Where(s => s.TenantSubscriptionId == sub.Id && s.Status == ScheduledPlanChangeStatus.Pending)
            .ToListAsync(ct);

        foreach (var item in existingPending)
            item.Supersede();

        var effectiveAt = sub.GetEffectiveExpirationUtc();
        var scheduled = ScheduledPlanChange.Create(
            sub.TenantId,
            sub.Id,
            targetPlan.Id,
            targetPrice.Id,
            targetPrice.BillingCycle,
            targetPrice.Amount,
            targetPrice.Currency,
            effectiveAt,
            request.Reason,
            currentUserService.UserId);

        context.ScheduledPlanChanges.Add(scheduled);
        await context.SaveChangesAsync(ct);

        return new ScheduledPlanChangeDto(
            scheduled.Id,
            scheduled.TenantId,
            scheduled.TenantSubscriptionId,
            scheduled.TargetPlanId,
            scheduled.TargetPlanPriceId,
            scheduled.TargetBillingCycle,
            scheduled.TargetAgreedPrice,
            scheduled.TargetCurrency,
            scheduled.EffectiveAtUtc,
            scheduled.Status,
            scheduled.Reason,
            scheduled.CreatedAtUtc);
    }
}
