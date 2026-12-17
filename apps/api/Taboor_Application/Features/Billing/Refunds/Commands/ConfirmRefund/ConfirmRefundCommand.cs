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

namespace Taboor_Application.Features.Billing.Refunds.Commands.ConfirmRefund;

public sealed record ConfirmRefundCommand(
    Guid RefundId,
    string? ExternalRefundId = null) : IRequest<BillingRefundDto>;

public sealed class ConfirmRefundValidator : AbstractValidator<ConfirmRefundCommand>
{
    public ConfirmRefundValidator()
    {
        RuleFor(x => x.RefundId).NotEmpty();
        RuleFor(x => x.ExternalRefundId).MaximumLength(128);
    }
}

public sealed class ConfirmRefundCommandHandler(
    IApplicationDbContext context,
    IBillingDocumentIssuanceService documentIssuanceService,
    IPaymentGatewayRegistry paymentGatewayRegistry,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<ConfirmRefundCommand, BillingRefundDto>
{
    public async Task<BillingRefundDto> Handle(ConfirmRefundCommand request, CancellationToken ct)
    {
        var actorUserId = currentUserService.UserId ?? "system";

        var meta = await context.BillingRefunds
            .AsNoTracking()
            .Where(r => r.Id == request.RefundId)
            .Select(r => new
            {
                r.Id,
                r.TenantId,
                TenantName = r.Tenant.Name,
                r.PaymentId,
                r.InvoiceId,
                r.GatewayKey,
                r.Environment,
                r.Currency,
                r.Amount,
                r.Status,
                r.ExternalRefundId,
                r.IdempotencyKey,
                r.Reason,
                r.RequestedByUserId,
                r.ProcessedByUserId,
                r.RequestedAtUtc,
                r.ConfirmedAtUtc,
                PaymentTenantId = r.Payment.TenantId,
                PaymentEnv = r.Payment.Environment,
                PaymentCurrency = r.Payment.Currency,
                PaymentExternalId = r.Payment.ExternalPaymentId,
                PaymentSubId = r.Payment.TenantSubscriptionId
            })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Refund was not found.");

        if (meta.Status == RefundStatus.Failed)
            throw AppException.Conflict("Cannot confirm a failed refund.");

        if (meta.Status == RefundStatus.Confirmed)
        {
            var existingInvNumber = meta.InvoiceId.HasValue
                ? await context.BillingInvoices.AsNoTracking()
                    .Where(i => i.Id == meta.InvoiceId.Value)
                    .Select(i => i.InvoiceNumber)
                    .FirstOrDefaultAsync(ct)
                : null;
            var existingCn = await context.BillingCreditNotes.AsNoTracking()
                .Where(cn => cn.RefundId == meta.Id)
                .Select(cn => new { cn.Id, cn.CreditNoteNumber })
                .FirstOrDefaultAsync(ct);

            return new BillingRefundDto(
                meta.Id, meta.TenantId, meta.TenantName, meta.PaymentId, meta.InvoiceId,
                existingInvNumber, meta.GatewayKey, meta.Environment, meta.Status,
                meta.Currency, meta.Amount, meta.Reason, meta.ExternalRefundId,
                meta.RequestedByUserId, meta.ProcessedByUserId, meta.RequestedAtUtc,
                meta.ConfirmedAtUtc, existingCn?.Id, existingCn?.CreditNoteNumber);
        }

        if (meta.PaymentTenantId != meta.TenantId)
            throw AppException.Conflict("Cross-tenant refund confirmation is forbidden.");
        if (meta.PaymentEnv != meta.Environment)
            throw AppException.Conflict("Cross-environment refund confirmation is forbidden.");
        if (!string.Equals(meta.PaymentCurrency, meta.Currency, StringComparison.OrdinalIgnoreCase))
            throw AppException.Conflict("Cross-currency refund confirmation is forbidden.");

        if (!meta.InvoiceId.HasValue)
            throw AppException.Conflict("Refund confirmation requires a target invoice with allocation evidence.");

        var isOnline = !string.Equals(meta.GatewayKey, "manual", StringComparison.OrdinalIgnoreCase);
        var requestedExtRef = string.IsNullOrWhiteSpace(request.ExternalRefundId) ? null : request.ExternalRefundId.Trim();
        var recordedExtRef = string.IsNullOrWhiteSpace(meta.ExternalRefundId) ? null : meta.ExternalRefundId.Trim();
        string? effectiveExternalRef = recordedExtRef ?? requestedExtRef;
        GatewayRefundResult? verifiedOnlineResult = null;

        if (isOnline)
        {
            if (recordedExtRef is not null
                && requestedExtRef is not null
                && !string.Equals(recordedExtRef, requestedExtRef, StringComparison.Ordinal))
            {
                throw AppException.Conflict(
                    "Cannot substitute a different ExternalRefundId for an existing provider refund.");
            }

            var gatewayPre = await context.PaymentGateways
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.Key == meta.GatewayKey && g.Environment == meta.Environment, ct);

            var provider = paymentGatewayRegistry.GetProvider(meta.GatewayKey);
            if (gatewayPre is null
                || !gatewayPre.IsEnabled
                || !gatewayPre.SupportsRefunds
                || provider is not IRefundCapablePaymentGatewayProvider refundProvider
                || !refundProvider.Capabilities.SupportsRefunds
                || string.IsNullOrWhiteSpace(meta.PaymentExternalId))
            {
                throw AppException.Conflict(
                    $"Online refund verification is unavailable for gateway '{meta.GatewayKey}'.");
            }

            if (effectiveExternalRef is not null)
            {
                var ownedByAnother = await context.BillingRefunds
                    .AsNoTracking()
                    .AnyAsync(r => r.Id != meta.Id
                        && r.GatewayKey == meta.GatewayKey
                        && r.Environment == meta.Environment
                        && r.ExternalRefundId == effectiveExternalRef, ct);
                if (ownedByAnother)
                {
                    throw AppException.Conflict(
                        "Supplied ExternalRefundId belongs to another refund record.");
                }
            }

            try
            {
                verifiedOnlineResult = await refundProvider.VerifyRefundAsync(
                    new GatewayRefundVerificationRequest(
                        meta.Id,
                        effectiveExternalRef,
                        meta.PaymentExternalId,
                        meta.IdempotencyKey,
                        meta.Environment),
                    ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                verifiedOnlineResult = new GatewayRefundResult(
                    RefundStatus.Unknown,
                    effectiveExternalRef,
                    ex.GetType().Name,
                    $"Gateway refund verification outcome unknown: {ex.GetType().Name}");
            }
        }

        string? postCommitConflictError = null;
        BillingRefundDto? responseDto = null;

        await using (var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
        {
            await context.Tenants
                .Where(t => t.Id == meta.TenantId)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);
            if (meta.PaymentSubId.HasValue)
                await BillingLockHelper.LockSubscriptionAsync(context, meta.PaymentSubId.Value, ct);
            await BillingLockHelper.LockInvoiceAsync(context, meta.InvoiceId.Value, ct);
            await BillingLockHelper.LockPaymentAsync(context, meta.PaymentId, ct);

            var refund = await context.BillingRefunds
                .Include(r => r.Tenant)
                .FirstAsync(r => r.Id == request.RefundId, ct);
            var payment = await context.BillingPayments
                .FirstAsync(p => p.Id == refund.PaymentId, ct);
            var invoice = await context.BillingInvoices
                .FirstOrDefaultAsync(i => i.Id == refund.InvoiceId!.Value, ct)
                ?? throw AppException.NotFound("Target invoice was not found.");

            if (refund.Status == RefundStatus.Confirmed)
            {
                var existingCn = await context.BillingCreditNotes
                    .AsNoTracking()
                    .Where(cn => cn.RefundId == refund.Id)
                    .Select(cn => new { cn.Id, cn.CreditNoteNumber })
                    .FirstOrDefaultAsync(ct);

                responseDto = new BillingRefundDto(
                    refund.Id, refund.TenantId, refund.Tenant.Name, refund.PaymentId, refund.InvoiceId,
                    invoice.InvoiceNumber, refund.GatewayKey, refund.Environment, refund.Status,
                    refund.Currency, refund.Amount, refund.Reason, refund.ExternalRefundId,
                    refund.RequestedByUserId, refund.ProcessedByUserId, refund.RequestedAtUtc,
                    refund.ConfirmedAtUtc, existingCn?.Id, existingCn?.CreditNoteNumber);
                await tx.CommitAsync(ct);
                return responseDto;
            }

            if (refund.Status == RefundStatus.Failed)
                throw AppException.Conflict("Cannot confirm a failed refund.");

            if (invoice.TenantId != payment.TenantId || invoice.TenantId != refund.TenantId)
                throw AppException.Conflict("Cross-tenant refund confirmation is forbidden.");
            if (invoice.Environment != payment.Environment || invoice.Environment != refund.Environment)
                throw AppException.Conflict("Cross-environment refund confirmation is forbidden.");
            if (!string.Equals(invoice.Currency, payment.Currency, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(invoice.Currency, refund.Currency, StringComparison.OrdinalIgnoreCase))
            {
                throw AppException.Conflict("Cross-currency refund confirmation is forbidden.");
            }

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
                    "Refund confirmation rejected: no persisted payment allocation proves this payment funded the specified invoice.");
            }

            if (isOnline)
            {
                var gateway = await context.PaymentGateways
                    .AsNoTracking()
                    .FirstOrDefaultAsync(g => g.Key == refund.GatewayKey && g.Environment == refund.Environment, ct);

                if (verifiedOnlineResult!.Outcome == RefundStatus.Failed)
                {
                    refund.Fail(verifiedOnlineResult.FailureMessageSafe);
                    postCommitConflictError = verifiedOnlineResult.FailureMessageSafe ?? "Provider reported refund failed.";
                }
                else if (verifiedOnlineResult.Outcome != RefundStatus.Confirmed)
                {
                    if (verifiedOnlineResult.Outcome == RefundStatus.Pending)
                        refund.MarkPending(actorUserId, verifiedOnlineResult.ExternalRefundId);
                    else
                        refund.MarkUnknown(actorUserId, verifiedOnlineResult.ExternalRefundId, verifiedOnlineResult.FailureMessageSafe);

                    postCommitConflictError = $"Online refund is still '{verifiedOnlineResult.Outcome}' at provider.";
                }
                else
                {
                    var (isValid, mismatchReason) = gateway is null
                        ? (false, "Gateway configuration not found.")
                        : BillingRefundEvidenceValidator.ValidateConfirmedEvidence(
                            refund,
                            payment,
                            gateway,
                            verifiedOnlineResult,
                            expectedExternalRefundId: effectiveExternalRef);

                    if (!isValid)
                    {
                        var reasonSafe = $"Authoritative confirmation failed: {mismatchReason} Manual reconciliation required.";
                        refund.MarkUnknown(actorUserId, null, reasonSafe);
                        postCommitConflictError = reasonSafe;
                    }
                    else
                    {
                        var verifiedExtId = verifiedOnlineResult.ExternalRefundId!.Trim();
                        var dupExt = await context.BillingRefunds
                            .AsNoTracking()
                            .AnyAsync(r => r.Id != refund.Id
                                && r.GatewayKey == refund.GatewayKey
                                && r.Environment == refund.Environment
                                && r.ExternalRefundId == verifiedExtId, ct);
                        if (dupExt)
                        {
                            var reasonSafe = "Authoritative confirmation failed: ExternalRefundId is already bound to another refund.";
                            refund.MarkUnknown(actorUserId, null, reasonSafe);
                            postCommitConflictError = reasonSafe;
                        }
                    }
                }
            }

            if (postCommitConflictError is not null)
            {
                await auditLogService.WriteAsync(
                    new AuditLogEntry(
                        Action: HistoryEventKeys.BillingRefundExecuted,
                        EntityType: "BillingRefund",
                        EntityId: refund.Id.ToString(),
                        NewValues: new Dictionary<string, object?>
                        {
                            ["PaymentId"] = refund.PaymentId,
                            ["InvoiceNumber"] = invoice.InvoiceNumber,
                            ["Amount"] = refund.Amount,
                            ["Status"] = refund.Status.ToString(),
                            ["FailureReasonSafe"] = postCommitConflictError
                        },
                        EventKey: HistoryEventKeys.BillingRefundExecuted,
                        ActionKey: HistoryActionKeys.Update,
                        ModuleKey: HistoryModuleKeys.Billing,
                        ResourceNameSnapshot: refund.Id.ToString(),
                        Scope: HistoryScope.Platform,
                        TenantId: refund.TenantId),
                    saveChanges: false,
                    ct: ct);

                await context.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                throw AppException.Conflict(postCommitConflictError);
            }

            var finalExternalRefundId = verifiedOnlineResult?.ExternalRefundId?.Trim() ?? requestedExtRef;
            refund.Confirm(payment, actorUserId, finalExternalRefundId);
            await context.SaveChangesAsync(ct);

            var cn = await documentIssuanceService.IssueCreditNoteAsync(
                invoice.Id,
                refund.Id,
                refund.Amount,
                refund.Reason,
                actorUserId,
                ct);

            if (payment.Status == PaymentStatus.Refunded && invoice.TenantSubscriptionId.HasValue)
            {
                await BillingEntitlementTerminationHelper.TerminateSubscriptionIfCurrentPeriodAsync(
                    context,
                    invoice.TenantSubscriptionId.Value,
                    invoice,
                    $"Terminated due to confirmed full refund ({refund.Id}).",
                    ct);
            }

            await auditLogService.WriteAsync(
                new AuditLogEntry(
                    Action: HistoryEventKeys.BillingRefundExecuted,
                    EntityType: "BillingRefund",
                    EntityId: refund.Id.ToString(),
                    NewValues: new Dictionary<string, object?>
                    {
                        ["PaymentId"] = refund.PaymentId,
                        ["InvoiceNumber"] = invoice.InvoiceNumber,
                        ["Amount"] = refund.Amount,
                        ["Status"] = refund.Status.ToString(),
                        ["CreditNoteNumber"] = cn.CreditNoteNumber
                    },
                    EventKey: HistoryEventKeys.BillingRefundExecuted,
                    ActionKey: HistoryActionKeys.Update,
                    ModuleKey: HistoryModuleKeys.Billing,
                    ResourceNameSnapshot: cn.CreditNoteNumber,
                    Scope: HistoryScope.Platform,
                    TenantId: refund.TenantId),
                saveChanges: false,
                ct: ct);

            await context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            responseDto = new BillingRefundDto(
                refund.Id, refund.TenantId, refund.Tenant.Name, refund.PaymentId, refund.InvoiceId,
                invoice.InvoiceNumber, refund.GatewayKey, refund.Environment, refund.Status,
                refund.Currency, refund.Amount, refund.Reason, refund.ExternalRefundId,
                refund.RequestedByUserId, refund.ProcessedByUserId, refund.RequestedAtUtc,
                refund.ConfirmedAtUtc, cn.Id, cn.CreditNoteNumber);
        }

        return responseDto;
    }
}
