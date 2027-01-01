using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Reports.Queries.GetBillingCollectionsReport;

public sealed record BillingCollectionsDayDto(
    DateOnly Date,
    int CollectionsCount,
    decimal GrossAmount,
    int RefundsCount,
    decimal RefundsAmount,
    decimal NetAmount);

public sealed record BillingCollectionsReportDto(
    BillingEnvironment Environment,
    string Currency,
    DateTime FromUtc,
    DateTime ToUtc,
    decimal GrossCollections,
    decimal RefundsTotal,
    decimal NetCollections,
    int CollectionsCount,
    int RefundsCount,
    IReadOnlyList<BillingCollectionsDayDto> DailyBreakdown);

public sealed record GetBillingCollectionsReportQuery(
    BillingEnvironment? Environment = null,
    string? Currency = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    Guid? TenantId = null,
    int? PlanId = null,
    string? MethodKey = null) : IRequest<BillingCollectionsReportDto>;

public sealed class GetBillingCollectionsReportQueryHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService)
    : IRequestHandler<GetBillingCollectionsReportQuery, BillingCollectionsReportDto>
{
    public async Task<BillingCollectionsReportDto> Handle(GetBillingCollectionsReportQuery request, CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var env = request.Environment ?? settings.ActiveEnvironment;
        var currency = BillingMoney.NormalizeCurrency(request.Currency ?? settings.DefaultCurrency);
        var toUtc = request.ToUtc ?? DateTime.UtcNow;
        var fromUtc = request.FromUtc ?? toUtc.AddDays(-30);

        var payments = context.BillingPayments
            .AsNoTracking()
            .Where(p => p.Environment == env
                && p.Currency == currency
                && p.WorkflowType != BillingWorkflowType.Complimentary
                && p.WorkflowType != BillingWorkflowType.FreePlan
                && (p.Status == PaymentStatus.Succeeded || p.Status == PaymentStatus.PartiallyRefunded || p.Status == PaymentStatus.Refunded)
                && (p.PaidAtUtc ?? p.CreatedAtUtc) >= fromUtc
                && (p.PaidAtUtc ?? p.CreatedAtUtc) <= toUtc);

        if (request.TenantId.HasValue)
            payments = payments.Where(p => p.TenantId == request.TenantId.Value);
        if (request.PlanId.HasValue)
            payments = payments.Where(p => p.TenantSubscription != null && p.TenantSubscription.PlanId == request.PlanId.Value);
        if (!string.IsNullOrWhiteSpace(request.MethodKey))
        {
            var mk = request.MethodKey.Trim();
            if (mk.StartsWith("Manual:", StringComparison.OrdinalIgnoreCase)
                && Enum.TryParse<ManualPaymentMethod>(mk["Manual:".Length..], true, out var manualMethod))
            {
                payments = payments.Where(p => p.ManualPaymentMethod == manualMethod);
            }
            else
            {
                var gw = mk.ToLowerInvariant();
                payments = payments.Where(p => p.ManualPaymentMethod == null && p.GatewayKey == gw);
            }
        }

        var dailyPayments = await payments
            .GroupBy(p => (p.PaidAtUtc ?? p.CreatedAtUtc).Date)
            .Select(g => new { Date = g.Key, Count = g.Count(), Amount = g.Sum(x => x.Amount) })
            .ToListAsync(ct);

        var refunds = context.BillingRefunds
            .AsNoTracking()
            .Where(r => r.Environment == env
                && r.Currency == currency
                && r.Status == RefundStatus.Confirmed
                && r.ConfirmedAtUtc.HasValue
                && r.ConfirmedAtUtc.Value >= fromUtc
                && r.ConfirmedAtUtc.Value <= toUtc);

        if (request.TenantId.HasValue)
            refunds = refunds.Where(r => r.TenantId == request.TenantId.Value);

        if (request.PlanId.HasValue)
            refunds = refunds.Where(r => r.Payment.TenantSubscription != null && r.Payment.TenantSubscription.PlanId == request.PlanId.Value);

        if (!string.IsNullOrWhiteSpace(request.MethodKey))
        {
            var mk = request.MethodKey.Trim();
            if (mk.StartsWith("Manual:", StringComparison.OrdinalIgnoreCase)
                && Enum.TryParse<ManualPaymentMethod>(mk["Manual:".Length..], true, out var manualMethod))
            {
                refunds = refunds.Where(r => r.Payment.ManualPaymentMethod == manualMethod);
            }
            else
            {
                var gw = mk.ToLowerInvariant();
                refunds = refunds.Where(r => r.Payment.ManualPaymentMethod == null && r.Payment.GatewayKey == gw);
            }
        }

        var dailyRefunds = await refunds
            .GroupBy(r => r.ConfirmedAtUtc!.Value.Date)
            .Select(g => new { Date = g.Key, Count = g.Count(), Amount = g.Sum(x => x.Amount) })
            .ToListAsync(ct);

        var allDates = dailyPayments.Select(x => x.Date)
            .Concat(dailyRefunds.Select(x => x.Date))
            .Distinct()
            .OrderBy(d => d)
            .ToList();

        var payMap = dailyPayments.ToDictionary(x => x.Date);
        var refMap = dailyRefunds.ToDictionary(x => x.Date);

        var days = allDates.Select(d =>
        {
            payMap.TryGetValue(d, out var p);
            refMap.TryGetValue(d, out var r);
            var gross = BillingMoney.Round(p?.Amount ?? 0m);
            var refAmt = BillingMoney.Round(r?.Amount ?? 0m);
            return new BillingCollectionsDayDto(
                DateOnly.FromDateTime(d),
                p?.Count ?? 0,
                gross,
                r?.Count ?? 0,
                refAmt,
                BillingMoney.Round(gross - refAmt));
        }).ToList();

        var totalGross = BillingMoney.Round(days.Sum(x => x.GrossAmount));
        var totalRefunds = BillingMoney.Round(days.Sum(x => x.RefundsAmount));

        return new BillingCollectionsReportDto(
            env,
            currency,
            fromUtc,
            toUtc,
            totalGross,
            totalRefunds,
            BillingMoney.Round(totalGross - totalRefunds),
            days.Sum(x => x.CollectionsCount),
            days.Sum(x => x.RefundsCount),
            days);
    }
}
