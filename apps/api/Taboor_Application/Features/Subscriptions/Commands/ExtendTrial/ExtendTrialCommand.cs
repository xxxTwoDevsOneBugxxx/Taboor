using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Subscriptions.Commands.ExtendTrial;

public record ExtendTrialCommand(
    Guid SubscriptionId,
    int AdditionalDays,
    string Reason
) : IRequest;

public class ExtendTrialValidator : AbstractValidator<ExtendTrialCommand>
{
    public const int MinAdditionalDays = 1;
    public const int MaxAdditionalDays = 90;

    public ExtendTrialValidator()
    {
        RuleFor(x => x.SubscriptionId).NotEmpty();
        RuleFor(x => x.AdditionalDays)
            .InclusiveBetween(MinAdditionalDays, MaxAdditionalDays)
            .WithMessage($"Trial extension must be between {MinAdditionalDays} and {MaxAdditionalDays} days.");
        RuleFor(x => x.Reason)
            .NotEmpty()
            .MinimumLength(3)
            .MaximumLength(500);
    }
}

public class ExtendTrialCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<ExtendTrialCommand>
{
    public async Task Handle(ExtendTrialCommand request, CancellationToken ct)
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
                throw AppException.Conflict("Cannot extend a trial for a deleted company.");
            }

            var now = DateTime.UtcNow;
            if (sub.Status != SubscriptionStatus.Trialing || sub.IsEffectivelyExpired(now))
            {
                throw AppException.Conflict("Only an active, non-expired trial subscription can be extended.");
            }

            var prevTrialEndsAt = sub.TrialEndsAt;
            var history = sub.ExtendTrial(request.AdditionalDays, request.Reason, currentUserService.UserId);
            context.TenantSubscriptionTermHistories.Add(history);

            var planName = !string.IsNullOrWhiteSpace(sub.PlanNameSnapshot)
                ? sub.PlanNameSnapshot
                : sub.Plan.Name;

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Subscription.TrialExtended",
                EntityType: "TenantSubscription",
                EntityId: sub.Id.ToString(),
                PreviousValues: new Dictionary<string, object?>
                {
                    ["trialEndsAt"] = prevTrialEndsAt
                },
                NewValues: new Dictionary<string, object?>
                {
                    ["additionalDays"] = request.AdditionalDays,
                    ["trialEndsAt"] = sub.TrialEndsAt,
                    ["reason"] = request.Reason
                },
                EventKey: HistoryEventKeys.TrialExtended,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Subscriptions,
                ResourceNameSnapshot: $"{sub.Tenant.Name} — {planName}",
                Scope: HistoryScope.Platform,
                TenantId: sub.TenantId,
                Reason: request.Reason), saveChanges: false, ct: ct);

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
