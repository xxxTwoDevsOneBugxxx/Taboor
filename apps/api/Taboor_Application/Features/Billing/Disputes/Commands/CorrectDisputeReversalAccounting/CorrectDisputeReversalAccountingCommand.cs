using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Disputes.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Disputes.Commands.CorrectDisputeReversalAccounting;

public sealed record CorrectDisputeReversalAccountingCommand(
    Guid DisputeId,
    string ExpectedConcurrencyStamp,
    DisputeReversalAccountingMode ReversalAccountingMode,
    DisputeAccountingEvidenceSource EvidenceSource,
    string EvidenceReference,
    string Justification,
    Guid? OverlappingRefundId = null,
    Guid? OverlappingDisputeId = null,
    decimal? OverlappingAmount = null) : IRequest<PaymentDisputeDto>;

public sealed class CorrectDisputeReversalAccountingValidator : AbstractValidator<CorrectDisputeReversalAccountingCommand>
{
    public CorrectDisputeReversalAccountingValidator()
    {
        RuleFor(x => x.DisputeId).NotEmpty();
        RuleFor(x => x.ExpectedConcurrencyStamp).NotEmpty();
        RuleFor(x => x.ReversalAccountingMode)
            .Must(m => m is DisputeReversalAccountingMode.Independent or DisputeReversalAccountingMode.OverlapsExistingReversal)
            .WithMessage("Correction target mode must be Independent or OverlapsExistingReversal.");
        RuleFor(x => x.EvidenceSource)
            .Must(s => s.IsSupportedAttestationSource())
            .WithMessage("Supported authoritative AccountingEvidenceSource is required.");
        RuleFor(x => x.EvidenceReference).NotEmpty().MinimumLength(6).MaximumLength(200);
        RuleFor(x => x.Justification).NotEmpty().MinimumLength(5).MaximumLength(500);
        RuleFor(x => x.OverlappingAmount).GreaterThan(0).When(x => x.OverlappingAmount.HasValue);
    }
}

public sealed class CorrectDisputeReversalAccountingCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<CorrectDisputeReversalAccountingCommand, PaymentDisputeDto>
{
    public async Task<PaymentDisputeDto> Handle(CorrectDisputeReversalAccountingCommand request, CancellationToken ct)
    {
        var meta = await context.PaymentDisputes
            .AsNoTracking()
            .Where(d => d.Id == request.DisputeId)
            .Select(d => new
            {
                d.Id,
                d.TenantId,
                d.PaymentId,
                d.Status,
                d.Payment.InvoiceId,
                d.Payment.TenantSubscriptionId
            })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Dispute was not found.");

        if (meta.Status != DisputeStatus.Lost)
            throw AppException.Conflict($"Accounting classification can only be corrected on finalized Lost disputes (current: '{meta.Status}').");

        var allocatedInvoiceIds = await context.BillingPaymentAllocations
            .AsNoTracking()
            .Where(a => a.PaymentId == meta.PaymentId && a.TenantId == meta.TenantId)
            .Select(a => a.InvoiceId)
            .Distinct()
            .ToListAsync(ct);

        if (meta.InvoiceId.HasValue && !allocatedInvoiceIds.Contains(meta.InvoiceId.Value))
            allocatedInvoiceIds.Add(meta.InvoiceId.Value);

        var subscriptionIdsToLock = await context.BillingInvoices
            .AsNoTracking()
            .Where(i => allocatedInvoiceIds.Contains(i.Id) && i.TenantSubscriptionId.HasValue)
            .Select(i => i.TenantSubscriptionId!.Value)
            .Distinct()
            .ToListAsync(ct);

        if (meta.TenantSubscriptionId.HasValue && !subscriptionIdsToLock.Contains(meta.TenantSubscriptionId.Value))
            subscriptionIdsToLock.Add(meta.TenantSubscriptionId.Value);

        await using var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // Canonical lock order: Tenant -> TenantSubscriptions -> BillingInvoices -> Payment
        await context.Tenants
            .Where(t => t.Id == meta.TenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);
        foreach (var subId in subscriptionIdsToLock.OrderBy(id => id))
            await BillingLockHelper.LockSubscriptionAsync(context, subId, ct);
        foreach (var invId in allocatedInvoiceIds.OrderBy(id => id))
            await BillingLockHelper.LockInvoiceAsync(context, invId, ct);
        await BillingLockHelper.LockPaymentAsync(context, meta.PaymentId, ct);

        var dispute = await context.PaymentDisputes
            .Include(d => d.Tenant)
            .Include(d => d.Payment)
            .FirstOrDefaultAsync(d => d.Id == request.DisputeId, ct)
            ?? throw AppException.NotFound("Dispute was not found.");

        if (dispute.Status != DisputeStatus.Lost)
            throw AppException.Conflict($"Accounting classification can only be corrected on finalized Lost disputes (current: '{dispute.Status}').");

        if (!string.Equals(dispute.ConcurrencyStamp, request.ExpectedConcurrencyStamp.Trim(), StringComparison.Ordinal))
            throw AppException.Conflict("Dispute was modified by another administrator. Please reload and try again.");

        decimal? referencedTargetAmount = null;
        if (request.ReversalAccountingMode == DisputeReversalAccountingMode.OverlapsExistingReversal)
        {
            if (!request.OverlappingRefundId.HasValue && !request.OverlappingDisputeId.HasValue)
                throw AppException.Validation("OverlapsExistingReversal requires OverlappingRefundId or OverlappingDisputeId.");
            if (request.OverlappingRefundId.HasValue && request.OverlappingDisputeId.HasValue)
                throw AppException.Validation("Specify either OverlappingRefundId or OverlappingDisputeId, not both.");

            if (request.OverlappingRefundId.HasValue)
            {
                var refRefund = await context.BillingRefunds
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r => r.Id == request.OverlappingRefundId.Value
                        && r.PaymentId == dispute.PaymentId
                        && r.TenantId == dispute.TenantId
                        && r.Environment == dispute.Environment
                        && r.Currency == dispute.Currency
                        && r.Status == RefundStatus.Confirmed, ct)
                    ?? throw AppException.Conflict("Referenced overlapping refund was not found as a confirmed refund on this payment.");

                var existingOverlaps = await context.PaymentDisputes
                    .AsNoTracking()
                    .Where(d => d.Id != dispute.Id
                        && d.PaymentId == dispute.PaymentId
                        && d.Status == DisputeStatus.Lost
                        && d.ReversalAccountingMode == DisputeReversalAccountingMode.OverlapsExistingReversal
                        && d.OverlappingRefundId == refRefund.Id)
                    .Select(d => new { d.OverlappingAmount, d.DisputedAmount })
                    .ToListAsync(ct);

                var alreadyOverlapped = BillingMoney.Round(
                    existingOverlaps.Sum(d => d.OverlappingAmount ?? Math.Min(d.DisputedAmount, refRefund.Amount)));

                var remainingCap = BillingMoney.Round(refRefund.Amount - alreadyOverlapped);
                var requestedOverlap = request.OverlappingAmount.HasValue
                    ? BillingMoney.Round(request.OverlappingAmount.Value)
                    : Math.Min(dispute.DisputedAmount, refRefund.Amount);

                if (requestedOverlap > refRefund.Amount || requestedOverlap > remainingCap)
                {
                    throw AppException.Validation(
                        $"OverlappingAmount ({requestedOverlap:0.00}) exceeds remaining overlappable refund capacity ({remainingCap:0.00} of {refRefund.Amount:0.00}).");
                }

                referencedTargetAmount = refRefund.Amount;
            }
            else if (request.OverlappingDisputeId.HasValue)
            {
                if (request.OverlappingDisputeId.Value == dispute.Id)
                    throw AppException.Validation("A dispute cannot overlap with itself.");

                var refDispute = await context.PaymentDisputes
                    .AsNoTracking()
                    .FirstOrDefaultAsync(d => d.Id == request.OverlappingDisputeId.Value
                        && d.PaymentId == dispute.PaymentId
                        && d.TenantId == dispute.TenantId
                        && d.Environment == dispute.Environment
                        && d.Currency == dispute.Currency
                        && d.Status == DisputeStatus.Lost, ct)
                    ?? throw AppException.Conflict("Referenced overlapping dispute was not found as a lost dispute on this payment.");

                if (refDispute.ReversalAccountingMode == DisputeReversalAccountingMode.OverlapsExistingReversal)
                    throw AppException.Conflict("Chained overlaps are forbidden: the referenced dispute itself overlaps another reversal.");

                var existingOverlaps = await context.PaymentDisputes
                    .AsNoTracking()
                    .Where(d => d.Id != dispute.Id
                        && d.PaymentId == dispute.PaymentId
                        && d.Status == DisputeStatus.Lost
                        && d.ReversalAccountingMode == DisputeReversalAccountingMode.OverlapsExistingReversal
                        && d.OverlappingDisputeId == refDispute.Id)
                    .Select(d => new { d.OverlappingAmount, d.DisputedAmount })
                    .ToListAsync(ct);

                var alreadyOverlapped = BillingMoney.Round(
                    existingOverlaps.Sum(d => d.OverlappingAmount ?? Math.Min(d.DisputedAmount, refDispute.DisputedAmount)));

                var remainingCap = BillingMoney.Round(refDispute.DisputedAmount - alreadyOverlapped);
                var requestedOverlap = request.OverlappingAmount.HasValue
                    ? BillingMoney.Round(request.OverlappingAmount.Value)
                    : Math.Min(dispute.DisputedAmount, refDispute.DisputedAmount);

                if (requestedOverlap > refDispute.DisputedAmount || requestedOverlap > remainingCap)
                {
                    throw AppException.Validation(
                        $"OverlappingAmount ({requestedOverlap:0.00}) exceeds remaining overlappable dispute capacity ({remainingCap:0.00} of {refDispute.DisputedAmount:0.00}).");
                }

                referencedTargetAmount = refDispute.DisputedAmount;
            }
        }

