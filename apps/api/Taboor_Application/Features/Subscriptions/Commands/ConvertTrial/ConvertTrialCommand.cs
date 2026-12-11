using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Plans.Common;
using Taboor_Application.Features.Subscriptions.Common;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Subscriptions.Commands.ConvertTrial;

public record ConvertTrialCommand(
    Guid SubscriptionId,
    int? PlanId = null,
    Guid? PlanPriceId = null,
    BillingCycle? BillingCycle = null,
    bool AutoRenew = true
) : IRequest;

public class ConvertTrialValidator : AbstractValidator<ConvertTrialCommand>
{
    public ConvertTrialValidator()
    {
        RuleFor(x => x.SubscriptionId).NotEmpty();
        RuleFor(x => x.PlanId).GreaterThan(0).When(x => x.PlanId.HasValue);
        RuleFor(x => x.BillingCycle).IsInEnum().When(x => x.BillingCycle.HasValue);
    }
}

public class ConvertTrialCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    IFeatureRegistry featureRegistry,
    IFeatureCacheService featureCache)
    : IRequestHandler<ConvertTrialCommand>
{
    public async Task Handle(ConvertTrialCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var subMeta = await context.TenantSubscriptions
                .AsNoTracking()
                .Where(s => s.Id == request.SubscriptionId)
                .Select(s => new { s.Id, s.TenantId, s.PlanId })
                .FirstOrDefaultAsync(ct);

            if (subMeta is null)
            {
                throw AppException.NotFound($"Subscription with ID ({request.SubscriptionId}) was not found.");
            }

            await TenantMembershipRules.LockTenantAsync(context, subMeta.TenantId, ct);

            var targetPlanId = request.PlanId ?? subMeta.PlanId;
            await SubscriptionLockHelper.LockPlansInOrderAsync(context, [subMeta.PlanId, targetPlanId], ct);

            var sub = await context.TenantSubscriptions
                .Include(s => s.Tenant)
                .Include(s => s.Plan)
                .FirstOrDefaultAsync(s => s.Id == request.SubscriptionId, ct);

            if (sub is null)
            {
                throw AppException.NotFound($"Subscription with ID ({request.SubscriptionId}) was not found.");
            }

            if (sub.Tenant.IsDeleted)
            {
                throw AppException.Conflict("Cannot convert a trial for a deleted company.");
            }

            var now = DateTime.UtcNow;
            if (sub.Status != SubscriptionStatus.Trialing || sub.IsEffectivelyExpired(now))
            {
                throw AppException.Conflict("Only an active, non-expired trial subscription can be converted.");
            }

            var targetPlan = await context.Plans
                .Include(p => p.Prices)
                .FirstOrDefaultAsync(p => p.Id == targetPlanId, ct);

            if (targetPlan is null)
            {
                throw AppException.NotFound($"Plan with ID ({targetPlanId}) was not found.");
            }

            var selectedPrice = PlanPricingResolver.ResolveActivePrice(
                targetPlan,
                request.PlanPriceId,
                request.BillingCycle ?? sub.BillingCycle);

            var eligibility = await SubscriptionPlanChangeEvaluator.EvaluateAsync(
                context,
                sub,
                targetPlan,
                selectedPrice,
                ct);

            if (!eligibility.IsEligible)
            {
                var summary = string.Join("; ", eligibility.Violations.Select(v =>
                    v.BranchName is not null
                        ? $"{v.ResourceKey} ({v.BranchName}): {v.CurrentUsage}/{v.TargetLimit} (+{v.ExcessUsage})"
                        : $"{v.ResourceKey}: {v.CurrentUsage}/{v.TargetLimit} (+{v.ExcessUsage})"));
                throw AppException.Conflict($"Cannot convert trial to '{targetPlan.Name}' because current usage exceeds the target limits: {summary}");
            }

            var newEndDate = TenantSubscription.AddBillingCycle(now, selectedPrice.BillingCycle);
            var prevPlanId = sub.PlanId;
            var prevTrialEndsAt = sub.TrialEndsAt;

            // If target plan changed during conversion, update PlanId via PlanId setter or ChangePlan?
            // ConvertTrialToActive preserves or updates PlanId if we pass it! Let's check ConvertTrialToActive or set PlanId.
            var history = sub.ConvertTrialToActive(
                selectedPrice.Id,
                selectedPrice.Amount,
                selectedPrice.Currency,
                selectedPrice.BillingCycle,
                targetPlan.GetLimits(),
                now,
                newEndDate,
                newPlanNameSnapshot: targetPlan.Name,
                actorUserId: currentUserService.UserId,
                autoRenew: request.AutoRenew,
                newPlanId: targetPlan.Id);

            context.TenantSubscriptionTermHistories.Add(history);
            await SubscriptionEntitlementSnapshotHelper.ArchiveToTermHistoryAsync(
                context, sub.Id, history.Id, sub.TenantId, now, ct);
            await SubscriptionEntitlementSnapshotHelper.ReplaceFromPlanAsync(
                context, featureRegistry, sub.Id, sub.TenantId, targetPlan.Id, now, ct);
            await featureCache.BumpTenantVersionAsync(sub.TenantId, ct);

            if (sub.Tenant.Status == TenantStatus.Pending)
            {
                var hasActiveOwner = await context.TenantMembers.AnyAsync(
                    m => m.TenantId == sub.TenantId
                         && m.IsActive
                         && m.Role == TenantRole.Owner
                         && !m.User.IsDeleted
                         && (!m.User.IsBlocked || (m.User.BlockedUntil.HasValue && m.User.BlockedUntil <= now))
                         && m.User.IsActivated,
                    ct);
                if (hasActiveOwner)
                {
                    sub.Tenant.Activate();
                }
            }

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Subscription.TrialConverted",
                EntityType: "TenantSubscription",
                EntityId: sub.Id.ToString(),
                PreviousValues: new Dictionary<string, object?>
                {
                    ["status"] = SubscriptionStatus.Trialing.ToString(),
                    ["planId"] = prevPlanId,
                    ["trialEndsAt"] = prevTrialEndsAt
                },
                NewValues: new Dictionary<string, object?>
                {
                    ["status"] = SubscriptionStatus.Active.ToString(),
                    ["planId"] = targetPlan.Id,
                    ["planName"] = targetPlan.Name,
                    ["planPriceId"] = selectedPrice.Id,
                    ["agreedPrice"] = selectedPrice.Amount,
                    ["currency"] = selectedPrice.Currency,
                    ["billingCycle"] = selectedPrice.BillingCycle.ToString(),
                    ["startDate"] = now,
                    ["endDate"] = newEndDate,
                    ["autoRenew"] = sub.AutoRenew
                },
                EventKey: HistoryEventKeys.TrialConverted,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Subscriptions,
                ResourceNameSnapshot: $"{sub.Tenant.Name} — {targetPlan.Name}",
                Scope: HistoryScope.Platform,
                TenantId: sub.TenantId), saveChanges: false, ct: ct);

            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }
}
