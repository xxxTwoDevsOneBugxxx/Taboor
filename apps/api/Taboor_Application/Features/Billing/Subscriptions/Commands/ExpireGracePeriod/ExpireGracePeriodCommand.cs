using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Common;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Billing.Subscriptions.Commands.ExpireGracePeriod;

public sealed record ExpireGracePeriodCommand(Guid SubscriptionId, DateTime? AsOfUtc = null) : IRequest<string>;

public sealed class ExpireGracePeriodCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService)
    : IRequestHandler<ExpireGracePeriodCommand, string>
{
    public async Task<string> Handle(ExpireGracePeriodCommand request, CancellationToken ct)
    {
        await BillingLockHelper.LockSubscriptionAsync(context, request.SubscriptionId, ct);

        var sub = await context.TenantSubscriptions
            .FirstOrDefaultAsync(s => s.Id == request.SubscriptionId, ct)
            ?? throw AppException.NotFound("Subscription was not found.");

        if (sub.Status == SubscriptionStatus.Expired)
            return sub.Status.ToString();

        if (sub.Status != SubscriptionStatus.PastDue)
            throw AppException.Conflict($"Only PastDue subscriptions can expire from grace period (current: '{sub.Status}').");

        var now = request.AsOfUtc ?? DateTime.UtcNow;
        if (sub.GracePeriodEndsAtUtc.HasValue && sub.GracePeriodEndsAtUtc.Value > now)
            throw AppException.Conflict("Grace period has not elapsed yet.");

        var history = sub.Expire(currentUserService.UserId);
        context.TenantSubscriptionTermHistories.Add(history);
        await context.SaveChangesAsync(ct);

        return sub.Status.ToString();
    }
}
