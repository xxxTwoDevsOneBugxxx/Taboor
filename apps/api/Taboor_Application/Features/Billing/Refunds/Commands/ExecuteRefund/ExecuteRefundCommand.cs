using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Refunds.Common;
using Taboor_Application.Features.Billing.Refunds.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Refunds.Commands.ExecuteRefund;

public sealed record ExecuteRefundCommand(
    Guid PaymentId,
    decimal Amount,
    string Reason,
    Guid? InvoiceId = null,
    string? ExternalRefundId = null,
    string? IdempotencyKey = null,
    bool ConfirmImmediately = true) : IRequest<BillingRefundDto>;

public sealed class ExecuteRefundValidator : AbstractValidator<ExecuteRefundCommand>
{
    public ExecuteRefundValidator()
    {
        RuleFor(x => x.PaymentId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(5).MaximumLength(500);
        RuleFor(x => x.ExternalRefundId).MaximumLength(128);
        RuleFor(x => x.IdempotencyKey).MaximumLength(128);
    }
}

public sealed class ExecuteRefundCommandHandler(
    IApplicationDbContext context,
    IBillingDocumentIssuanceService documentIssuanceService,
    IPaymentGatewayRegistry paymentGatewayRegistry,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<ExecuteRefundCommand, BillingRefundDto>
{
    public async Task<BillingRefundDto> Handle(ExecuteRefundCommand request, CancellationToken ct)
    {
        var actorUserId = currentUserService.UserId ?? "system";
        var roundedAmount = BillingMoney.RequirePositive(request.Amount, nameof(request.Amount));
        var trimmedIdempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? null
            : request.IdempotencyKey.Trim();

        Guid tenantId;
        string tenantName;
        Guid targetInvoiceId;
        string invoiceNumber;
        BillingRefund refund;
        BillingPayment payment;
        BillingInvoice invoice;
        bool isOnlinePayment;
        IRefundCapablePaymentGatewayProvider? refundProvider = null;

        await using (var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
        {
            var paymentMeta = await context.BillingPayments
                .AsNoTracking()
                .Where(p => p.Id == request.PaymentId)
                .Select(p => new { p.TenantId, p.InvoiceId, p.TenantSubscriptionId })
                .FirstOrDefaultAsync(ct)
                ?? throw AppException.NotFound("Payment was not found.");

            targetInvoiceId = request.InvoiceId ?? paymentMeta.InvoiceId
                ?? throw AppException.Validation(new Dictionary<string, string[]>
                {
                    ["invoiceId"] = ["InvoiceId is required to verify payment-to-invoice allocation provenance."]
                });

            // Canonical lock order: Tenant -> TenantSubscription -> BillingInvoice -> BillingPayment
            await context.Tenants
                .Where(t => t.Id == paymentMeta.TenantId)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);
            if (paymentMeta.TenantSubscriptionId.HasValue)
                await BillingLockHelper.LockSubscriptionAsync(context, paymentMeta.TenantSubscriptionId.Value, ct);
            await BillingLockHelper.LockInvoiceAsync(context, targetInvoiceId, ct);
            await BillingLockHelper.LockPaymentAsync(context, request.PaymentId, ct);

            payment = await context.BillingPayments
                .Include(p => p.Tenant)
                .FirstOrDefaultAsync(p => p.Id == request.PaymentId, ct)
                ?? throw AppException.NotFound("Payment was not found.");

            invoice = await context.BillingInvoices
                .FirstOrDefaultAsync(i => i.Id == targetInvoiceId, ct)
                ?? throw AppException.NotFound("Target invoice was not found.");

            isOnlinePayment = BillingRefundEvidenceValidator.ClassifyRefundPayment(payment);

            if (isOnlinePayment && trimmedIdempotencyKey is null)
            {
                throw AppException.Validation(new Dictionary<string, string[]>
                {
                    ["idempotencyKey"] = ["IdempotencyKey is required for online refunds."]
                });
            }

            var fingerprint = trimmedIdempotencyKey is null
                ? null
                : BillingEntitlementTerminationHelper.ComputeRequestFingerprint(
                    request.PaymentId,
                    targetInvoiceId,
                    roundedAmount,
                    request.Reason,
                    request.ExternalRefundId,
                    request.ConfirmImmediately);

            if (trimmedIdempotencyKey is not null)
            {
                var existing = await context.BillingRefunds
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r => r.TenantId == payment.TenantId
                        && r.Environment == payment.Environment
                        && r.IdempotencyKey == trimmedIdempotencyKey, ct);

                if (existing is not null)
                {
                    if (!BillingEntitlementTerminationHelper.MatchesRequestFingerprint(
                            existing.RequestFingerprint,
                            request.PaymentId,
                            targetInvoiceId,
                            roundedAmount,
                            request.Reason,
                            request.ExternalRefundId,
                            request.ConfirmImmediately))
                    {
                        throw AppException.Conflict("Idempotency key was already used with different refund parameters.");
                    }

                    if (!BillingEntitlementTerminationHelper.IsV2RequestFingerprint(existing.RequestFingerprint))
                    {
                        var requestedExtRef = string.IsNullOrWhiteSpace(request.ExternalRefundId) ? null : request.ExternalRefundId.Trim();
                        var sameCoreFields = existing.PaymentId == request.PaymentId
                            && existing.InvoiceId == targetInvoiceId
                            && existing.Amount == roundedAmount
                            && string.Equals(existing.Reason, request.Reason.Trim(), StringComparison.Ordinal)
                            && (requestedExtRef is null || string.Equals(existing.ExternalRefundId, requestedExtRef, StringComparison.Ordinal));

                        if (!sameCoreFields)
                        {
                            throw AppException.Conflict(
                                "Legacy idempotency fingerprint mismatch; manual reconciliation required.");
                        }
                    }

                    var existingInvoiceNumber = await context.BillingInvoices
                        .AsNoTracking()
                        .Where(i => i.Id == existing.InvoiceId)
                        .Select(i => i.InvoiceNumber)
                        .FirstOrDefaultAsync(ct);

                    var existingCreditNote = await context.BillingCreditNotes
                        .AsNoTracking()
                        .Where(cn => cn.RefundId == existing.Id)
                        .Select(cn => new { cn.Id, cn.CreditNoteNumber })
                        .FirstOrDefaultAsync(ct);

                    return new BillingRefundDto(
                        existing.Id,
                        existing.TenantId,
                        payment.Tenant.Name,
                        existing.PaymentId,
                        existing.InvoiceId,
                        existingInvoiceNumber,
                        existing.GatewayKey,
                        existing.Environment,
                        existing.Status,
                        existing.Currency,
                        existing.Amount,
                        existing.Reason,
                        existing.ExternalRefundId,
                        existing.RequestedByUserId,
                        existing.ProcessedByUserId,
                        existing.RequestedAtUtc,
                        existing.ConfirmedAtUtc,
                        existingCreditNote?.Id,
                        existingCreditNote?.CreditNoteNumber);
                }
            }

            if (payment.Status is not (PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded))
                throw AppException.Conflict($"Cannot refund a payment in '{payment.Status}' status.");

            if (invoice.TenantId != payment.TenantId)
                throw AppException.Conflict("Cross-tenant refund is forbidden.");
            if (invoice.Environment != payment.Environment)
                throw AppException.Conflict("Cross-environment refund is forbidden.");
            if (!string.Equals(invoice.Currency, payment.Currency, StringComparison.OrdinalIgnoreCase))
                throw AppException.Conflict("Cross-currency refund is forbidden.");

            var allocatedToTarget = await context.BillingPaymentAllocations
                .AsNoTracking()
                .Where(a => a.PaymentId == payment.Id
                    && a.InvoiceId == invoice.Id
                    && a.TenantId == payment.TenantId
                    && a.Environment == payment.Environment
                    && a.Currency == payment.Currency)
                .SumAsync(a => (decimal?)a.AllocatedAmount, ct) ?? 0m;

            if (allocatedToTarget <= 0m)
            {
                throw AppException.Conflict(
                    "Refund rejected: no persisted payment allocation proves this payment funded the specified invoice.");
            }

            var existingReservedOnPayment = await context.BillingRefunds
                .AsNoTracking()
                .Where(r => r.PaymentId == payment.Id
                    && (r.Status == RefundStatus.Requested || r.Status == RefundStatus.Pending || r.Status == RefundStatus.Unknown))
                .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;

            var remainingOnPayment = BillingMoney.Round(payment.Amount - payment.RefundedAmount - existingReservedOnPayment);
            if (roundedAmount > remainingOnPayment)
                throw AppException.Conflict($"Refund amount ({roundedAmount:0.00}) exceeds remaining refundable payment balance ({remainingOnPayment:0.00}).");

            var refundedAgainstInvoice = await context.BillingRefunds
                .AsNoTracking()
                .Where(r => r.PaymentId == payment.Id
                    && r.InvoiceId == invoice.Id
                    && (r.Status == RefundStatus.Confirmed
                        || r.Status == RefundStatus.Requested
                        || r.Status == RefundStatus.Pending
                        || r.Status == RefundStatus.Unknown))
                .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;

            var remainingOnAllocation = BillingMoney.Round(allocatedToTarget - refundedAgainstInvoice);
            if (roundedAmount > remainingOnAllocation)
            {
                throw AppException.Conflict(
                    $"Refund amount ({roundedAmount:0.00}) exceeds remaining refundable allocation ({remainingOnAllocation:0.00}) for this invoice.");
            }

            if (isOnlinePayment)
            {
                var gateway = await context.PaymentGateways
                    .AsNoTracking()
                    .FirstOrDefaultAsync(g => g.Key == payment.GatewayKey && g.Environment == payment.Environment, ct);

                var provider = paymentGatewayRegistry.GetProvider(payment.GatewayKey);
                if (gateway is null
                    || !gateway.IsEnabled
                    || !gateway.SupportsRefunds
                    || string.IsNullOrWhiteSpace(gateway.MerchantId)
                    || provider is not IRefundCapablePaymentGatewayProvider capableProvider
                    || !capableProvider.Capabilities.SupportsRefunds
                    || string.IsNullOrWhiteSpace(payment.ExternalPaymentId))
                {
                    throw AppException.Conflict(
                        $"Online refund is unavailable for gateway '{payment.GatewayKey}': provider refund capability/merchant identity is not configured or external payment reference is missing.");
                }

                refundProvider = capableProvider;
            }

            tenantId = payment.TenantId;
            tenantName = payment.Tenant.Name;
            invoiceNumber = invoice.InvoiceNumber;

            refund = BillingRefund.CreateRequest(
                payment,
                roundedAmount,
                request.Reason,
                actorUserId,
                invoice.Id,
                trimmedIdempotencyKey,
                fingerprint);

            context.BillingRefunds.Add(refund);

            if (!isOnlinePayment && request.ConfirmImmediately)
            {
                refund.Confirm(payment, actorUserId, request.ExternalRefundId);
                await context.SaveChangesAsync(ct);

                var creditNote = await documentIssuanceService.IssueCreditNoteAsync(
                    invoice.Id,
                    refund.Id,
                    refund.Amount,
                    request.Reason,
                    actorUserId,
                    ct);

                EntitlementTerminationResult? entitlementResult = null;
                if (invoice.TenantSubscriptionId.HasValue)
                {
                    entitlementResult = await BillingEntitlementTerminationHelper.EvaluateAndTerminateOnConfirmedInvoiceRefundAsync(
                        context,
                        invoice,
                        tenantId,
                        $"Terminated due to confirmed full refund ({refund.Id}).",
                        ct,
                        triggerPaymentId: payment.Id,
                        triggerRefundId: refund.Id,
                        actorUserId: actorUserId);
                }

                await WriteRefundAuditAsync(
                    refund,
                    invoice.InvoiceNumber,
                    payment.Status == PaymentStatus.Refunded,
                    creditNote.CreditNoteNumber,
                    entitlementResult,
                    ct);
                await context.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                return BuildDto(refund, tenantName, invoiceNumber, creditNote.Id, creditNote.CreditNoteNumber);
            }

            if (!isOnlinePayment)
            {
                await WriteRefundAuditAsync(refund, invoice.InvoiceNumber, false, null, null, ct);
                await context.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return BuildDto(refund, tenantName, invoiceNumber, null, null);
            }

            // For online refunds: persist Requested reservation and release DB locks BEFORE external gateway call.
            await context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        // Execute online gateway refund outside DB transaction
        GatewayRefundResult providerResult;
        var wasCancelled = false;
        try
        {
            providerResult = await refundProvider!.ExecuteRefundAsync(
                new GatewayRefundRequest(
                    refund.Id,
                    payment.Id,
                    payment.ExternalPaymentId!,
                    refund.Amount,
                    refund.Currency,
                    payment.Environment,
                    refund.Reason,
                    refund.IdempotencyKey ?? refund.Id.ToString("N")),
                ct);
        }
        catch (OperationCanceledException)
        {
            wasCancelled = true;
            providerResult = new GatewayRefundResult(
                RefundStatus.Unknown,
                null,
                "OPERATION_CANCELED",
                "Gateway refund call was cancelled; outcome unknown and requires reconciliation.");
        }
        catch (Exception ex)
        {
            providerResult = new GatewayRefundResult(
                RefundStatus.Unknown,
                null,
                ex.GetType().Name,
                $"Gateway refund call outcome unknown: {ex.GetType().Name}");
        }

        var settleCt = wasCancelled ? CancellationToken.None : ct;
        string? evidenceMismatchError = null;
        Guid? issuedCreditNoteId = null;
        string? issuedCreditNoteNumber = null;
        BillingRefund trackedRefund;

        await using (var settleTx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, settleCt))
        {
            await context.Tenants
                .Where(t => t.Id == tenantId)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), settleCt);
            if (invoice.TenantSubscriptionId.HasValue)
                await BillingLockHelper.LockSubscriptionAsync(context, invoice.TenantSubscriptionId.Value, settleCt);
            await BillingLockHelper.LockInvoiceAsync(context, targetInvoiceId, settleCt);
            await BillingLockHelper.LockPaymentAsync(context, request.PaymentId, settleCt);

            trackedRefund = await context.BillingRefunds
                .FirstAsync(r => r.Id == refund.Id, settleCt);
            var trackedPayment = await context.BillingPayments
                .FirstAsync(p => p.Id == request.PaymentId, settleCt);
            var trackedInvoice = await context.BillingInvoices
                .FirstAsync(i => i.Id == targetInvoiceId, settleCt);
            var gateway = await context.PaymentGateways
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.Key == trackedRefund.GatewayKey && g.Environment == trackedRefund.Environment, settleCt);

