using System.Data;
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

namespace Taboor_Application.Features.Billing.Disputes.Commands.ResolvePaymentDispute;

public sealed record ResolvePaymentDisputeCommand(
    Guid DisputeId,
    bool Won,
    string? AdminNotes = null,
    DisputeReversalAccountingMode ReversalAccountingMode = DisputeReversalAccountingMode.Unclassified,
    Guid? OverlappingRefundId = null,
    Guid? OverlappingDisputeId = null,
    decimal? OverlappingAmount = null,
    DisputeAccountingEvidenceSource EvidenceSource = DisputeAccountingEvidenceSource.None,
    string? EvidenceReference = null,
    string? Justification = null) : IRequest<PaymentDisputeDto>;

public sealed class ResolvePaymentDisputeCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<ResolvePaymentDisputeCommand, PaymentDisputeDto>
{
    public async Task<PaymentDisputeDto> Handle(ResolvePaymentDisputeCommand request, CancellationToken ct)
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

        if (meta.Status is DisputeStatus.Won or DisputeStatus.Lost)
            throw AppException.Conflict($"Dispute is already resolved in '{meta.Status}' status.");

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
        await context.Tenants
            .Where(t => t.Id == meta.TenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);
        foreach (var subIdToLock in subscriptionIdsToLock.OrderBy(id => id))
            await BillingLockHelper.LockSubscriptionAsync(context, subIdToLock, ct);
        foreach (var invIdToLock in allocatedInvoiceIds.OrderBy(id => id))
            await BillingLockHelper.LockInvoiceAsync(context, invIdToLock, ct);
        await BillingLockHelper.LockPaymentAsync(context, meta.PaymentId, ct);

        var dispute = await context.PaymentDisputes
            .Include(d => d.Tenant)
            .Include(d => d.Payment)
            .FirstOrDefaultAsync(d => d.Id == request.DisputeId, ct)
            ?? throw AppException.NotFound("Dispute was not found.");

        if (dispute.Status is DisputeStatus.Won or DisputeStatus.Lost)
            throw AppException.Conflict($"Dispute is already resolved in '{dispute.Status}' status.");

        if (!request.Won)
        {
            if (!request.EvidenceSource.IsValidDefinedValue())
            {
                throw AppException.Validation(new Dictionary<string, string[]>
                {
                    ["evidenceSource"] = ["Unsupported or undefined AccountingEvidenceSource value."]
                });
            }

            var hasOtherReversals = await context.BillingRefunds
                .AsNoTracking()
                .AnyAsync(r => r.PaymentId == dispute.PaymentId
                    && r.TenantId == dispute.TenantId
                    && r.Environment == dispute.Environment
                    && r.Currency == dispute.Currency
                    && r.Status == RefundStatus.Confirmed, ct)
                || await context.PaymentDisputes
                .AsNoTracking()
                .AnyAsync(d => d.Id != dispute.Id
                    && d.PaymentId == dispute.PaymentId
                    && d.TenantId == dispute.TenantId
                    && d.Environment == dispute.Environment
                    && d.Currency == dispute.Currency
                    && d.Status == DisputeStatus.Lost, ct);

            var requiresEvidence = request.ReversalAccountingMode == DisputeReversalAccountingMode.OverlapsExistingReversal
                || (request.ReversalAccountingMode == DisputeReversalAccountingMode.Independent && hasOtherReversals);

            if (requiresEvidence)
            {
                var trimmedRef = request.EvidenceReference?.Trim();
                var trimmedJust = request.Justification?.Trim();
                if (!request.EvidenceSource.IsSupportedAttestationSource()
                    || string.IsNullOrWhiteSpace(trimmedRef) || trimmedRef.Length < 6 || trimmedRef.Length > 200
                    || string.IsNullOrWhiteSpace(trimmedJust) || trimmedJust.Length < 5 || trimmedJust.Length > 500)
                {
                    throw AppException.Validation(new Dictionary<string, string[]>
                    {
                        ["evidenceReference"] = ["Supported EvidenceSource, EvidenceReference (6-200 chars), and Justification (5-500 chars) are required when classifying a dispute alongside other reversals or as overlapping."]
                    });
                }
            }
        }

        decimal? referencedTargetAmount = null;
        if (!request.Won && request.ReversalAccountingMode == DisputeReversalAccountingMode.OverlapsExistingReversal)
        {
            if (!request.OverlappingRefundId.HasValue && !request.OverlappingDisputeId.HasValue)
            {
                throw AppException.Validation(new Dictionary<string, string[]>
                {
                    ["reversalAccountingMode"] = ["OverlapsExistingReversal requires OverlappingRefundId or OverlappingDisputeId."]
                });
            }

            if (request.OverlappingRefundId.HasValue && request.OverlappingDisputeId.HasValue)
            {
                throw AppException.Validation(new Dictionary<string, string[]>
                {
                    ["overlappingDisputeId"] = ["Specify either OverlappingRefundId or OverlappingDisputeId, not both."]
                });
            }

            if (request.OverlappingRefundId.HasValue)
            {
                var refRefund = await context.BillingRefunds
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r => r.Id == request.OverlappingRefundId.Value
                        && r.PaymentId == dispute.PaymentId
                        && r.TenantId == dispute.TenantId
                        && r.Environment == dispute.Environment
                        && r.Currency == dispute.Currency
                        && r.Status == RefundStatus.Confirmed, ct);
                if (refRefund is null)
                {
                    throw AppException.Conflict("Referenced overlapping refund was not found as a confirmed refund on this payment.");
                }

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
                    throw AppException.Validation(new Dictionary<string, string[]>
                    {
                        ["overlappingAmount"] = [$"OverlappingAmount ({requestedOverlap:0.00}) exceeds remaining overlappable refund capacity ({remainingCap:0.00} of {refRefund.Amount:0.00})."]
                    });
                }

