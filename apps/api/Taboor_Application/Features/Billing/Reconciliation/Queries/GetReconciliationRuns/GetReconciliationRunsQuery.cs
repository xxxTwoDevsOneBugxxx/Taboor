using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Billing.Reconciliation.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Reconciliation.Queries.GetReconciliationRuns;

public sealed record GetReconciliationRunsQuery(
    int PageNumber = 1,
    int PageSize = 20,
    BillingEnvironment? Environment = null) : IRequest<PagedResult<ReconciliationRunDto>>;

public sealed class GetReconciliationRunsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetReconciliationRunsQuery, PagedResult<ReconciliationRunDto>>
{
    public async Task<PagedResult<ReconciliationRunDto>> Handle(GetReconciliationRunsQuery request, CancellationToken ct)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 50);

        var query = context.ReconciliationRuns.AsNoTracking();
        if (request.Environment.HasValue) query = query.Where(r => r.Environment == request.Environment.Value);

        var total = await query.CountAsync(ct);
        var runs = await query
            .Include(r => r.Discrepancies)
            .OrderByDescending(r => r.StartedAtUtc)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = runs.Select(run => new ReconciliationRunDto(
            run.Id, run.Environment, run.ProviderKey, run.PeriodStartUtc, run.PeriodEndUtc,
            run.TotalChecked, run.DiscrepanciesFound, run.StartedAtUtc, run.CompletedAtUtc,
            run.Discrepancies.Select(d => new ReconciliationDiscrepancyDto(
                d.Id, d.TenantId, d.PaymentId, d.Environment, d.ProviderKey, d.ExternalTransactionId,
                d.DiscrepancyType, d.Status, d.ExpectedAmount, d.ObservedAmount, d.Currency,
                d.Summary, d.ResolutionNotes, d.CreatedAtUtc, d.ResolvedAtUtc)).ToList())).ToList();

        return new PagedResult<ReconciliationRunDto>(items, total, pageNumber, pageSize);
    }
}
