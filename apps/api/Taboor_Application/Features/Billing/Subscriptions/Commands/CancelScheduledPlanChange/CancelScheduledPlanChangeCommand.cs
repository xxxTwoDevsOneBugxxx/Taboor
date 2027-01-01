using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Subscriptions.Commands.CancelScheduledPlanChange;

public sealed record CancelScheduledPlanChangeCommand(Guid SubscriptionId) : IRequest;

public sealed class CancelScheduledPlanChangeCommandHandler(IApplicationDbContext context)
    : IRequestHandler<CancelScheduledPlanChangeCommand>
{
    public async Task Handle(CancelScheduledPlanChangeCommand request, CancellationToken ct)
    {
        var pending = await context.ScheduledPlanChanges
            .Where(s => s.TenantSubscriptionId == request.SubscriptionId && s.Status == ScheduledPlanChangeStatus.Pending)
            .ToListAsync(ct);

        if (pending.Count == 0)
            throw AppException.NotFound("No pending scheduled plan change was found.");

        foreach (var item in pending)
            item.Cancel();

        await context.SaveChangesAsync(ct);
    }
}
