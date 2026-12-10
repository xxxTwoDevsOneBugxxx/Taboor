using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Subscriptions.DTOs;

namespace Taboor_Application.Features.Subscriptions.Queries.GetSubscriptionTermHistory;

public record GetSubscriptionTermHistoryQuery(Guid SubscriptionId)
    : IRequest<IReadOnlyList<SubscriptionTermHistoryDto>>;

public class GetSubscriptionTermHistoryQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetSubscriptionTermHistoryQuery, IReadOnlyList<SubscriptionTermHistoryDto>>
{
    public async Task<IReadOnlyList<SubscriptionTermHistoryDto>> Handle(
        GetSubscriptionTermHistoryQuery request,
        CancellationToken ct)
    {
        var exists = await context.TenantSubscriptions
            .AsNoTracking()
            .AnyAsync(s => s.Id == request.SubscriptionId, ct);

        if (!exists)
        {
            throw AppException.NotFound($"Subscription with ID ({request.SubscriptionId}) was not found.");
        }

        return await context.TenantSubscriptionTermHistories
            .AsNoTracking()
            .Where(h => h.TenantSubscriptionId == request.SubscriptionId)
            .OrderByDescending(h => h.SupersededAt)
            .Select(h => new SubscriptionTermHistoryDto(
                h.Id,
                h.TenantSubscriptionId,
                h.PlanId,
                !string.IsNullOrEmpty(h.PlanNameSnapshot)
                    ? h.PlanNameSnapshot
                    : context.Plans.Where(p => p.Id == h.PlanId).Select(p => p.Name).FirstOrDefault() ?? $"Plan #{h.PlanId}",
                h.PlanPriceId,
                h.AgreedPrice,
                h.Currency,
                h.BillingCycle,
                h.MaxBranches,
                h.MaxStaff,
                h.MaxStaffPerBranch,
                h.MaxServices,
                h.MaxServicesPerBranch,
                h.MaxCounters,
                h.MaxCountersPerBranch,
                h.MaxMonthlyTickets,
                h.MaxMonthlyAppointments,
                h.PeriodStartDate,
                h.PeriodEndDate,
                h.TermsCapturedAt,
                h.SupersededAt,
                h.ChangeType,
                h.ActorUserId,
                h.Reason,
                context.TenantSubscriptionTermFeatureEntitlements
                    .Where(e => e.TenantSubscriptionTermHistoryId == h.Id)
                    .Select(e => e.FeatureKey)
                    .ToList()))
            .ToListAsync(ct);
    }
}
