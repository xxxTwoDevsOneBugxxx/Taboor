using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Refunds.Queries.GetBillingRefundsSummary;

public sealed record BillingRefundsSummaryDto(
    BillingEnvironment Environment,
    string Currency,
    int ConfirmedCount,
    int UnresolvedCount,
    int FailedCount,
    decimal ConfirmedAmount);

public sealed record GetBillingRefundsSummaryQuery(
    BillingEnvironment? Environment = null,
    string? Currency = null) : IRequest<BillingRefundsSummaryDto>;

public sealed class GetBillingRefundsSummaryQueryHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService)
    : IRequestHandler<GetBillingRefundsSummaryQuery, BillingRefundsSummaryDto>
{
    public async Task<BillingRefundsSummaryDto> Handle(GetBillingRefundsSummaryQuery request, CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var env = request.Environment ?? settings.ActiveEnvironment;
        var currency = BillingMoney.NormalizeCurrency(request.Currency ?? settings.DefaultCurrency);

        var baseQuery = context.BillingRefunds
            .AsNoTracking()
            .Where(r => r.Environment == env && r.Currency == currency);

        var confirmedCount = await baseQuery.CountAsync(r => r.Status == RefundStatus.Confirmed, ct);
        var unresolvedCount = await baseQuery.CountAsync(
            r => r.Status == RefundStatus.Requested
                || r.Status == RefundStatus.Pending
                || r.Status == RefundStatus.Unknown,
            ct);
        var failedCount = await baseQuery.CountAsync(r => r.Status == RefundStatus.Failed, ct);
        var confirmedAmount = await baseQuery
            .Where(r => r.Status == RefundStatus.Confirmed)
            .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;

        return new BillingRefundsSummaryDto(
            env,
            currency,
            confirmedCount,
            unresolvedCount,
            failedCount,
            BillingMoney.Round(confirmedAmount));
    }
}
