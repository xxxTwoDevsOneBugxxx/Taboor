using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Jobs.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Jobs.Queries.GetBillingJobsSummary;

public sealed record GetBillingJobsSummaryQuery(BillingEnvironment? Environment = null) : IRequest<BillingJobsSummaryDto>;

public sealed class GetBillingJobsSummaryQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBillingJobsSummaryQuery, BillingJobsSummaryDto>
{
    public async Task<BillingJobsSummaryDto> Handle(GetBillingJobsSummaryQuery request, CancellationToken ct)
    {
        var query = context.BillingScheduledJobs.AsNoTracking();
        if (request.Environment.HasValue)
            query = query.Where(j => j.Environment == request.Environment.Value);

        var counts = await query
            .GroupBy(j => j.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        int Get(BillingJobStatus s) => counts.FirstOrDefault(c => c.Status == s)?.Count ?? 0;

        return new BillingJobsSummaryDto(
            Get(BillingJobStatus.Scheduled),
            Get(BillingJobStatus.Pending),
            Get(BillingJobStatus.Running),
            Get(BillingJobStatus.Completed),
            Get(BillingJobStatus.Failed));
    }
}
