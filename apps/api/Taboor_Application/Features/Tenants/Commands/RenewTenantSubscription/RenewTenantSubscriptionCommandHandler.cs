using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Plans.Common;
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
    IAuditLogService auditLogService)
    : IRequestHandler<RenewTenantSubscriptionCommand>
{
    public async Task Handle(RenewTenantSubscriptionCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var tenantExists = await context.Tenants
                .AnyAsync(t => t.Id == request.TenantId, ct);

            if (!tenantExists)
            {
                throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");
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

            var now = DateTime.UtcNow;
            var baseDate = currentSub.EndDate > now ? currentSub.EndDate : now;

            if (request.RenewalMode == RenewalMode.ApplyCurrentPlanTerms)
            {
                // Lock plan row to ensure atomic snapshot capture against concurrent Plan/PlanPrice edits
                await context.Plans
                    .Where(p => p.Id == currentSub.PlanId)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.ConcurrencyStamp, p => p.ConcurrencyStamp), ct);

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
                    currentUserService.UserId);

                context.TenantSubscriptionTermHistories.Add(history);
                await context.SaveChangesAsync(ct);

                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: "Subscription.RenewedWithCurrentTerms",
                    EntityType: "Plan",
                    EntityId: freshPlan.Id.ToString(),
                    PreviousValues: new Dictionary<string, object?>
                    {
                        ["tenantId"] = request.TenantId,
                        ["agreedPrice"] = prevPrice,
                        ["billingCycle"] = prevCycle.ToString()
                    },
                    NewValues: new Dictionary<string, object?>
                    {
                        ["tenantId"] = request.TenantId,
                        ["planPriceId"] = selectedPrice.Id,
                        ["agreedPrice"] = selectedPrice.Amount,
                        ["currency"] = selectedPrice.Currency,
                        ["billingCycle"] = selectedPrice.BillingCycle.ToString(),
                        ["endDate"] = newEndDate
                    },
                    EventKey: "subscriptions.renewed_current_terms",
                    ActionKey: "renew",
                    ModuleKey: "subscriptions",
                    ResourceNameSnapshot: freshPlan.Name,
                    Scope: HistoryScope.Platform,
                    TenantId: request.TenantId), saveChanges: true, ct: ct);
            }
            else
            {
                // KeepExistingTerms: preserves original agreed price, currency, cycle, and limits even on inactive plans
                var effectiveCycle = request.BillingCycle ?? currentSub.BillingCycle;
                var newEndDate = CalculateEndDate(baseDate, effectiveCycle, request.CustomDays);

                currentSub.RenewKeepingTerms(newEndDate, request.ExternalPaymentId);
                await context.SaveChangesAsync(ct);

                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: "Subscription.RenewedKeepingTerms",
                    EntityType: "Plan",
                    EntityId: currentSub.PlanId.ToString(),
                    NewValues: new Dictionary<string, object?>
                    {
                        ["tenantId"] = request.TenantId,
                        ["agreedPrice"] = currentSub.AgreedPrice,
                        ["currency"] = currentSub.Currency,
                        ["billingCycle"] = currentSub.BillingCycle.ToString(),
                        ["endDate"] = newEndDate
                    },
                    EventKey: "subscriptions.renewed_keeping_terms",
                    ActionKey: "renew",
                    ModuleKey: "subscriptions",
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

        return cycle == BillingCycle.Yearly
            ? baseDate.AddYears(1)
            : baseDate.AddMonths(1);
    }
}
