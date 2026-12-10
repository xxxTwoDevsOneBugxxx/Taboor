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
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.AssignTenantSubscription;

public record AssignTenantSubscriptionCommand(
    Guid TenantId,
    int PlanId,
    bool IsTrial = true,
    int? TrialDays = 14,
    BillingCycle? BillingCycle = null,
    Guid? PlanPriceId = null
) : IRequest<Guid>;

public class AssignTenantSubscriptionValidator : AbstractValidator<AssignTenantSubscriptionCommand>
{
    public AssignTenantSubscriptionValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty().WithMessage("Tenant ID is required.");
        RuleFor(x => x.PlanId).GreaterThan(0).WithMessage("A valid plan is required.");
        RuleFor(x => x.TrialDays)
            .InclusiveBetween(1, 365).WithMessage("Trial days must be between 1 and 365.")
            .When(x => x.IsTrial && x.TrialDays.HasValue);
        RuleFor(x => x.BillingCycle)
            .IsInEnum().WithMessage("Invalid billing cycle.")
            .When(x => !x.IsTrial && x.BillingCycle.HasValue);
    }
}

public class AssignTenantSubscriptionCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    IFeatureRegistry featureRegistry,
    IFeatureCacheService featureCache)
    : IRequestHandler<AssignTenantSubscriptionCommand, Guid>
{
    public async Task<Guid> Handle(AssignTenantSubscriptionCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            await TenantMembershipRules.LockTenantAsync(context, request.TenantId, ct);

            var tenant = await context.Tenants.FirstOrDefaultAsync(t => t.Id == request.TenantId, ct);
            if (tenant is null)
            {
                throw AppException.NotFound($"Tenant with ID ({request.TenantId}) was not found.");
            }

            if (tenant.IsDeleted)
            {
                throw AppException.Conflict("Cannot assign a subscription to a deleted company.");
            }

            var now = DateTime.UtcNow;

            var existingActiveOrTrial = await context.TenantSubscriptions
                .Where(s => s.TenantId == tenant.Id && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trialing))
                .ToListAsync(ct);

            foreach (var existing in existingActiveOrTrial)
            {
                if (!existing.IsEffectivelyExpired(now))
                {
                    throw AppException.Conflict("This company already has an active or trialing subscription. Use Change Plan instead.");
                }

                // Reconcile stale expired subscription before creating a new one
                var expireHistory = existing.Expire(currentUserService.UserId);
                context.TenantSubscriptionTermHistories.Add(expireHistory);
            }

            if (request.IsTrial)
            {
                var hasUsedTrial = await context.TenantSubscriptions.AnyAsync(
                    s => s.TenantId == tenant.Id && (s.WasTrial || s.TrialEndsAt != null || s.Status == SubscriptionStatus.Trialing),
                    ct);
                if (hasUsedTrial)
                {
                    throw AppException.Conflict("This company has already used its initial free trial.");
                }
            }

            await context.Plans
                .Where(p => p.Id == request.PlanId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ConcurrencyStamp, p => p.ConcurrencyStamp), ct);

            var plan = await context.Plans
                .Include(p => p.Prices)
                .FirstOrDefaultAsync(p => p.Id == request.PlanId, ct);
            if (plan is null)
            {
                throw AppException.NotFound($"Plan with ID ({request.PlanId}) was not found.");
            }

            var selectedPrice = PlanPricingResolver.ResolveActivePrice(plan, request.PlanPriceId, request.BillingCycle);

            TenantSubscription subscription;
            if (request.IsTrial)
            {
                subscription = TenantSubscription.CreateTrial(
                    tenant.Id,
                    plan.Id,
                    selectedPrice.Id,
                    selectedPrice.Amount,
                    selectedPrice.Currency,
                    selectedPrice.BillingCycle,
                    plan.GetLimits(),
                    request.TrialDays ?? 14,
                    planNameSnapshot: plan.Name,
                    actorUserId: currentUserService.UserId);
            }
            else
            {
                var endDate = TenantSubscription.AddBillingCycle(now, selectedPrice.BillingCycle);
                subscription = TenantSubscription.CreateActive(
                    tenant.Id,
                    plan.Id,
                    selectedPrice.Id,
                    selectedPrice.Amount,
                    selectedPrice.Currency,
                    selectedPrice.BillingCycle,
                    plan.GetLimits(),
                    now,
                    endDate,
                    planNameSnapshot: plan.Name,
                    actorUserId: currentUserService.UserId);
            }

            context.TenantSubscriptions.Add(subscription);
            await SubscriptionEntitlementSnapshotHelper.CaptureFromPlanAsync(
                context, featureRegistry, subscription.Id, tenant.Id, plan.Id, now, ct);
            await featureCache.BumpTenantVersionAsync(tenant.Id, ct);

            // If company was Pending solely awaiting subscription and already has an eligible active owner, activate it
            if (tenant.Status == TenantStatus.Pending)
            {
                var hasActiveOwner = await context.TenantMembers.AnyAsync(
                    m => m.TenantId == tenant.Id
                         && m.IsActive
                         && m.Role == TenantRole.Owner
                         && !m.User.IsDeleted
                         && (!m.User.IsBlocked || (m.User.BlockedUntil.HasValue && m.User.BlockedUntil <= now))
                         && m.User.IsActivated,
                    ct);
                if (hasActiveOwner)
                {
                    tenant.Activate();
                }
            }

            try
            {
                await context.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                throw AppException.Conflict("This company already has an active or trialing subscription.");
            }

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: request.IsTrial ? "Subscription.TrialCreated" : "Subscription.Created",
                EntityType: "TenantSubscription",
                EntityId: subscription.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["planId"] = plan.Id,
                    ["planName"] = plan.Name,
                    ["planPriceId"] = selectedPrice.Id,
                    ["agreedPrice"] = subscription.AgreedPrice,
                    ["currency"] = subscription.Currency,
                    ["billingCycle"] = subscription.BillingCycle.ToString(),
                    ["status"] = subscription.Status.ToString(),
                    ["startDate"] = subscription.StartDate,
                    ["endDate"] = subscription.EndDate,
                    ["trialEndsAt"] = subscription.TrialEndsAt
                },
                EventKey: request.IsTrial ? HistoryEventKeys.TrialCreated : HistoryEventKeys.SubscriptionCreated,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Subscriptions,
                ResourceNameSnapshot: $"{tenant.Name} — {plan.Name}",
                Scope: HistoryScope.Platform,
                TenantId: tenant.Id), saveChanges: true, ct: ct);

            await transaction.CommitAsync(ct);
            return subscription.Id;
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }
}
