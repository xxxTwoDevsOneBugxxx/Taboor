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

namespace Taboor_Application.Features.Tenants.Commands.RenewTenantSubscription;

/// <summary>
/// Handler for RenewTenantSubscriptionCommand.
/// Supports KeepExistingTerms (preserving agreed price, currency, cycle, and limits even if plan is inactive)
/// and ApplyCurrentPlanTerms (capturing current active PlanPrice and Plan limits while archiving prior terms).
/// </summary>
public class RenewTenantSubscriptionCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    IFeatureRegistry featureRegistry,
    IFeatureCacheService featureCache)
    : IRequestHandler<RenewTenantSubscriptionCommand>
{
    public async Task Handle(RenewTenantSubscriptionCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            await TenantMembershipRules.LockTenantAsync(context, request.TenantId, ct);

            var tenant = await context.Tenants
                .Where(t => t.Id == request.TenantId)
                .Select(t => new { t.Id, t.Name, t.IsDeleted })
                .FirstOrDefaultAsync(ct);

            if (tenant is null)
            {
                throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");
            }

            if (tenant.IsDeleted)
            {
                throw AppException.Conflict("Cannot renew a subscription for a deleted company.");
            }

            var currentSub = await context.TenantSubscriptions
                .Include(s => s.Plan)
                    .ThenInclude(p => p.Prices)
                .Where(s => s.TenantId == request.TenantId)
                .OrderByDescending(s => s.StartDate)
                .ThenByDescending(s => s.CreatedAt)
                .FirstOrDefaultAsync(ct);

            if (currentSub is null)
            {
                throw AppException.Conflict("Tenant does not have an existing subscription to renew. Please assign a plan first.");
            }

            await BillingLockHelper.LockSubscriptionAsync(context, currentSub.Id, ct);
            currentSub = await context.TenantSubscriptions
                .Include(s => s.Plan)
                    .ThenInclude(p => p.Prices)
                .FirstAsync(s => s.Id == currentSub.Id, ct);

            if (string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp))
            {
                throw AppException.Conflict("A valid concurrency stamp is required to renew this subscription.");
            }

            if (!string.Equals(currentSub.ConcurrencyStamp, request.ExpectedConcurrencyStamp.Trim(), StringComparison.Ordinal))
            {
                throw AppException.Conflict("This subscription was updated by another operation. Please refresh and try again.");
            }

            var now = DateTime.UtcNow;

            if (currentSub.Status == SubscriptionStatus.Trialing && !currentSub.IsEffectivelyExpired(now))
            {
                throw AppException.Conflict("Active trials must be converted to an active subscription rather than renewed.");
            }

            var baseDate = currentSub.EndDate > now ? currentSub.EndDate : now;

            if (request.RenewalMode == RenewalMode.ApplyCurrentPlanTerms)
            {
                await SubscriptionLockHelper.LockPlanAsync(context, currentSub.PlanId, ct);

                var freshPlan = await context.Plans
                    .Include(p => p.Prices)
                    .FirstAsync(p => p.Id == currentSub.PlanId, ct);

                var selectedPrice = PlanPricingResolver.ResolveActivePrice(
                    freshPlan,
                    request.PlanPriceId,
                    request.BillingCycle ?? currentSub.BillingCycle);

                var newEndDate = CalculateEndDate(baseDate, selectedPrice.BillingCycle, request.CustomDays);
                var prevPrice = currentSub.AgreedPrice;
                var prevCycle = currentSub.BillingCycle;

                var history = currentSub.RenewApplyingCurrentTerms(
                    newEndDate,
                    selectedPrice.Id,
                    selectedPrice.Amount,
                    selectedPrice.Currency,
                    selectedPrice.BillingCycle,
                    freshPlan.GetLimits(),
                    request.ExternalPaymentId,
                    currentUserService.UserId,
                    freshPlan.Name);

                context.TenantSubscriptionTermHistories.Add(history);
                await SubscriptionEntitlementSnapshotHelper.ArchiveToTermHistoryAsync(
                    context, currentSub.Id, history.Id, request.TenantId, now, ct);
                await SubscriptionEntitlementSnapshotHelper.ReplaceFromPlanAsync(
                    context, featureRegistry, currentSub.Id, request.TenantId, freshPlan.Id, now, ct);
                await context.SaveChangesAsync(ct);
                await featureCache.BumpTenantVersionAsync(request.TenantId, ct);

                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: "Subscription.RenewedWithCurrentTerms",
                    EntityType: "TenantSubscription",
                    EntityId: currentSub.Id.ToString(),
                    PreviousValues: new Dictionary<string, object?>
                    {
                        ["tenantId"] = request.TenantId,
                        ["agreedPrice"] = prevPrice,
                        ["billingCycle"] = prevCycle.ToString()
                    },
                    NewValues: new Dictionary<string, object?>
                    {
                        ["tenantId"] = request.TenantId,
                        ["planId"] = freshPlan.Id,
                        ["planName"] = freshPlan.Name,
                        ["planPriceId"] = selectedPrice.Id,
                        ["agreedPrice"] = selectedPrice.Amount,
                        ["currency"] = selectedPrice.Currency,
                        ["billingCycle"] = selectedPrice.BillingCycle.ToString(),
                        ["endDate"] = newEndDate
                    },
                    EventKey: HistoryEventKeys.SubscriptionRenewedCurrentTerms,
                    ActionKey: HistoryActionKeys.Renew,
                    ModuleKey: HistoryModuleKeys.Subscriptions,
                    ResourceNameSnapshot: $"{tenant.Name} — {freshPlan.Name}",
                    Scope: HistoryScope.Platform,
                    TenantId: request.TenantId), saveChanges: true, ct: ct);
            }
            else
            {
                if (request.BillingCycle.HasValue && request.BillingCycle.Value != currentSub.BillingCycle)
                {
                    throw AppException.Conflict("Cannot change the billing cycle while keeping existing terms. Use 'Apply Current Plan Terms' instead.");
                }

                var newEndDate = CalculateEndDate(baseDate, currentSub.BillingCycle, request.CustomDays);

                var history = currentSub.RenewKeepingTerms(
                    newEndDate,
                    request.ExternalPaymentId,
                    currentUserService.UserId);

                context.TenantSubscriptionTermHistories.Add(history);
                await SubscriptionEntitlementSnapshotHelper.ArchiveToTermHistoryAsync(
                    context, currentSub.Id, history.Id, request.TenantId, now, ct);
                await context.SaveChangesAsync(ct);
                await featureCache.BumpTenantVersionAsync(request.TenantId, ct);

                var planName = !string.IsNullOrWhiteSpace(currentSub.PlanNameSnapshot)
                    ? currentSub.PlanNameSnapshot
                    : currentSub.Plan.Name;

                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: "Subscription.RenewedKeepingTerms",
                    EntityType: "TenantSubscription",
                    EntityId: currentSub.Id.ToString(),
                    NewValues: new Dictionary<string, object?>
                    {
                        ["tenantId"] = request.TenantId,
                        ["planId"] = currentSub.PlanId,
                        ["planName"] = planName,
                        ["agreedPrice"] = currentSub.AgreedPrice,
                        ["currency"] = currentSub.Currency,
                        ["billingCycle"] = currentSub.BillingCycle.ToString(),
                        ["endDate"] = newEndDate
                    },
                    EventKey: HistoryEventKeys.SubscriptionRenewedKeepingTerms,
                    ActionKey: HistoryActionKeys.Renew,
                    ModuleKey: HistoryModuleKeys.Subscriptions,
                    ResourceNameSnapshot: $"{tenant.Name} — {planName}",
                    Scope: HistoryScope.Platform,
                    TenantId: request.TenantId), saveChanges: true, ct: ct);
            }

            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }

    private static DateTime CalculateEndDate(DateTime baseDate, BillingCycle cycle, int? customDays)
    {
        if (customDays.HasValue && customDays.Value > 0)
        {
            return baseDate.AddDays(customDays.Value);
        }

        return TenantSubscription.AddBillingCycle(baseDate, cycle);
    }
}
