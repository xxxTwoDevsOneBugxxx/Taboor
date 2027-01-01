using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Subscriptions.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Subscriptions.Queries.GetSubscriptionsSummary;

public record GetSubscriptionsSummaryQuery : IRequest<PlatformSubscriptionsSummaryDto>;

public class GetSubscriptionsSummaryQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetSubscriptionsSummaryQuery, PlatformSubscriptionsSummaryDto>
{
    public async Task<PlatformSubscriptionsSummaryDto> Handle(
        GetSubscriptionsSummaryQuery request,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var sevenDays = now.AddDays(7);

        var stats = await context.TenantSubscriptions
            .AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new PlatformSubscriptionsSummaryDto(
                g.Count(),
                g.Count(s => s.Status == SubscriptionStatus.Active && s.EndDate >= now),
                g.Count(s => s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now),
                g.Count(s =>
                    (s.Status == SubscriptionStatus.Active && s.EndDate >= now && s.EndDate <= sevenDays) ||
                    (s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now && s.TrialEndsAt.Value <= sevenDays)),
                g.Count(s =>
                    s.Status == SubscriptionStatus.Expired ||
                    (s.Status == SubscriptionStatus.Active && s.EndDate < now) ||
                    (s.Status == SubscriptionStatus.Trialing && (!s.TrialEndsAt.HasValue || s.TrialEndsAt.Value < now))),
                g.Count(s => s.Status == SubscriptionStatus.Canceled),
                g.Count(s => s.Status == SubscriptionStatus.PastDue)))
            .FirstOrDefaultAsync(ct);

        return stats ?? new PlatformSubscriptionsSummaryDto(0, 0, 0, 0, 0, 0, 0);
    }
}