            EntitlementTerminationResult? entitlementResult = null;
            switch (providerResult.Outcome)
            {
                case RefundStatus.Confirmed:
                    if (gateway is null)
                    {
                        evidenceMismatchError = "Authoritative confirmation failed: gateway configuration not found. Manual reconciliation required.";
                        trackedRefund.MarkUnknown(actorUserId, null, evidenceMismatchError);
                        break;
                    }

                    var (isValid, mismatchReason) = BillingRefundEvidenceValidator.ValidateConfirmedEvidence(
                        trackedRefund,
                        trackedPayment,
                        gateway,
                        providerResult,
                        recordedExternalRefundId: trackedRefund.ExternalRefundId);

                    if (!isValid)
                    {
                        evidenceMismatchError = $"Authoritative confirmation failed: {mismatchReason} Manual reconciliation required.";
                        trackedRefund.MarkUnknown(actorUserId, null, evidenceMismatchError);
                        break;
                    }

                    var candidateExtId = providerResult.ExternalRefundId!.Trim();
                    var duplicateRefExists = await context.BillingRefunds
                        .AsNoTracking()
                        .AnyAsync(r => r.Id != trackedRefund.Id
                            && r.GatewayKey == trackedRefund.GatewayKey
                            && r.Environment == trackedRefund.Environment
                            && r.ExternalRefundId == candidateExtId, settleCt);
                    if (duplicateRefExists)
                    {
                        evidenceMismatchError = "Authoritative confirmation failed: ExternalRefundId is already bound to another refund. Manual reconciliation required.";
                        trackedRefund.MarkUnknown(actorUserId, null, evidenceMismatchError);
                        break;
                    }

                    trackedRefund.Confirm(trackedPayment, actorUserId, candidateExtId);
                    await context.SaveChangesAsync(settleCt);

                    var cn = await documentIssuanceService.IssueCreditNoteAsync(
                        trackedInvoice.Id,
                        trackedRefund.Id,
                        trackedRefund.Amount,
                        trackedRefund.Reason,
                        actorUserId,
                        settleCt);
                    issuedCreditNoteId = cn.Id;
                    issuedCreditNoteNumber = cn.CreditNoteNumber;

                    if (trackedInvoice.TenantSubscriptionId.HasValue)
                    {
                        entitlementResult = await BillingEntitlementTerminationHelper.EvaluateAndTerminateOnConfirmedInvoiceRefundAsync(
                            context,
                            trackedInvoice,
                            trackedPayment.TenantId,
                            $"Terminated due to confirmed full refund ({trackedRefund.Id}).",
                            settleCt,
                            triggerPaymentId: trackedPayment.Id,
                            triggerRefundId: trackedRefund.Id,
                            actorUserId: actorUserId);
                    }
                    break;

                case RefundStatus.Pending:
                    trackedRefund.MarkPending(actorUserId, providerResult.ExternalRefundId);
                    break;

                case RefundStatus.Failed:
                    var (isFailValid, failMismatchReason) = BillingRefundEvidenceValidator.ValidateFailedEvidence(
                        trackedRefund,
                        trackedPayment,
                        gateway,
                        providerResult,
                        recordedExternalRefundId: trackedRefund.ExternalRefundId);

                    if (isFailValid && !string.IsNullOrWhiteSpace(providerResult.ExternalRefundId))
                    {
                        var candidateFailExtId = providerResult.ExternalRefundId.Trim();
                        var duplicateFailRefExists = await context.BillingRefunds
                            .AsNoTracking()
                            .AnyAsync(r => r.Id != trackedRefund.Id
                                && r.GatewayKey == trackedRefund.GatewayKey
                                && r.Environment == trackedRefund.Environment
                                && r.ExternalRefundId == candidateFailExtId, settleCt);
                        if (duplicateFailRefExists)
                        {
                            isFailValid = false;
                            failMismatchReason = "ExternalRefundId is already bound to another refund.";
                        }
                    }

                    if (!isFailValid)
                    {
                        evidenceMismatchError = $"Authoritative failure verification failed: {failMismatchReason} Manual reconciliation required.";
                        trackedRefund.MarkUnknown(actorUserId, null, evidenceMismatchError);
                        break;
                    }

                    trackedRefund.Fail(providerResult.FailureMessageSafe);
                    break;

                default:
                    trackedRefund.MarkUnknown(actorUserId, providerResult.ExternalRefundId, providerResult.FailureMessageSafe);
                    break;
            }

