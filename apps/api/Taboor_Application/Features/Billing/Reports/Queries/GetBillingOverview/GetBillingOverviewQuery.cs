using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Reports.Queries.GetBillingOverview;

public sealed record BillingMethodBreakdownDto(string MethodKey, int Count, decimal Amount);

public sealed record BillingOverviewDto(
    BillingEnvironment Environment,
    string Currency,
    decimal GrossCollections,
    decimal RefundsTotal,
    decimal NetCollections,
    decimal OutstandingReceivables,
    int OverdueInvoicesCount,
    int FailedPaymentsCount,
    int SucceededPaymentsCount,
    decimal PaymentSuccessRatePercent,
    int UpcomingRenewalsCount,
    int OpenDisputesCount,
    int OpenReconciliationDiscrepanciesCount,
    IReadOnlyList<BillingMethodBreakdownDto> MethodBreakdown);

public sealed record GetBillingOverviewQuery(
    BillingEnvironment? Environment = null,
    string? Currency = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    Guid? TenantId = null,
    int? PlanId = null,
    string? MethodKey = null) : IRequest<BillingOverviewDto>;

public sealed class GetBillingOverviewQueryHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService)
    : IRequestHandler<GetBillingOverviewQuery, BillingOverviewDto>
{
    public async Task<BillingOverviewDto> Handle(GetBillingOverviewQuery request, CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var env = request.Environment ?? settings.ActiveEnvironment;
        var currency = BillingMoney.NormalizeCurrency(request.Currency ?? settings.DefaultCurrency);
        var toUtc = request.ToUtc ?? DateTime.UtcNow;
        var fromUtc = request.FromUtc ?? toUtc.AddDays(-30);

        var basePayments = context.BillingPayments
            .AsNoTracking()
            .Where(p => p.Environment == env
                && p.Currency == currency
                && p.WorkflowType != BillingWorkflowType.Complimentary
                && p.WorkflowType != BillingWorkflowType.FreePlan);

        if (request.TenantId.HasValue)
            basePayments = basePayments.Where(p => p.TenantId == request.TenantId.Value);

        if (request.PlanId.HasValue)
            basePayments = basePayments.Where(p => p.TenantSubscription != null && p.TenantSubscription.PlanId == request.PlanId.Value);

        if (!string.IsNullOrWhiteSpace(request.MethodKey))
        {
            var mk = request.MethodKey.Trim();
            if (mk.StartsWith("Manual:", StringComparison.OrdinalIgnoreCase)
                && Enum.TryParse<ManualPaymentMethod>(mk["Manual:".Length..], true, out var manualMethod))
            {
                basePayments = basePayments.Where(p => p.ManualPaymentMethod == manualMethod);
            }
            else
            {
                var gw = mk.ToLowerInvariant();
                basePayments = basePayments.Where(p => p.ManualPaymentMethod == null && p.GatewayKey == gw);
            }
        }

        // H5 + M5: Attribute confirmed collections by PaidAtUtc (fallback CreatedAtUtc) using SQL aggregation.
        var succeededQuery = basePayments
            .Where(p => (p.Status == PaymentStatus.Succeeded
                    || p.Status == PaymentStatus.PartiallyRefunded
                    || p.Status == PaymentStatus.Refunded)
                && (p.PaidAtUtc ?? p.CreatedAtUtc) >= fromUtc
                && (p.PaidAtUtc ?? p.CreatedAtUtc) <= toUtc);

        var succeededTotals = await succeededQuery
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Count = g.Count(),
                Amount = g.Sum(x => x.Amount)
            })
            .FirstOrDefaultAsync(ct);

        var succeededCount = succeededTotals?.Count ?? 0;
        var grossCollections = BillingMoney.Round(succeededTotals?.Amount ?? 0m);

        var failedCount = await basePayments
            .Where(p => p.Status == PaymentStatus.Failed
                && (p.UpdatedAtUtc ?? p.CreatedAtUtc) >= fromUtc
                && (p.UpdatedAtUtc ?? p.CreatedAtUtc) <= toUtc)
            .CountAsync(ct);

        var totalTerminal = succeededCount + failedCount;
        var successRate = totalTerminal == 0
            ? 0m
            : decimal.Round((decimal)succeededCount / totalTerminal * 100m, 2, MidpointRounding.AwayFromZero);

        var refundsQuery = context.BillingRefunds
            .AsNoTracking()
            .Where(r => r.Environment == env
                && r.Currency == currency
                && r.Status == RefundStatus.Confirmed
                && r.ConfirmedAtUtc >= fromUtc
                && r.ConfirmedAtUtc <= toUtc);

        if (request.TenantId.HasValue)
            refundsQuery = refundsQuery.Where(r => r.TenantId == request.TenantId.Value);

        if (request.PlanId.HasValue)
            refundsQuery = refundsQuery.Where(r => r.Payment.TenantSubscription != null && r.Payment.TenantSubscription.PlanId == request.PlanId.Value);

        if (!string.IsNullOrWhiteSpace(request.MethodKey))
        {
            var mk = request.MethodKey.Trim();
            if (mk.StartsWith("Manual:", StringComparison.OrdinalIgnoreCase)
                && Enum.TryParse<ManualPaymentMethod>(mk["Manual:".Length..], true, out var manualMethod))
            {
                refundsQuery = refundsQuery.Where(r => r.Payment.ManualPaymentMethod == manualMethod);
            }
            else
            {
                var gw = mk.ToLowerInvariant();
                refundsQuery = refundsQuery.Where(r => r.Payment.ManualPaymentMethod == null && r.Payment.GatewayKey == gw);
            }
        }

        var refundsTotal = BillingMoney.Round(await refundsQuery.SumAsync(r => (decimal?)r.Amount, ct) ?? 0m);
        var netCollections = BillingMoney.Round(grossCollections - refundsTotal);

        var openInvoicesQuery = context.BillingInvoices
            .AsNoTracking()
            .Where(i => i.Environment == env
                && i.Currency == currency
                && (i.Status == InvoiceStatus.Unpaid || i.Status == InvoiceStatus.PartiallyPaid || i.Status == InvoiceStatus.Overdue));

        if (request.TenantId.HasValue)
            openInvoicesQuery = openInvoicesQuery.Where(i => i.TenantId == request.TenantId.Value);

        if (request.PlanId.HasValue)
            openInvoicesQuery = openInvoicesQuery.Where(i => i.TenantSubscription != null && i.TenantSubscription.PlanId == request.PlanId.Value);

        var openInvoiceStats = await openInvoicesQuery
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Outstanding = g.Sum(i => i.OutstandingBalance),
                OverdueCount = g.Count(i => i.Status == InvoiceStatus.Overdue || (i.DueAtUtc.HasValue && i.DueAtUtc.Value < toUtc))
            })
            .FirstOrDefaultAsync(ct);

        var outstandingReceivables = BillingMoney.Round(openInvoiceStats?.Outstanding ?? 0m);
        var overdueCount = openInvoiceStats?.OverdueCount ?? 0;

        var nowUtc = DateTime.UtcNow;
        var upcomingCutoff = nowUtc.AddDays(7);
        var upcomingRenewalsCount = await context.TenantSubscriptions
            .AsNoTracking()
            .CountAsync(s => s.Currency == currency
                && (!request.TenantId.HasValue || s.TenantId == request.TenantId.Value)
                && (!request.PlanId.HasValue || s.PlanId == request.PlanId.Value)
                && s.Status == SubscriptionStatus.Active
                && !s.CancelAtPeriodEnd
                && s.EndDate <= upcomingCutoff
                && s.EndDate >= nowUtc, ct);

        var openDisputes = await context.PaymentDisputes
            .AsNoTracking()
            .CountAsync(d => d.Environment == env
                && d.Currency == currency
                && (!request.TenantId.HasValue || d.TenantId == request.TenantId.Value)
                && (d.Status == DisputeStatus.Opened || d.Status == DisputeStatus.UnderReview), ct);

        var openDiscrepancies = await context.ReconciliationDiscrepancies
            .AsNoTracking()
            .CountAsync(d => d.Environment == env
                && (!request.TenantId.HasValue || d.TenantId == request.TenantId.Value)
                && d.Status == ReconciliationDiscrepancyStatus.Open, ct);

        var breakdownRows = await succeededQuery
            .GroupBy(p => new { p.ManualPaymentMethod, p.GatewayKey })
            .Select(g => new
            {
                g.Key.ManualPaymentMethod,
                g.Key.GatewayKey,
                Count = g.Count(),
                Amount = g.Sum(x => x.Amount)
            })
            .ToListAsync(ct);

        var breakdown = breakdownRows
            .Select(g => new BillingMethodBreakdownDto(
                g.ManualPaymentMethod.HasValue ? $"Manual:{g.ManualPaymentMethod}" : g.GatewayKey,
                g.Count,
                BillingMoney.Round(g.Amount)))
            .OrderByDescending(b => b.Amount)
            .ToList();

        return new BillingOverviewDto(
            env,
            currency,
            grossCollections,
            refundsTotal,
            netCollections,
            outstandingReceivables,
            overdueCount,
            failedCount,
            succeededCount,
            successRate,
            upcomingRenewalsCount,
            openDisputes,
            openDiscrepancies,
            breakdown);
    }
}
