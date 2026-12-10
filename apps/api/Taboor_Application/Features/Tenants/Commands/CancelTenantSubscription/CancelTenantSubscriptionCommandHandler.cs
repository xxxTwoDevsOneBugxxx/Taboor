using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.CancelTenantSubscription;

/// <summary>
/// Handler for CancelTenantSubscriptionCommand.
/// Schedules ordinary subscription cancellation at the end of the current period,
/// preserving operational access until effective expiration and disabling future auto-renewal.
/// </summary>
public class CancelTenantSubscriptionCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    IFeatureCacheService featureCache)
    : IRequestHandler<CancelTenantSubscriptionCommand>
{
    public async Task Handle(CancelTenantSubscriptionCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            await TenantMembershipRules.LockTenantAsync(context, request.TenantId, ct);

            var tenant = await context.Tenants
                .AsNoTracking()
                .Where(t => t.Id == request.TenantId)
                .Select(t => new { t.Id, t.Name, t.IsDeleted })
                .FirstOrDefaultAsync(ct);

            if (tenant is null)
            {
                throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");
            }

            if (tenant.IsDeleted)
            {
                throw AppException.Conflict("Cannot cancel the subscription of a deleted company.");
            }

            var currentSub = await context.TenantSubscriptions
                .Include(s => s.Plan)
                .Where(s => s.TenantId == request.TenantId)
                .OrderByDescending(s => s.StartDate)
                .ThenByDescending(s => s.CreatedAt)
                .FirstOrDefaultAsync(ct);

            if (currentSub is null)
            {
                throw AppException.Conflict("Tenant does not have an active subscription to cancel.");
            }

            if (currentSub.Status == SubscriptionStatus.Canceled)
            {
                throw AppException.Conflict("Tenant's subscription is already canceled.");
            }

            var now = DateTime.UtcNow;
            if (currentSub.Status == SubscriptionStatus.Expired || currentSub.IsEffectivelyExpired(now))
            {
                throw AppException.Conflict("Subscription has already expired and cannot be canceled.");
            }

            if (currentSub.CancelAtPeriodEnd)
            {
                throw AppException.Conflict("Cancellation is already scheduled for the end of the current period.");
            }

            var prevAutoRenew = currentSub.AutoRenew;
            var history = currentSub.ScheduleCancellation(request.Reason!, currentUserService.UserId);
            context.TenantSubscriptionTermHistories.Add(history);

            var planName = !string.IsNullOrWhiteSpace(currentSub.PlanNameSnapshot)
                ? currentSub.PlanNameSnapshot
                : currentSub.Plan.Name;

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Subscription.CancellationScheduled",
                EntityType: "TenantSubscription",
                EntityId: currentSub.Id.ToString(),
                PreviousValues: new Dictionary<string, object?>
                {
                    ["cancelAtPeriodEnd"] = false,
                    ["autoRenew"] = prevAutoRenew
                },
                NewValues: new Dictionary<string, object?>
                {
                    ["cancelAtPeriodEnd"] = true,
                    ["autoRenew"] = false,
                    ["scheduledCancellationEffectiveAt"] = currentSub.ScheduledCancellationEffectiveAt,
                    ["reason"] = request.Reason
                },
                EventKey: HistoryEventKeys.SubscriptionCancellationScheduled,
                ActionKey: HistoryActionKeys.Cancel,
                ModuleKey: HistoryModuleKeys.Subscriptions,
                ResourceNameSnapshot: $"{tenant.Name} — {planName}",
                Scope: HistoryScope.Platform,
                TenantId: tenant.Id,
                Reason: request.Reason), saveChanges: false, ct: ct);

            await context.SaveChangesAsync(ct);
            await featureCache.BumpTenantVersionAsync(request.TenantId, ct);
            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }
}
