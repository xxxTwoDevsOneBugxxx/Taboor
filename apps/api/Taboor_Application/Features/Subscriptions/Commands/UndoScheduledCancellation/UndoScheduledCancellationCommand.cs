using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Subscriptions.Commands.UndoScheduledCancellation;

public record UndoScheduledCancellationCommand(
    Guid SubscriptionId,
    bool? RestoreAutoRenew = null
) : IRequest;

public class UndoScheduledCancellationValidator : AbstractValidator<UndoScheduledCancellationCommand>
{
    public UndoScheduledCancellationValidator()
    {
        RuleFor(x => x.SubscriptionId).NotEmpty();
    }
}

public class UndoScheduledCancellationCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    IFeatureCacheService featureCache)
    : IRequestHandler<UndoScheduledCancellationCommand>
{
    public async Task Handle(UndoScheduledCancellationCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var subMeta = await context.TenantSubscriptions
                .AsNoTracking()
                .Where(s => s.Id == request.SubscriptionId)
                .Select(s => new { s.Id, s.TenantId })
                .FirstOrDefaultAsync(ct);

            if (subMeta is null)
            {
                throw AppException.NotFound($"Subscription with ID ({request.SubscriptionId}) was not found.");
            }

            await TenantMembershipRules.LockTenantAsync(context, subMeta.TenantId, ct);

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
                throw AppException.Conflict("Cannot undo cancellation for a deleted company.");
            }

            var now = DateTime.UtcNow;
            if (sub.Status == SubscriptionStatus.Canceled || sub.Status == SubscriptionStatus.Expired || sub.IsEffectivelyExpired(now))
            {
                throw AppException.Conflict("Cancellation has already taken effect or the subscription has expired. Create or renew a subscription instead.");
            }

            if (!sub.CancelAtPeriodEnd)
            {
                throw AppException.Conflict("This subscription does not have a scheduled cancellation to undo.");
            }

            var restoreAutoRenew = request.RestoreAutoRenew ?? (sub.Status == SubscriptionStatus.Active);
            var prevEffectiveAt = sub.ScheduledCancellationEffectiveAt;

            var history = sub.UndoScheduledCancellation(restoreAutoRenew, currentUserService.UserId);
            context.TenantSubscriptionTermHistories.Add(history);

            var planName = !string.IsNullOrWhiteSpace(sub.PlanNameSnapshot)
                ? sub.PlanNameSnapshot
                : sub.Plan.Name;

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Subscription.CancellationUndone",
                EntityType: "TenantSubscription",
                EntityId: sub.Id.ToString(),
                PreviousValues: new Dictionary<string, object?>
                {
                    ["cancelAtPeriodEnd"] = true,
                    ["scheduledCancellationEffectiveAt"] = prevEffectiveAt,
                    ["autoRenew"] = false
                },
                NewValues: new Dictionary<string, object?>
                {
                    ["cancelAtPeriodEnd"] = false,
                    ["autoRenew"] = sub.AutoRenew
                },
                EventKey: HistoryEventKeys.SubscriptionCancellationUndone,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Subscriptions,
                ResourceNameSnapshot: $"{sub.Tenant.Name} — {planName}",
                Scope: HistoryScope.Platform,
                TenantId: sub.TenantId), saveChanges: false, ct: ct);

            await context.SaveChangesAsync(ct);
            await featureCache.BumpTenantVersionAsync(sub.TenantId, ct);
            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }
}
