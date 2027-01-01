using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoicesSummary;

public sealed record BillingInvoicesSummaryDto(
    BillingEnvironment Environment,
    string Currency,
    int TotalCount,
    int PaidCount,
    int UnpaidOrPartialCount,
    decimal OutstandingTotal);

public sealed record GetBillingInvoicesSummaryQuery(
    BillingEnvironment? Environment = null,
    string? Currency = null) : IRequest<BillingInvoicesSummaryDto>;

public sealed class GetBillingInvoicesSummaryQueryHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService)
    : IRequestHandler<GetBillingInvoicesSummaryQuery, BillingInvoicesSummaryDto>
{
    public async Task<BillingInvoicesSummaryDto> Handle(GetBillingInvoicesSummaryQuery request, CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var env = request.Environment ?? settings.ActiveEnvironment;
        var currency = BillingMoney.NormalizeCurrency(request.Currency ?? settings.DefaultCurrency);

        var baseQuery = context.BillingInvoices
            .AsNoTracking()
            .Where(i => i.Environment == env && i.Currency == currency);

        var totalCount = await baseQuery.CountAsync(ct);
        var paidCount = await baseQuery.CountAsync(i => i.Status == InvoiceStatus.Paid, ct);
        var unpaidOrPartialCount = await baseQuery.CountAsync(
            i => i.Status == InvoiceStatus.Unpaid
                || i.Status == InvoiceStatus.PartiallyPaid
                || i.Status == InvoiceStatus.Overdue,
            ct);
        var outstandingTotal = await baseQuery
            .Where(i => i.Status == InvoiceStatus.Unpaid
                || i.Status == InvoiceStatus.PartiallyPaid
                || i.Status == InvoiceStatus.Overdue)
            .SumAsync(i => (decimal?)i.OutstandingBalance, ct) ?? 0m;

        return new BillingInvoicesSummaryDto(
            env,
            currency,
            totalCount,
            paidCount,
            unpaidOrPartialCount,
            BillingMoney.Round(outstandingTotal));
    }
}