                referencedTargetAmount = refRefund.Amount;
            }

            if (request.OverlappingDisputeId.HasValue)
            {
                if (request.OverlappingDisputeId.Value == dispute.Id)
                    throw AppException.Validation(new Dictionary<string, string[]> { ["overlappingDisputeId"] = ["A dispute cannot overlap with itself."] });

                var refDispute = await context.PaymentDisputes
                    .AsNoTracking()
                    .FirstOrDefaultAsync(d => d.Id == request.OverlappingDisputeId.Value
                        && d.PaymentId == dispute.PaymentId
                        && d.TenantId == dispute.TenantId
                        && d.Environment == dispute.Environment
                        && d.Currency == dispute.Currency
                        && d.Status == DisputeStatus.Lost, ct);
                if (refDispute is null)
                {
                    throw AppException.Conflict("Referenced overlapping dispute was not found as a lost dispute on this payment.");
                }

                if (refDispute.ReversalAccountingMode == DisputeReversalAccountingMode.OverlapsExistingReversal)
                {
                    throw AppException.Conflict("Chained overlaps are forbidden: the referenced dispute itself overlaps another reversal.");
                }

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
                    throw AppException.Validation(new Dictionary<string, string[]>
                    {
                        ["overlappingAmount"] = [$"OverlappingAmount ({requestedOverlap:0.00}) exceeds remaining overlappable dispute capacity ({remainingCap:0.00} of {refDispute.DisputedAmount:0.00})."]
                    });
                }

                referencedTargetAmount = refDispute.DisputedAmount;
            }
        }
        else if (!request.Won
            && (request.OverlappingRefundId.HasValue || request.OverlappingDisputeId.HasValue || request.OverlappingAmount.HasValue))
        {
            throw AppException.Validation(new Dictionary<string, string[]>
            {
                ["reversalAccountingMode"] = ["Overlap reference fields are only valid when ReversalAccountingMode is OverlapsExistingReversal."]
            });
        }

        try
        {
            dispute.Resolve(
                request.Won,
                request.AdminNotes,
                request.ReversalAccountingMode,
                request.OverlappingRefundId,
                request.OverlappingDisputeId,
                request.OverlappingAmount,
                request.EvidenceSource,
                request.EvidenceReference,
                request.Justification,
                currentUserService.UserId,
                referencedTargetAmount);
        }
        catch (ArgumentException ex)
        {
            throw AppException.Validation(ex.Message);
        }

        await context.SaveChangesAsync(ct);

        var entitlementDecisions = new List<EntitlementTerminationResult>();

        // H4: Definitively lost dispute triggers authoritative invoice-level funding reversal evaluation.
        if (!request.Won)
        {
            var allocatedInvoices = await context.BillingInvoices
                .Where(i => allocatedInvoiceIds.Contains(i.Id)
                    && i.TenantId == dispute.TenantId
                    && i.Environment == dispute.Environment
                    && i.Currency == dispute.Currency)
                .OrderBy(i => i.Id)
                .ToListAsync(ct);

            if (allocatedInvoices.Count == 0)
            {
                entitlementDecisions.Add(
                    await BillingEntitlementTerminationHelper.EvaluateAndTerminateEntitlementAsync(
                        context,
                        sourceInvoice: null,
                        dispute.TenantId,
                        $"Terminated due to lost chargeback ({dispute.ProviderDisputeId}).",
                        ct));
            }
            else
            {
                foreach (var allocatedInvoice in allocatedInvoices)
                {
                    var decision = await BillingEntitlementTerminationHelper.EvaluateAndTerminateOnInvoiceFundingReversalAsync(
                        context,
                        allocatedInvoice,
                        dispute.TenantId,
                        $"Terminated due to lost chargeback ({dispute.ProviderDisputeId}).",
                        ct,
                        cancellationSource: SubscriptionCancellationSource.FinancialDisputeReversal,
                        triggerPaymentId: dispute.PaymentId,
                        triggerDisputeId: dispute.Id,
                        triggerRefundId: null,
                        actorUserId: currentUserService.UserId);
                    entitlementDecisions.Add(decision);
                }
            }
        }

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingDisputeResolved,
                EntityType: "PaymentDispute",
                EntityId: dispute.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["ProviderDisputeId"] = dispute.ProviderDisputeId,
                    ["Status"] = dispute.Status.ToString(),
                    ["ReversalAccountingMode"] = dispute.ReversalAccountingMode.ToString(),
                    ["OverlappingRefundId"] = dispute.OverlappingRefundId,
                    ["OverlappingDisputeId"] = dispute.OverlappingDisputeId,
                    ["OverlappingAmount"] = dispute.OverlappingAmount,
                    ["AccountingEvidenceSource"] = dispute.AccountingEvidenceSource.ToString(),
                    ["AccountingEvidenceReference"] = dispute.AccountingEvidenceReference,
                    ["EntitlementTerminated"] = entitlementDecisions.Any(d => d.Terminated),
                    ["EntitlementOutcomes"] = string.Join("; ", entitlementDecisions.Select(d => $"{d.InvoiceId}:{d.Outcome}")),
                    ["EntitlementReasons"] = string.Join("; ", entitlementDecisions.Select(d => d.Reason))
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
