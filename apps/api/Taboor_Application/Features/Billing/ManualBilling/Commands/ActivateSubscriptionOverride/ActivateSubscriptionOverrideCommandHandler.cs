using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.ManualBilling.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Billing.ManualBilling.Commands.ActivateSubscriptionOverride;

public sealed class ActivateSubscriptionOverrideCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<ActivateSubscriptionOverrideCommand, ActivationOverrideResultDto>
{
    public async Task<ActivationOverrideResultDto> Handle(
        ActivateSubscriptionOverrideCommand request,
        CancellationToken ct)
    {
        await BillingLockHelper.LockSubscriptionAsync(context, request.SubscriptionId, ct);

        var subscription = await context.TenantSubscriptions
            .FirstOrDefaultAsync(s => s.Id == request.SubscriptionId, ct)
            ?? throw AppException.NotFound("Subscription was not found.");

        var history = subscription.ActivateByOverride(request.Reason, currentUserService.UserId);
        context.TenantSubscriptionTermHistories.Add(history);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingSubscriptionActivationOverridden,
                EntityType: "TenantSubscription",
                EntityId: subscription.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["Reason"] = request.Reason.Trim(),
                    ["EndDateUtc"] = subscription.EndDate
                },
                EventKey: HistoryEventKeys.BillingSubscriptionActivationOverridden,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: subscription.Id.ToString(),
                Scope: HistoryScope.Platform,
                TenantId: subscription.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);

        return new ActivationOverrideResultDto(
            subscription.Id,
            subscription.TenantId,
            subscription.Status.ToString(),
            subscription.EndDate,
            request.Reason.Trim());
    }
}
