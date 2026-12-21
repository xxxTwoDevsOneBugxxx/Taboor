using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Disputes.Queries.GetPaymentDisputesSummary;

public sealed record PaymentDisputesSummaryDto(
    BillingEnvironment Environment,
    string Currency,
    int OpenCount,
    int WonCount,
    int LostCount,
    decimal TotalFees);

public sealed record GetPaymentDisputesSummaryQuery(
    BillingEnvironment? Environment = null,
    string? Currency = null) : IRequest<PaymentDisputesSummaryDto>;

public sealed class GetPaymentDisputesSummaryQueryHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService)
    : IRequestHandler<GetPaymentDisputesSummaryQuery, PaymentDisputesSummaryDto>
{
    public async Task<PaymentDisputesSummaryDto> Handle(GetPaymentDisputesSummaryQuery request, CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var env = request.Environment ?? settings.ActiveEnvironment;
        var currency = BillingMoney.NormalizeCurrency(request.Currency ?? settings.DefaultCurrency);

        var baseQuery = context.PaymentDisputes
            .AsNoTracking()
            .Where(d => d.Environment == env && d.Currency == currency);

        var openCount = await baseQuery.CountAsync(
            d => d.Status == DisputeStatus.Opened || d.Status == DisputeStatus.UnderReview,
            ct);
        var wonCount = await baseQuery.CountAsync(d => d.Status == DisputeStatus.Won, ct);
        var lostCount = await baseQuery.CountAsync(d => d.Status == DisputeStatus.Lost, ct);
        var totalFees = await baseQuery.SumAsync(d => (decimal?)d.ChargebackFeeAmount, ct) ?? 0m;

        return new PaymentDisputesSummaryDto(
            env,
            currency,
            openCount,
            wonCount,
            lostCount,
            BillingMoney.Round(totalFees));
    }
}
