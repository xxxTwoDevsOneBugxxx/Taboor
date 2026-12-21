using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Disputes.DTOs;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Disputes.Queries.GetPaymentDisputeAccountingContext;

public sealed record GetPaymentDisputeAccountingContextQuery(Guid DisputeId) : IRequest<PaymentDisputeAccountingContextDto>;

public sealed class GetPaymentDisputeAccountingContextQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetPaymentDisputeAccountingContextQuery, PaymentDisputeAccountingContextDto>
{
    public async Task<PaymentDisputeAccountingContextDto> Handle(GetPaymentDisputeAccountingContextQuery request, CancellationToken ct)
    {
        var dispute = await context.PaymentDisputes
            .AsNoTracking()
            .Include(d => d.Tenant)
            .Include(d => d.Payment)
            .FirstOrDefaultAsync(d => d.Id == request.DisputeId, ct)
            ?? throw AppException.NotFound("Dispute was not found.");

        var allocations = await context.BillingPaymentAllocations
            .AsNoTracking()
            .Where(a => a.PaymentId == dispute.PaymentId && a.TenantId == dispute.TenantId)
            .Select(a => new { a.InvoiceId, a.AllocatedAmount })
            .ToListAsync(ct);

        var allocatedByInvoice = allocations
            .GroupBy(a => a.InvoiceId)
            .ToDictionary(g => g.Key, g => BillingMoney.Round(g.Sum(x => x.AllocatedAmount)));

        var invoiceIds = allocatedByInvoice.Keys.ToList();
        if (dispute.Payment.InvoiceId.HasValue && !invoiceIds.Contains(dispute.Payment.InvoiceId.Value))
            invoiceIds.Add(dispute.Payment.InvoiceId.Value);

        var invoices = invoiceIds.Count == 0
            ? []
            : await context.BillingInvoices
                .AsNoTracking()
                .Include(i => i.TenantSubscription)
                .Where(i => invoiceIds.Contains(i.Id) && i.TenantId == dispute.TenantId)
                .OrderBy(i => i.InvoiceNumber)
                .ToListAsync(ct);

        var creditByInvoice = invoiceIds.Count == 0
            ? new Dictionary<Guid, decimal>()
            : (await context.TenantAccountCreditLedgerEntries
                .AsNoTracking()
                .Where(e => e.TenantId == dispute.TenantId
                    && e.Environment == dispute.Environment
                    && e.Currency == dispute.Currency
                    && e.SourceType == AccountCreditSourceType.InvoiceApplication
                    && e.ReferenceType == "BillingInvoice"
                    && e.ReferenceId.HasValue
                    && invoiceIds.Contains(e.ReferenceId.Value)
                    && e.AmountDelta < 0m)
                .Select(e => new { InvoiceId = e.ReferenceId!.Value, Amount = -e.AmountDelta })
                .ToListAsync(ct))
            .GroupBy(x => x.InvoiceId)
            .ToDictionary(g => g.Key, g => BillingMoney.Round(g.Sum(x => x.Amount)));

        var nowUtc = DateTime.UtcNow;
        var relatedInvoices = new List<DisputeRelatedInvoiceDto>();
        foreach (var i in invoices)
        {
            var eligibility = await BillingEntitlementTerminationHelper.EvaluateManualRestorationEligibilityAsync(
                context, dispute, dispute.Tenant, i, i.TenantSubscription, nowUtc, ct);

            relatedInvoices.Add(new DisputeRelatedInvoiceDto(
                i.Id,
                i.InvoiceNumber,
                i.Purpose.ToString(),
                i.Total,
                allocatedByInvoice.GetValueOrDefault(i.Id, 0m),
                creditByInvoice.GetValueOrDefault(i.Id, 0m),
                i.TenantSubscriptionId,
                i.TenantSubscription?.Status.ToString(),
                i.FundedEntitlementId,
                i.TenantSubscription?.CurrentEntitlementId,
                eligibility.IsEligible,
                eligibility.IneligibilityReason,
                i.TenantSubscription?.ConcurrencyStamp,
                i.TenantSubscription?.EndDate));
        }

        var confirmedRefundsRaw = await context.BillingRefunds
            .AsNoTracking()
            .Where(r => r.PaymentId == dispute.PaymentId
                && r.TenantId == dispute.TenantId
                && r.Environment == dispute.Environment
                && r.Currency == dispute.Currency
                && r.Status == RefundStatus.Confirmed)
            .OrderByDescending(r => r.ConfirmedAtUtc)
            .ToListAsync(ct);

        var otherLostDisputesRaw = await context.PaymentDisputes
            .AsNoTracking()
            .Where(d => d.Id != dispute.Id
                && d.PaymentId == dispute.PaymentId
                && d.TenantId == dispute.TenantId
                && d.Environment == dispute.Environment
                && d.Currency == dispute.Currency
                && d.Status == DisputeStatus.Lost)
            .OrderByDescending(d => d.ResolvedAtUtc)
            .ToListAsync(ct);

        var refundOverlappedByOthers = otherLostDisputesRaw
            .Where(d => d.ReversalAccountingMode == DisputeReversalAccountingMode.OverlapsExistingReversal && d.OverlappingRefundId.HasValue)
            .GroupBy(d => d.OverlappingRefundId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        var relatedRefunds = confirmedRefundsRaw.Select(r =>
        {
            var overlapped = refundOverlappedByOthers.TryGetValue(r.Id, out var list)
                ? BillingMoney.Round(list.Sum(d => d.OverlappingAmount ?? Math.Min(d.DisputedAmount, r.Amount)))
                : 0m;
            var remaining = Math.Max(0m, BillingMoney.Round(r.Amount - overlapped));
            return new DisputeRelatedRefundDto(r.Id, r.InvoiceId, r.Amount, r.Status.ToString(), overlapped, remaining, r.ConfirmedAtUtc);
        }).ToList();

        var disputeOverlappedByOthers = otherLostDisputesRaw
            .Where(d => d.ReversalAccountingMode == DisputeReversalAccountingMode.OverlapsExistingReversal && d.OverlappingDisputeId.HasValue)
            .GroupBy(d => d.OverlappingDisputeId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        var relatedLostDisputes = otherLostDisputesRaw.Select(d =>
        {
            var overlapped = disputeOverlappedByOthers.TryGetValue(d.Id, out var list)
                ? BillingMoney.Round(list.Sum(x => x.OverlappingAmount ?? Math.Min(x.DisputedAmount, d.DisputedAmount)))
                : 0m;
            var remaining = Math.Max(0m, BillingMoney.Round(d.DisputedAmount - overlapped));
            var eligible = d.ReversalAccountingMode != DisputeReversalAccountingMode.OverlapsExistingReversal && remaining > 0m;
            return new DisputeRelatedLostDisputeDto(
                d.Id, d.ProviderDisputeId, d.DisputedAmount, d.ReversalAccountingMode,
                overlapped, remaining, eligible, d.ResolvedAtUtc);
        }).ToList();

        var invoiceNumbers = invoices.Select(i => i.InvoiceNumber).ToList();
        var openDiscrepancies = await context.ReconciliationDiscrepancies
            .AsNoTracking()
            .Where(d => d.TenantId == dispute.TenantId
                && d.Environment == dispute.Environment
                && d.Status == ReconciliationDiscrepancyStatus.Open
                && (d.PaymentId == dispute.PaymentId
                    || invoiceNumbers.Any(num => d.Summary.Contains(num))))
            .OrderByDescending(d => d.CreatedAtUtc)
            .Select(d => new DisputeOpenDiscrepancyDto(
                d.Id, d.DiscrepancyType.ToString(), d.Summary, d.ExpectedAmount, d.ObservedAmount, d.CreatedAtUtc))
            .ToListAsync(ct);

        var history = await context.PaymentDisputeAccountingHistories
            .AsNoTracking()
            .Where(h => h.DisputeId == dispute.Id)
            .OrderByDescending(h => h.RecordedAtUtc)
            .Select(h => new DisputeAccountingHistoryItemDto(
                h.Id, h.PreviousMode, h.NewMode, h.PreviousOverlappingRefundId, h.NewOverlappingRefundId,
                h.PreviousOverlappingDisputeId, h.NewOverlappingDisputeId, h.PreviousOverlappingAmount, h.NewOverlappingAmount,
                h.EvidenceSource, h.EvidenceReference, h.Justification, h.ActorUserId, h.RecordedAtUtc,
                h.EntitlementTerminatedAfterEvaluation, h.EntitlementEvaluationOutcome))
            .ToListAsync(ct);

        var requiresEvidence = relatedRefunds.Count > 0 || relatedLostDisputes.Count > 0;
        var hasAmbiguousReversal = openDiscrepancies.Any(d => d.Summary.StartsWith("[AmbiguousReversal:", StringComparison.Ordinal))
            || (dispute.Status == DisputeStatus.Lost
                && ((dispute.ReversalAccountingMode == DisputeReversalAccountingMode.Unclassified && requiresEvidence)
                    || (dispute.ReversalAccountingMode == DisputeReversalAccountingMode.Independent && requiresEvidence && !dispute.HasAuthoritativeAccountingEvidence)));

        var disputeDto = new PaymentDisputeDto(
            dispute.Id, dispute.TenantId, dispute.Tenant.Name, dispute.PaymentId,
            dispute.Environment, dispute.ProviderKey, dispute.ProviderDisputeId,
            dispute.Currency, dispute.DisputedAmount, dispute.ChargebackFeeAmount,
            dispute.Status, dispute.Reason, dispute.AdminNotes,
            dispute.OpenedAtUtc, dispute.ResolvedAtUtc, dispute.ConcurrencyStamp,
            dispute.ReversalAccountingMode, dispute.OverlappingRefundId, dispute.OverlappingDisputeId,
            dispute.OverlappingAmount, dispute.AccountingEvidenceSource, dispute.AccountingEvidenceReference,
            dispute.AccountingJustification, dispute.AccountingClassifiedAtUtc);

        return new PaymentDisputeAccountingContextDto(
            disputeDto,
            dispute.Payment.Amount,
            dispute.Payment.Status.ToString(),
            dispute.Payment.ExternalPaymentId ?? dispute.Payment.InternalReference,
            requiresEvidence,
            hasAmbiguousReversal,
            relatedInvoices,
            relatedRefunds,
            relatedLostDisputes,
            openDiscrepancies,
            history);
    }
}