            await WriteRefundAuditAsync(
                trackedRefund,
                trackedInvoice.InvoiceNumber,
                trackedPayment.Status == PaymentStatus.Refunded,
                issuedCreditNoteNumber,
                entitlementResult,
                settleCt);

            await context.SaveChangesAsync(settleCt);
            await settleTx.CommitAsync(settleCt);
        }

        if (wasCancelled)
            ct.ThrowIfCancellationRequested();

        if (evidenceMismatchError is not null)
            throw AppException.Conflict(evidenceMismatchError);

        return BuildDto(trackedRefund, tenantName, invoiceNumber, issuedCreditNoteId, issuedCreditNoteNumber);
    }

    private Task WriteRefundAuditAsync(
        BillingRefund refund,
        string invoiceNumber,
        bool fullRefund,
        string? creditNoteNumber,
        EntitlementTerminationResult? entitlementResult,
        CancellationToken ct)
        => auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingRefundExecuted,
                EntityType: "BillingRefund",
                EntityId: refund.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["PaymentId"] = refund.PaymentId,
                    ["InvoiceNumber"] = invoiceNumber,
                    ["Amount"] = refund.Amount,
                    ["Currency"] = refund.Currency,
                    ["Status"] = refund.Status.ToString(),
                    ["FullRefund"] = fullRefund,
                    ["CreditNoteNumber"] = creditNoteNumber,
                    ["Reason"] = refund.Reason,
                    ["EntitlementTerminated"] = entitlementResult?.Terminated ?? false,
                    ["EntitlementOutcome"] = entitlementResult?.Outcome,
                    ["FundedEntitlementId"] = entitlementResult?.FundedEntitlementId,
                    ["CurrentEntitlementId"] = entitlementResult?.CurrentEntitlementId,
                    ["EntitlementDecisionReason"] = entitlementResult?.Reason
                },
                EventKey: HistoryEventKeys.BillingRefundExecuted,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: creditNoteNumber ?? refund.Id.ToString(),
                Scope: HistoryScope.Platform,
                TenantId: refund.TenantId),
            saveChanges: false,
            ct: ct);

    private static BillingRefundDto BuildDto(
        BillingRefund refund,
        string tenantName,
        string? invoiceNumber,
        Guid? creditNoteId,
        string? creditNoteNumber)
        => new(
            refund.Id,
            refund.TenantId,
            tenantName,
            refund.PaymentId,
            refund.InvoiceId,
            invoiceNumber,
            refund.GatewayKey,
            refund.Environment,
            refund.Status,
            refund.Currency,
            refund.Amount,
            refund.Reason,
            refund.ExternalRefundId,
            refund.RequestedByUserId,
            refund.ProcessedByUserId,
            refund.RequestedAtUtc,
            refund.ConfirmedAtUtc,
            creditNoteId,
            creditNoteNumber);
}
