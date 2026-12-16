using System.Data;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Infrastructure.Services.Billing;

/// <summary>
/// Authoritative, idempotent payment confirmation & outcome processor.
/// Acquires deterministic locks (Tenant -> Invoice -> Payment), validates environment/currency/amount,
/// allocates confirmed payments to invoices, issues allocation-backed receipts, and writes atomic audit logs.
/// </summary>
public sealed class PaymentConfirmationProcessor(
    IApplicationDbContext context,
    IBillingDocumentIssuanceService documentIssuanceService,
    IAuditLogService auditLogService) : IPaymentConfirmationProcessor
{
    public async Task<PaymentConfirmationResult> ConfirmPaymentAsync(
        PaymentConfirmationRequest request,
        CancellationToken ct = default)
    {
        if (request.PaymentId == Guid.Empty)
            throw AppException.Validation(new Dictionary<string, string[]> { ["paymentId"] = ["PaymentId is required."] });

        var dbContext = context as DbContext
            ?? throw new InvalidOperationException("PaymentConfirmationProcessor requires EF Core DbContext.");

        var ownsTx = dbContext.Database.CurrentTransaction is null;
        await using var tx = ownsTx
            ? await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct)
            : null;

        // First read lightweight key metadata to acquire locks in canonical order: Tenant -> TenantSubscription -> Invoice -> Payment.
        var keyMeta = await context.BillingPayments
            .AsNoTracking()
            .Where(p => p.Id == request.PaymentId)
            .Select(p => new { p.TenantId, p.InvoiceId, p.TenantSubscriptionId })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Payment was not found.");

        await LockTenantAsync(keyMeta.TenantId, ct);
        if (keyMeta.TenantSubscriptionId.HasValue)
        {
            await BillingLockHelper.LockSubscriptionAsync(context, keyMeta.TenantSubscriptionId.Value, ct);
        }
        if (keyMeta.InvoiceId.HasValue)
        {
            await BillingLockHelper.LockInvoiceAsync(context, keyMeta.InvoiceId.Value, ct);
        }
        await BillingLockHelper.LockPaymentAsync(context, request.PaymentId, ct);

        var payment = await context.BillingPayments
            .Include(p => p.Attempts)
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == request.PaymentId, ct)
            ?? throw AppException.NotFound("Payment was not found.");

        // Idempotent fast-path if already confirmed.
        if (payment.Status == PaymentStatus.Succeeded)
        {
            BillingReceipt? existingReceipt = null;
            if (payment.InvoiceId.HasValue)
            {
                existingReceipt = await context.BillingReceipts
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r => r.InvoiceId == payment.InvoiceId.Value && r.PaymentId == payment.Id, ct);
            }

            if (tx is not null)
                await tx.CommitAsync(ct);

            return new PaymentConfirmationResult(
                payment.Id,
                payment.Status,
                AlreadyConfirmed: true,
                payment.InvoiceId,
                existingReceipt?.Id,
                existingReceipt?.ReceiptNumber);
        }

        if (payment.Status is PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded)
        {
            throw AppException.Conflict($"Cannot confirm a payment in '{payment.Status}' status.");
        }

        // Validate gateway-reported amount and currency when provided.
        if (request.VerifiedAmount.HasValue)
        {
            var roundedVerified = BillingMoney.Round(request.VerifiedAmount.Value);
            if (roundedVerified != payment.Amount)
            {
                throw AppException.Conflict(
                    $"Payment amount mismatch: expected {payment.Amount:0.00} {payment.Currency}, verified {roundedVerified:0.00}.");
            }
        }

        if (!string.IsNullOrWhiteSpace(request.VerifiedCurrency))
        {
            var normalizedVerifiedCurrency = BillingMoney.NormalizeCurrency(request.VerifiedCurrency);
            if (!string.Equals(normalizedVerifiedCurrency, payment.Currency, StringComparison.OrdinalIgnoreCase))
            {
                throw AppException.Conflict(
                    $"Payment currency mismatch: expected {payment.Currency}, verified {normalizedVerifiedCurrency}.");
            }
        }

        var attempt = payment.RecordAttempt(
            PaymentAttemptStatus.Succeeded,
            externalAttemptId: request.ExternalAttemptId ?? request.ExternalPaymentId);
        context.BillingPaymentAttempts.Add(attempt);

        payment.MarkSucceeded(
            externalPaymentId: request.ExternalPaymentId,
            externalOrderId: request.ExternalOrderId,
            paidAtUtc: request.PaidAtUtc);

        BillingReceipt? receipt = null;
        if (payment.InvoiceId.HasValue)
        {
            var invoice = await context.BillingInvoices
                .FirstOrDefaultAsync(i => i.Id == payment.InvoiceId.Value, ct)
                ?? throw AppException.NotFound("Associated invoice was not found.");

            if (invoice.TenantId != payment.TenantId)
                throw AppException.Conflict("Cross-tenant payment confirmation is forbidden.");
            if (invoice.Environment != payment.Environment)
                throw AppException.Conflict("Payment and invoice environment mismatch.");
            if (invoice.Status is InvoiceStatus.Draft or InvoiceStatus.Void)
                throw AppException.Conflict($"Cannot confirm payment for an invoice in '{invoice.Status}' status.");

            var unallocatedPayment = BillingMoney.Round(payment.Amount - payment.Allocations.Sum(a => a.AllocatedAmount));
            var allocatable = Math.Min(unallocatedPayment, invoice.OutstandingBalance);
            if (allocatable > 0m)
            {
                var allocation = payment.AllocateToInvoice(invoice, allocatable, request.ActorUserId);
                context.BillingPaymentAllocations.Add(allocation);
            }

            await context.SaveChangesAsync(ct);

            if (invoice.WorkflowType != BillingWorkflowType.Complimentary && invoice.Total > 0m)
            {
                receipt = await documentIssuanceService.IssueReceiptAsync(invoice.Id, payment.Id, ct);
            }

            // Idempotently extend/restore linked subscription when a renewal/initial invoice is fully paid.
            if (invoice.Status == InvoiceStatus.Paid
                && invoice.TenantSubscriptionId.HasValue
                && invoice.Purpose is InvoicePurpose.SubscriptionRenewal or InvoicePurpose.InitialSubscription)
            {
                var sub = await context.TenantSubscriptions
                    .FirstOrDefaultAsync(s => s.Id == invoice.TenantSubscriptionId.Value, ct);
                if (sub is not null)
                {
                    var alreadyExtendedForInvoice = sub.LastRenewalInvoiceId == invoice.Id
                        && sub.LastRenewalBilledPeriodEndUtc.HasValue
                        && sub.EndDate > sub.LastRenewalBilledPeriodEndUtc.Value;

                    if (!alreadyExtendedForInvoice &&
                        (sub.Status is SubscriptionStatus.PastDue or SubscriptionStatus.Trialing or SubscriptionStatus.Expired
                         || (sub.Status == SubscriptionStatus.Active && sub.LastRenewalInvoiceId == invoice.Id)))
                    {
                        var termHistory = sub.CompletePaidRenewal(request.ActorUserId);
                        context.TenantSubscriptionTermHistories.Add(termHistory);
                        await context.SaveChangesAsync(ct);
                    }
                }
            }
            else if (invoice.Status == InvoiceStatus.Paid
                && invoice.TenantSubscriptionId.HasValue
                && invoice.Purpose == InvoicePurpose.SubscriptionUpgrade)
            {
                var sub = await context.TenantSubscriptions
                    .FirstOrDefaultAsync(s => s.Id == invoice.TenantSubscriptionId.Value, ct);
                var upgradeLine = await context.BillingInvoiceLineItems
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.InvoiceId == invoice.Id && l.PlanId.HasValue, ct);

                if (sub is not null && upgradeLine?.PlanId is int targetPlanId)
                {
                    var targetPlan = await context.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == targetPlanId, ct);
                    var targetPrice = upgradeLine.PlanPriceId.HasValue
                        ? await context.PlanPrices.AsNoTracking().FirstOrDefaultAsync(pp => pp.Id == upgradeLine.PlanPriceId.Value, ct)
                        : null;

                    if (targetPlan is not null && targetPrice is not null)
                    {
                        var pendingScheduled = await context.ScheduledPlanChanges
                            .Where(s => s.TenantSubscriptionId == sub.Id && s.Status == ScheduledPlanChangeStatus.Pending)
                            .ToListAsync(ct);
                        foreach (var item in pendingScheduled)
                            item.Supersede();

                        var termHistory = sub.ApplyPaidUpgrade(
                            targetPlan.Id,
                            targetPrice.Id,
                            targetPlan.Name,
                            targetPrice.BillingCycle,
                            targetPrice.Amount,
                            targetPrice.Currency,
                            targetPlan.GetLimits(),
                            DateTime.UtcNow,
                            request.ActorUserId);
                        context.TenantSubscriptionTermHistories.Add(termHistory);
                        await context.SaveChangesAsync(ct);
                    }
                }
            }
        }
        else
        {
            await context.SaveChangesAsync(ct);
        }

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingPaymentConfirmed,
                EntityType: "BillingPayment",
                EntityId: payment.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["InternalReference"] = payment.InternalReference,
                    ["GatewayKey"] = payment.GatewayKey,
                    ["Environment"] = payment.Environment.ToString(),
                    ["Amount"] = payment.Amount,
                    ["Currency"] = payment.Currency,
                    ["InvoiceId"] = payment.InvoiceId,
                    ["ReceiptNumber"] = receipt?.ReceiptNumber,
                    ["Source"] = request.Source ?? "Processor"
                },
                EventKey: HistoryEventKeys.BillingPaymentConfirmed,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: payment.InternalReference,
                Scope: HistoryScope.Platform,
                TenantId: payment.TenantId),
            saveChanges: true,
            ct: ct);

        if (tx is not null)
            await tx.CommitAsync(ct);

        return new PaymentConfirmationResult(
            payment.Id,
            payment.Status,
            AlreadyConfirmed: false,
            payment.InvoiceId,
            receipt?.Id,
            receipt?.ReceiptNumber);
    }

    public async Task<PaymentStatus> RecordNonSuccessOutcomeAsync(
        PaymentOutcomeRequest request,
        CancellationToken ct = default)
    {
        if (request.PaymentId == Guid.Empty)
            throw AppException.Validation(new Dictionary<string, string[]> { ["paymentId"] = ["PaymentId is required."] });

        if (request.AttemptOutcome == PaymentAttemptStatus.Succeeded)
            throw new InvalidOperationException("Use ConfirmPaymentAsync for succeeded payment outcomes.");

        var dbContext = context as DbContext
            ?? throw new InvalidOperationException("PaymentConfirmationProcessor requires EF Core DbContext.");

        var ownsTx = dbContext.Database.CurrentTransaction is null;
        await using var tx = ownsTx
            ? await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct)
            : null;

        var tenantId = await context.BillingPayments
            .AsNoTracking()
            .Where(p => p.Id == request.PaymentId)
            .Select(p => (Guid?)p.TenantId)
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Payment was not found.");

        await LockTenantAsync(tenantId, ct);
        await BillingLockHelper.LockPaymentAsync(context, request.PaymentId, ct);

        var payment = await context.BillingPayments
            .Include(p => p.Attempts)
            .FirstOrDefaultAsync(p => p.Id == request.PaymentId, ct)
            ?? throw AppException.NotFound("Payment was not found.");

        // Never downgrade a confirmed/refunded payment on a stale/delayed non-success signal.
        if (payment.Status is PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded)
        {
            if (tx is not null)
                await tx.CommitAsync(ct);
            return payment.Status;
        }

        var attempt = payment.RecordAttempt(
            request.AttemptOutcome,
            externalAttemptId: request.ExternalAttemptId,
            failureCode: request.FailureCode,
            failureMessageSafe: request.FailureMessageSafe);
        context.BillingPaymentAttempts.Add(attempt);

        string eventKey;
        if (request.AttemptOutcome == PaymentAttemptStatus.Failed)
        {
            payment.MarkFailed();
            eventKey = HistoryEventKeys.BillingPaymentFailed;
        }
        else if (request.AttemptOutcome == PaymentAttemptStatus.Unknown)
        {
            payment.MarkUnknown();
            eventKey = HistoryEventKeys.BillingPaymentOutcomeUnknown;
        }
        else
        {
            // Pending / Initiated remains Pending and is never treated as Succeeded or Failed.
            eventKey = HistoryEventKeys.BillingPaymentOutcomeUnknown;
        }

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: eventKey,
                EntityType: "BillingPayment",
                EntityId: payment.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["InternalReference"] = payment.InternalReference,
                    ["Status"] = payment.Status.ToString(),
                    ["AttemptOutcome"] = request.AttemptOutcome.ToString(),
                    ["FailureCode"] = request.FailureCode
                },
                EventKey: eventKey,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: payment.InternalReference,
                Scope: HistoryScope.Platform,
                TenantId: payment.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);

        if (tx is not null)
            await tx.CommitAsync(ct);

        return payment.Status;
    }

    private async Task LockTenantAsync(Guid tenantId, CancellationToken ct)
    {
        await context.Tenants
            .Where(t => t.Id == tenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);
    }
}
