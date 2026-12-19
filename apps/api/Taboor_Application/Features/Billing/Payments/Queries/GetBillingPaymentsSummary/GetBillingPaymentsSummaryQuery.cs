using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Payments.Queries.GetBillingPaymentsSummary;

public sealed record BillingPaymentsSummaryDto(
    BillingEnvironment Environment,
    string Currency,
    int SucceededCount,
    int PendingOrUnknownCount,
    int FailedCount,
    decimal GrossCollected);

public sealed record GetBillingPaymentsSummaryQuery(
    BillingEnvironment? Environment = null,
    string? Currency = null) : IRequest<BillingPaymentsSummaryDto>;

public sealed class GetBillingPaymentsSummaryQueryHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService)
    : IRequestHandler<GetBillingPaymentsSummaryQuery, BillingPaymentsSummaryDto>
{
    public async Task<BillingPaymentsSummaryDto> Handle(GetBillingPaymentsSummaryQuery request, CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var env = request.Environment ?? settings.ActiveEnvironment;
        var currency = BillingMoney.NormalizeCurrency(request.Currency ?? settings.DefaultCurrency);

        var baseQuery = context.BillingPayments
            .AsNoTracking()
            .Where(p => p.Environment == env && p.Currency == currency);

        var succeededCount = await baseQuery.CountAsync(
            p => p.Status == PaymentStatus.Succeeded
                || p.Status == PaymentStatus.PartiallyRefunded
                || p.Status == PaymentStatus.Refunded,
            ct);

        var pendingOrUnknownCount = await baseQuery.CountAsync(
            p => p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.Unknown,
            ct);

        var failedCount = await baseQuery.CountAsync(
            p => p.Status == PaymentStatus.Failed,
            ct);

        var grossCollected = await baseQuery
            .Where(p => p.WorkflowType != BillingWorkflowType.Complimentary
                && p.WorkflowType != BillingWorkflowType.FreePlan
                && (p.Status == PaymentStatus.Succeeded
                    || p.Status == PaymentStatus.PartiallyRefunded
                    || p.Status == PaymentStatus.Refunded))
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

        return new BillingPaymentsSummaryDto(
            env,
            currency,
            succeededCount,
            pendingOrUnknownCount,
            failedCount,
            BillingMoney.Round(grossCollected));
    }
}
