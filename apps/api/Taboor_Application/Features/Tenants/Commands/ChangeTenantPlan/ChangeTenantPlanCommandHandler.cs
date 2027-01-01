using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Plans.Common;
using Taboor_Application.Features.Subscriptions.Common;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.ChangeTenantPlan;

/// <summary>
/// Handler for ChangeTenantPlanCommand.
/// Evaluates downgrade quota eligibility, captures a new commercial snapshot from the target Plan + PlanPrice,
/// preserves the current active period when changing intra-period, and records immutable term history.
/// </summary>
public class ChangeTenantPlanCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    IFeatureRegistry featureRegistry,
    IFeatureCacheService featureCache)
    : IRequestHandler<ChangeTenantPlanCommand>
{
    public async Task Handle(ChangeTenantPlanCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            await TenantMembershipRules.LockTenantAsync(context, request.TenantId, ct);

            var tenant = await context.Tenants
                .FirstOrDefaultAsync(t => t.Id == request.TenantId, ct);

            if (tenant is null)
            {
                throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");
            }

            if (tenant.IsDeleted)
            {
                throw AppException.Conflict("Cannot change the subscription plan of a deleted company.");
            }

            var currentSub = await context.TenantSubscriptions
                .Include(s => s.Plan)
                .Where(s => s.TenantId == request.TenantId)
                .OrderByDescending(s => s.StartDate)
                .ThenByDescending(s => s.CreatedAt)
                .FirstOrDefaultAsync(ct);

            var lockPlanIds = currentSub is not null
                ? new[] { currentSub.PlanId, request.NewPlanId }
                : new[] { request.NewPlanId };

            await SubscriptionLockHelper.LockPlansInOrderAsync(context, lockPlanIds, ct);

            var newPlan = await context.Plans
                .Include(p => p.Prices)
                .FirstOrDefaultAsync(p => p.Id == request.NewPlanId, ct);

            if (newPlan is null)
            {
                throw AppException.NotFound($"Plan with ID ({request.NewPlanId}) was not found.");
            }

            var selectedPrice = PlanPricingResolver.ResolveActivePrice(
                newPlan,
                request.PlanPriceId,
                request.BillingCycle);

            var now = DateTime.UtcNow;

            if (currentSub is not null &&
                currentSub.Status == SubscriptionStatus.Trialing &&
                !currentSub.IsEffectivelyExpired(now))
            {
                throw AppException.Conflict("Active trials must be converted to an active subscription rather than using Change Plan.");
            }

            if (currentSub is not null &&
                currentSub.PlanId == newPlan.Id &&
                currentSub.PlanPriceId == selectedPrice.Id &&
                currentSub.Status == SubscriptionStatus.Active &&
                currentSub.EndDate >= now)
            {
                throw AppException.Conflict($"Tenant is already actively subscribed to '{newPlan.Name}' ({selectedPrice.BillingCycle}). Use renewal to extend the period.");
            }

            var newLimits = newPlan.GetLimits();
            var eligibility = currentSub is not null
                ? await SubscriptionPlanChangeEvaluator.EvaluateAsync(context, currentSub, newPlan, selectedPrice, ct)
                : null;

            if (eligibility is not null && !eligibility.IsEligible)
            {
                var summary = string.Join("; ", eligibility.Violations.Select(v =>
                    v.BranchName is not null
                        ? $"{v.ResourceKey} ({v.BranchName}): {v.CurrentUsage}/{v.TargetLimit} (+{v.ExcessUsage})"
                        : $"{v.ResourceKey}: {v.CurrentUsage}/{v.TargetLimit} (+{v.ExcessUsage})"));
                throw AppException.Conflict($"Cannot downgrade to '{newPlan.Name}' because current usage exceeds the target limits: {summary}");
            }

            int? previousPlanId = currentSub?.PlanId;
            decimal? previousPrice = currentSub?.AgreedPrice;
            Guid targetSubId;
            DateTime effectiveEndDate;
            string eventKey = HistoryEventKeys.SubscriptionPlanChanged;
            string auditAction = "Subscription.PlanChanged";

            if (currentSub is not null)
            {
                await BillingLockHelper.LockSubscriptionAsync(context, currentSub.Id, ct);
                currentSub = await context.TenantSubscriptions
                    .Include(s => s.Plan)
                    .FirstAsync(s => s.Id == currentSub.Id, ct);
            }

            if (currentSub is not null &&
                currentSub.Status == SubscriptionStatus.Active &&
                currentSub.EndDate >= now)
            {
                // Preserve current active period end unless custom days explicitly specified
                effectiveEndDate = request.CustomDays.HasValue && request.CustomDays.Value > 0
                    ? now.AddDays(request.CustomDays.Value)
                    : currentSub.EndDate;

                var changeType = eligibility?.Direction switch
                {
                    "Upgrade" => SubscriptionTermChangeTypes.PlanUpgraded,
                    "Downgrade" => SubscriptionTermChangeTypes.PlanDowngraded,
                    _ => SubscriptionTermChangeTypes.PlanChanged
                };

                eventKey = eligibility?.Direction switch
                {
                    "Upgrade" => HistoryEventKeys.SubscriptionPlanUpgraded,
                    "Downgrade" => HistoryEventKeys.SubscriptionPlanDowngraded,
                    _ => HistoryEventKeys.SubscriptionPlanChanged
                };

                auditAction = eligibility?.Direction switch
                {
                    "Upgrade" => "Subscription.PlanUpgraded",
                    "Downgrade" => "Subscription.PlanDowngraded",
                    _ => "Subscription.PlanChanged"
                };

                var history = currentSub.ChangePlan(
                    newPlan.Id,
                    selectedPrice.Id,
                    selectedPrice.Amount,
                    selectedPrice.Currency,
                    selectedPrice.BillingCycle,
                    newLimits,
                    newEndDate: effectiveEndDate,
                    actorUserId: currentUserService.UserId,
                    newPlanNameSnapshot: newPlan.Name,
                    changeType: changeType);

                context.TenantSubscriptionTermHistories.Add(history);
                await SubscriptionEntitlementSnapshotHelper.ArchiveToTermHistoryAsync(
                    context, currentSub.Id, history.Id, tenant.Id, now, ct);
                await SubscriptionEntitlementSnapshotHelper.ReplaceFromPlanAsync(
                    context, featureRegistry, currentSub.Id, tenant.Id, newPlan.Id, now, ct);
                targetSubId = currentSub.Id;
            }
            else
            {
                if (currentSub is not null &&
                    (currentSub.Status == SubscriptionStatus.Active || currentSub.Status == SubscriptionStatus.Trialing) &&
                    currentSub.IsEffectivelyExpired(now))
                {
                    var expireHistory = currentSub.Expire(currentUserService.UserId);
                    context.TenantSubscriptionTermHistories.Add(expireHistory);
                }

                effectiveEndDate = request.CustomDays.HasValue && request.CustomDays.Value > 0
                    ? now.AddDays(request.CustomDays.Value)
                    : TenantSubscription.AddBillingCycle(now, selectedPrice.BillingCycle);

                var activeSubscription = TenantSubscription.CreateActive(
                    tenant.Id,
                    newPlan.Id,
                    selectedPrice.Id,
                    selectedPrice.Amount,
                    selectedPrice.Currency,
                    selectedPrice.BillingCycle,
                    newLimits,
                    startDate: now,
                    endDate: effectiveEndDate,
                    externalSubscriptionId: null,
                    autoRenew: true,
                    planNameSnapshot: newPlan.Name,
                    actorUserId: currentUserService.UserId);

                context.TenantSubscriptions.Add(activeSubscription);
                await SubscriptionEntitlementSnapshotHelper.CaptureFromPlanAsync(
                    context, featureRegistry, activeSubscription.Id, tenant.Id, newPlan.Id, now, ct);
                targetSubId = activeSubscription.Id;
            }

            await context.SaveChangesAsync(ct);
            await featureCache.BumpTenantVersionAsync(tenant.Id, ct);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: auditAction,
                EntityType: "TenantSubscription",
                EntityId: targetSubId.ToString(),
                PreviousValues: new Dictionary<string, object?>
                {
                    ["tenantId"] = tenant.Id,
                    ["planId"] = previousPlanId,
                    ["agreedPrice"] = previousPrice
                },
                NewValues: new Dictionary<string, object?>
                {
                    ["tenantId"] = tenant.Id,
                    ["planId"] = newPlan.Id,
                    ["planName"] = newPlan.Name,
                    ["planPriceId"] = selectedPrice.Id,
                    ["agreedPrice"] = selectedPrice.Amount,
                    ["currency"] = selectedPrice.Currency,
                    ["billingCycle"] = selectedPrice.BillingCycle.ToString(),
                    ["endDate"] = effectiveEndDate
                },
                EventKey: eventKey,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Subscriptions,
                ResourceNameSnapshot: $"{tenant.Name} — {newPlan.Name}",
                Scope: HistoryScope.Platform,
                TenantId: tenant.Id), saveChanges: true, ct: ct);

            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }
}
