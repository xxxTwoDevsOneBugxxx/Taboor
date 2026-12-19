using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Reconciliation.Queries.GetReconciliationSummary;

public sealed record ReconciliationSummaryDto(
    BillingEnvironment Environment,
    int TotalRuns,
    int OpenDiscrepancies,
    int ResolvedDiscrepancies,
    int TotalChecked);

public sealed record GetReconciliationSummaryQuery(
    BillingEnvironment? Environment = null) : IRequest<ReconciliationSummaryDto>;

public sealed class GetReconciliationSummaryQueryHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService)
    : IRequestHandler<GetReconciliationSummaryQuery, ReconciliationSummaryDto>
{
    public async Task<ReconciliationSummaryDto> Handle(GetReconciliationSummaryQuery request, CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var env = request.Environment ?? settings.ActiveEnvironment;

        var runsQuery = context.ReconciliationRuns
            .AsNoTracking()
            .Where(r => r.Environment == env);

        var totalRuns = await runsQuery.CountAsync(ct);
        var totalChecked = await runsQuery.SumAsync(r => (int?)r.TotalChecked, ct) ?? 0;

        var discQuery = context.ReconciliationDiscrepancies
            .AsNoTracking()
            .Where(d => d.Environment == env);

        var openCount = await discQuery.CountAsync(d => d.Status == ReconciliationDiscrepancyStatus.Open, ct);
        var resolvedCount = await discQuery.CountAsync(
            d => d.Status == ReconciliationDiscrepancyStatus.Resolved
                || d.Status == ReconciliationDiscrepancyStatus.Dismissed,
            ct);

        return new ReconciliationSummaryDto(
            env,
            totalRuns,
            openCount,
            resolvedCount,
            totalChecked);
    }
}