        var actorUserId = string.IsNullOrWhiteSpace(currentUserService.UserId) ? "system" : currentUserService.UserId.Trim();
        PaymentDisputeAccountingHistory historyEntry;
        try
        {
            historyEntry = dispute.CorrectReversalAccounting(
                request.ReversalAccountingMode,
                request.OverlappingRefundId,
                request.OverlappingDisputeId,
                request.OverlappingAmount,
                request.EvidenceSource,
                request.EvidenceReference,
                request.Justification,
                actorUserId,
                referencedTargetAmount);
        }
        catch (ArgumentException ex)
        {
            throw AppException.Validation(ex.Message);
        }

        context.PaymentDisputeAccountingHistories.Add(historyEntry);
        await context.SaveChangesAsync(ct);

        var allocatedInvoices = await context.BillingInvoices
            .Where(i => allocatedInvoiceIds.Contains(i.Id)
                && i.TenantId == dispute.TenantId
                && i.Environment == dispute.Environment
                && i.Currency == dispute.Currency)
            .OrderBy(i => i.Id)
            .ToListAsync(ct);

        var entitlementDecisions = new List<EntitlementTerminationResult>();
        foreach (var allocatedInvoice in allocatedInvoices)
        {
            var decision = await BillingEntitlementTerminationHelper.EvaluateAndTerminateOnInvoiceFundingReversalAsync(
                context,
                allocatedInvoice,
                dispute.TenantId,
                $"Terminated after dispute accounting correction ({dispute.ProviderDisputeId}).",
                ct,
                cancellationSource: SubscriptionCancellationSource.FinancialDisputeReversal,
                triggerPaymentId: dispute.PaymentId,
                triggerDisputeId: dispute.Id,
                triggerRefundId: null,
                actorUserId: actorUserId);
            entitlementDecisions.Add(decision);

            if (!decision.HasUnresolvedFinancialAmbiguity)
            {
                await BillingEntitlementTerminationHelper.ResolveClearedAmbiguousDiscrepanciesAsync(
                    context,
                    allocatedInvoice,
                    $"Ambiguity resolved via dispute accounting correction ({dispute.ProviderDisputeId}): {request.EvidenceSource} [{request.EvidenceReference.Trim()}].",
                    actorUserId,
                    ct);
            }
        }

        var anyTerminated = entitlementDecisions.Any(d => d.Terminated);
        var summaryOutcome = entitlementDecisions.Count == 0
            ? "NoAllocatedInvoices"
            : string.Join("; ", entitlementDecisions.Select(d => d.Outcome).Distinct());
        historyEntry.RecordEvaluationOutcome(anyTerminated, summaryOutcome);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingDisputeResolved,
                EntityType: "PaymentDispute",
                EntityId: dispute.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["Operation"] = "AccountingCorrection",
                    ["ProviderDisputeId"] = dispute.ProviderDisputeId,
                    ["PreviousMode"] = historyEntry.PreviousMode.ToString(),
                    ["NewMode"] = historyEntry.NewMode.ToString(),
                    ["EvidenceSource"] = historyEntry.EvidenceSource.ToString(),
                    ["EvidenceReference"] = historyEntry.EvidenceReference,
                    ["OverlappingRefundId"] = dispute.OverlappingRefundId,
                    ["OverlappingDisputeId"] = dispute.OverlappingDisputeId,
                    ["OverlappingAmount"] = dispute.OverlappingAmount,
                    ["EntitlementTerminated"] = anyTerminated,
                    ["EntitlementOutcomes"] = summaryOutcome
                },
                EventKey: HistoryEventKeys.BillingDisputeResolved,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: dispute.ProviderDisputeId,
                Scope: HistoryScope.Platform,
                TenantId: dispute.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new PaymentDisputeDto(
            dispute.Id, dispute.TenantId, dispute.Tenant.Name, dispute.PaymentId,
            dispute.Environment, dispute.ProviderKey, dispute.ProviderDisputeId,
            dispute.Currency, dispute.DisputedAmount, dispute.ChargebackFeeAmount,
            dispute.Status, dispute.Reason, dispute.AdminNotes,
            dispute.OpenedAtUtc, dispute.ResolvedAtUtc, dispute.ConcurrencyStamp,
            dispute.ReversalAccountingMode, dispute.OverlappingRefundId, dispute.OverlappingDisputeId,
            dispute.OverlappingAmount, dispute.AccountingEvidenceSource, dispute.AccountingEvidenceReference,
            dispute.AccountingJustification, dispute.AccountingClassifiedAtUtc);
    }
}
