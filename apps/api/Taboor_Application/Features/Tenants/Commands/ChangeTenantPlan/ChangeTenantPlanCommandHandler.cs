using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Plans.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.ChangeTenantPlan;

/// <summary>
/// Handler for ChangeTenantPlanCommand.
/// Captures a new commercial snapshot from the target Plan + PlanPrice and preserves prior terms in history.
/// </summary>
public class ChangeTenantPlanCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<ChangeTenantPlanCommand>
{
    public async Task Handle(ChangeTenantPlanCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var tenant = await context.Tenants
                .FirstOrDefaultAsync(t => t.Id == request.TenantId, ct);

            if (tenant is null)
            {
                throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");
            }

            // Lock target Plan row against concurrent DeletePlan/DeactivatePlan/UpdatePlan
            await context.Plans
                .Where(p => p.Id == request.NewPlanId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ConcurrencyStamp, p => p.ConcurrencyStamp), ct);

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

            var currentSub = await context.TenantSubscriptions
                .Include(s => s.Plan)
                .Where(s => s.TenantId == request.TenantId)
                .OrderByDescending(s => s.StartDate)
                .ThenByDescending(s => s.CreatedAt)
                .FirstOrDefaultAsync(ct);

            var now = DateTime.UtcNow;

            if (currentSub is not null &&
                currentSub.PlanId == newPlan.Id &&
                currentSub.PlanPriceId == selectedPrice.Id &&
                currentSub.Status == SubscriptionStatus.Active &&
                currentSub.EndDate > now)
            {
                throw AppException.Conflict($"Tenant is already actively subscribed to '{newPlan.Name}' ({selectedPrice.BillingCycle}). Use renewal to extend the period.");
            }

            DateTime newEndDate;
            if (request.CustomDays.HasValue && request.CustomDays.Value > 0)
            {
                newEndDate = now.AddDays(request.CustomDays.Value);
            }
            else if (selectedPrice.BillingCycle == BillingCycle.Yearly)
            {
                newEndDate = now.AddYears(1);
            }
            else
            {
                newEndDate = now.AddMonths(1);
            }

            var newLimits = newPlan.GetLimits();
            int? previousPlanId = currentSub?.PlanId;
            decimal? previousPrice = currentSub?.AgreedPrice;

            if (currentSub is not null &&
                currentSub.Status != SubscriptionStatus.Canceled &&
                currentSub.Status != SubscriptionStatus.Expired)
            {
                var history = currentSub.ChangePlan(
                    newPlan.Id,
                    selectedPrice.Id,
                    selectedPrice.Amount,
                    selectedPrice.Currency,
                    selectedPrice.BillingCycle,
                    newLimits,
                    newEndDate,
                    currentUserService.UserId);

                context.TenantSubscriptionTermHistories.Add(history);
            }
            else
            {
                var activeSubscription = TenantSubscription.CreateActive(
                    tenant.Id,
                    newPlan.Id,
                    selectedPrice.Id,
                    selectedPrice.Amount,
                    selectedPrice.Currency,
                    selectedPrice.BillingCycle,
                    newLimits,
                    startDate: now,
                    endDate: newEndDate,
                    externalSubscriptionId: null,
                    autoRenew: true);

                context.TenantSubscriptions.Add(activeSubscription);
            }

            await context.SaveChangesAsync(ct);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Subscription.PlanChanged",
                EntityType: "Plan",
                EntityId: newPlan.Id.ToString(),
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
                    ["planPriceId"] = selectedPrice.Id,
                    ["agreedPrice"] = selectedPrice.Amount,
                    ["currency"] = selectedPrice.Currency,
                    ["billingCycle"] = selectedPrice.BillingCycle.ToString(),
                    ["endDate"] = newEndDate
                },
                EventKey: "subscriptions.plan_changed",
                ActionKey: "update",
                ModuleKey: "subscriptions",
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
