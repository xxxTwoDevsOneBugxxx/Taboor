using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Billing.Jobs.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Jobs.Queries.GetBillingJobs;

public sealed record GetBillingJobsQuery(
    int PageNumber = 1,
    int PageSize = 20,
    BillingJobStatus? Status = null,
    BillingJobType? JobType = null,
    BillingEnvironment? Environment = null) : IRequest<PagedResult<BillingScheduledJobDto>>;

public sealed class GetBillingJobsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBillingJobsQuery, PagedResult<BillingScheduledJobDto>>
{
    public async Task<PagedResult<BillingScheduledJobDto>> Handle(GetBillingJobsQuery request, CancellationToken ct)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = context.BillingScheduledJobs.AsNoTracking();
        if (request.Status.HasValue) query = query.Where(j => j.Status == request.Status.Value);
        if (request.JobType.HasValue) query = query.Where(j => j.JobType == request.JobType.Value);
        if (request.Environment.HasValue) query = query.Where(j => j.Environment == request.Environment.Value);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(j => j.CreatedAtUtc)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(j => new BillingScheduledJobDto(
                j.Id, j.JobType, j.TargetEntityId, j.TenantId, j.Environment, j.Status,
                j.IdempotencyKey, j.ScheduledForUtc, j.AttemptCount, j.MaxAttempts,
                j.NextRetryAtUtc, j.LastErrorSafe, j.CompletedAtUtc, j.CreatedAtUtc))
            .ToListAsync(ct);

        return new PagedResult<BillingScheduledJobDto>(items, total, pageNumber, pageSize);
    }
}
