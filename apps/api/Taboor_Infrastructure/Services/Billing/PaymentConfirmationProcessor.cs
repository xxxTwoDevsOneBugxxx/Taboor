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

        Guid? subscriptionIdToLock = keyMeta.TenantSubscriptionId;
        if (!subscriptionIdToLock.HasValue && keyMeta.InvoiceId.HasValue)
        {
            subscriptionIdToLock = await context.BillingInvoices
                .AsNoTracking()
                .Where(i => i.Id == keyMeta.InvoiceId.Value)
                .Select(i => i.TenantSubscriptionId)
                .FirstOrDefaultAsync(ct);
        }

        await LockTenantAsync(keyMeta.TenantId, ct);
        if (subscriptionIdToLock.HasValue)
        {
            await BillingLockHelper.LockSubscriptionAsync(context, subscriptionIdToLock.Value, ct);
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

        // Apply the same Paymob evidence requirement to inquiry, webhook, and any future caller.
        // Validate before the idempotent fast-path so conflicting replays cannot be accepted.
        if (payment.GatewayKey == "paymob")
        {
            var integrationId = await context.PaymentGateways.AsNoTracking()
                .Where(g => g.Key == payment.GatewayKey && g.Environment == payment.Environment)
                .Select(g => g.IntegrationId)
                .FirstOrDefaultAsync(ct);
            if (!PaymobPaymentEvidenceValidator.IsValid(payment, integrationId, request))
                throw AppException.Conflict("Paymob confirmation evidence is incomplete or does not match this payment.");
        }

        // Idempotent fast-path if already confirmed.
        if (payment.Status == PaymentStatus.Succeeded)
        {
            if (!string.IsNullOrWhiteSpace(payment.ExternalPaymentId)
                && !string.IsNullOrWhiteSpace(request.ExternalPaymentId)
                && !string.Equals(payment.ExternalPaymentId, request.ExternalPaymentId.Trim(), StringComparison.Ordinal))
            {
                throw AppException.Conflict(
                    "Payment is already confirmed with a different external payment ID.");
            }

            if (!string.IsNullOrWhiteSpace(payment.ExternalOrderId)
                && !string.IsNullOrWhiteSpace(request.ExternalOrderId)
                && !string.Equals(payment.ExternalOrderId, request.ExternalOrderId.Trim(), StringComparison.Ordinal))
            {
                throw AppException.Conflict(
                    "Payment is already confirmed with a different external order ID.");
            }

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

        // Prevent overwriting previously persisted external transaction/order bindings with conflicting IDs.
        if (!string.IsNullOrWhiteSpace(payment.ExternalOrderId)
            && !string.IsNullOrWhiteSpace(request.ExternalOrderId)
            && !string.Equals(payment.ExternalOrderId, request.ExternalOrderId.Trim(), StringComparison.Ordinal))
        {
            throw AppException.Conflict("Confirmed external order ID does not match persisted payment order ID.");
        }

        if (string.IsNullOrWhiteSpace(payment.ExternalOrderId)
            && !string.IsNullOrWhiteSpace(request.ExternalOrderId))
        {
            var incomingOrderId = request.ExternalOrderId.Trim();
            var orderClaimedByOther = await context.BillingPayments
                .AsNoTracking()
                .AnyAsync(
                    p => p.GatewayKey == payment.GatewayKey
                        && p.Environment == payment.Environment
                        && p.ExternalOrderId == incomingOrderId
                        && p.Id != payment.Id,
                    ct);
            if (orderClaimedByOther)
                throw AppException.Conflict("External order ID is already bound to a different payment.");
        }

        if (!string.IsNullOrWhiteSpace(payment.ExternalPaymentId)
            && !string.IsNullOrWhiteSpace(request.ExternalPaymentId)
            && !string.Equals(payment.ExternalPaymentId, request.ExternalPaymentId.Trim(), StringComparison.Ordinal))
        {
            throw AppException.Conflict("Confirmed external payment ID does not match persisted payment ID.");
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
        EntitlementBindingResult? bindingResult = null;
        decimal allocatedAmount = 0m;
        decimal unallocatedExcessAmount = 0m;
        Guid? overpaymentCreditEntryId = null;
        var lateOverpaymentRequiresReconciliation = false;
        if (payment.InvoiceId.HasValue)
        {
            var invoice = await context.BillingInvoices
                .FirstOrDefaultAsync(i => i.Id == payment.InvoiceId.Value, ct)
                ?? throw AppException.NotFound("Associated invoice was not found.");

            if (invoice.TenantId != payment.TenantId)
                throw AppException.Conflict("Cross-tenant payment confirmation is forbidden.");
            if (invoice.Environment != payment.Environment)
                throw AppException.Conflict("Payment and invoice environment mismatch.");
            if (!string.Equals(invoice.Currency, payment.Currency, StringComparison.Ordinal))
                throw AppException.Conflict("Payment and invoice currency mismatch.");
            if (invoice.Status is InvoiceStatus.Draft or InvoiceStatus.Void)
                throw AppException.Conflict($"Cannot confirm payment for an invoice in '{invoice.Status}' status.");

            var unallocatedPayment = BillingMoney.Round(payment.Amount - payment.Allocations.Sum(a => a.AllocatedAmount));
            var allocatable = Math.Min(unallocatedPayment, invoice.OutstandingBalance);
            if (allocatable > 0m)
            {
                var allocation = payment.AllocateToInvoice(invoice, allocatable, request.ActorUserId);
                context.BillingPaymentAllocations.Add(allocation);
                allocatedAmount = allocatable;
            }

            // P11-01: Preserve genuine external collection even when the invoice was already settled (or only
            // partially open). Never over-allocate, discard, or roll back verified external funds.
            unallocatedExcessAmount = BillingMoney.Round(unallocatedPayment - allocatedAmount);
            if (unallocatedExcessAmount > 0m)
            {
                lateOverpaymentRequiresReconciliation = true;
                overpaymentCreditEntryId = await EnsureLateOverpaymentCreditAsync(
                    invoice, payment, unallocatedExcessAmount, request.ActorUserId, ct);
                await EnsureLateOverpaymentDiscrepancyAsync(
                    invoice,
                    payment,
                    allocatedAmount,
                    unallocatedExcessAmount,
                    overpaymentCreditEntryId.Value,
                    request.ActorUserId,
                    ct);
            }

            // Mark this payment's OnlinePaymentLink as Used; expire any other active links once invoice is Paid.
            var invoiceActiveLinks = await context.OnlinePaymentLinks
                .Where(l => l.InvoiceId == invoice.Id
                    && l.Environment == invoice.Environment
                    && l.Status == OnlinePaymentLinkStatus.Active)
                .ToListAsync(ct);

            foreach (var activeLink in invoiceActiveLinks)
            {
                if (activeLink.RelatedPaymentId == payment.Id)
                {
                    activeLink.MarkUsed(payment.Id);
                }
                else if (invoice.Status == InvoiceStatus.Paid)
                {
                    activeLink.MarkExpired();
                }
            }

            await context.SaveChangesAsync(ct);

            // Receipt issuance requires persisted allocation evidence > 0. Skip when late payment had zero
            // allocatable balance so verified provider success is preserved with a reconciliation discrepancy.
            if (allocatedAmount > 0m && invoice.WorkflowType != BillingWorkflowType.Complimentary && invoice.Total > 0m)
            {
                receipt = await documentIssuanceService.IssueReceiptAsync(invoice.Id, payment.Id, ct);
            }

            // Idempotently extend/upgrade linked subscription and bind FundedEntitlementId when this payment
            // actually contributed to settling the invoice.
            if (allocatedAmount > 0m
                && invoice.Status == InvoiceStatus.Paid
                && invoice.TenantSubscriptionId.HasValue
                && invoice.Purpose is InvoicePurpose.SubscriptionRenewal
                    or InvoicePurpose.InitialSubscription
                    or InvoicePurpose.SubscriptionUpgrade)
            {
                bindingResult = await BillingEntitlementTerminationHelper.BindSubscriptionEntitlementOnInvoicePaidAsync(
                    context,
                    invoice,
                    request.ActorUserId,
                    ct,
                    paymentId: payment.Id,
                    providerKey: payment.GatewayKey);
                await context.SaveChangesAsync(ct);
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
                    ["AllocatedAmount"] = allocatedAmount,
                    ["UnallocatedExcessAmount"] = unallocatedExcessAmount,
                    ["OverpaymentCreditEntryId"] = overpaymentCreditEntryId,
                    ["ReceiptNumber"] = receipt?.ReceiptNumber,
                    ["Source"] = request.Source ?? "Processor",
                    ["EntitlementBound"] = bindingResult?.Bound ?? false,
                    ["EntitlementBindingOutcome"] = bindingResult?.Outcome,
                    ["IntendedBaseEntitlementId"] = bindingResult?.IntendedBaseEntitlementId,
                    ["FundedEntitlementId"] = bindingResult?.FundedEntitlementId,
                    ["CurrentEntitlementId"] = bindingResult?.CurrentEntitlementId,
                    ["RequiresReconciliation"] = (bindingResult?.RequiresReconciliation ?? false) || lateOverpaymentRequiresReconciliation,
                    ["EntitlementBindingReason"] = bindingResult?.Reason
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

    private async Task EnsureLateOverpaymentDiscrepancyAsync(
        BillingInvoice invoice,
        BillingPayment payment,
        decimal allocatedAmount,
        decimal excessAmount,
        Guid creditEntryId,
        string? actorUserId,
        CancellationToken ct)
    {
        var prefix = $"[LateOverpayment:{invoice.InvoiceNumber}:{payment.Id:N}]";
        var alreadyOpen = await context.ReconciliationDiscrepancies
            .AsNoTracking()
            .AnyAsync(d => d.TenantId == invoice.TenantId
                && d.Environment == invoice.Environment
                && d.PaymentId == payment.Id
                && d.DiscrepancyType == ReconciliationDiscrepancyType.AmountMismatch
                && d.Status == ReconciliationDiscrepancyStatus.Open
                && d.Summary.StartsWith(prefix), ct);

        if (alreadyOpen)
            return;

        var nowUtc = DateTime.UtcNow;
        var rawSummary =
            $"{prefix} Verified external payment ({payment.Amount:0.00} {payment.Currency}) left {excessAmount:0.00} {payment.Currency} unallocated (allocated {allocatedAmount:0.00} {payment.Currency}) because invoice '{invoice.InvoiceNumber}' had insufficient remaining balance. Excess was credited to ledger entry {creditEntryId:N}; review the duplicate collection.";
        var summary = rawSummary.Length <= 500 ? rawSummary : rawSummary[..500];

        var run = ReconciliationRun.Start(invoice.Environment, payment.GatewayKey, nowUtc, nowUtc, actorUserId);
        var discrepancy = run.AddDiscrepancy(
            invoice.TenantId,
            payment.Id,
            invoice.InvoiceNumber,
            ReconciliationDiscrepancyType.AmountMismatch,
            allocatedAmount,
            payment.Amount,
            payment.Currency,
            summary);
        run.Complete(1, 1);

        context.ReconciliationRuns.Add(run);
        context.ReconciliationDiscrepancies.Add(discrepancy);
    }

    private async Task<Guid> EnsureLateOverpaymentCreditAsync(
        BillingInvoice invoice,
        BillingPayment payment,
        decimal excessAmount,
        string? actorUserId,
        CancellationToken ct)
    {
        // Tenant, subscription, invoice, and payment are already locked by ConfirmPaymentAsync.
        var balanceId = await context.TenantAccountCreditBalances.AsNoTracking()
            .Where(b => b.TenantId == payment.TenantId
                && b.Environment == payment.Environment
                && b.Currency == payment.Currency)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);

        if (!balanceId.HasValue)
        {
            var created = TenantAccountCreditBalance.Create(payment.TenantId, payment.Environment, payment.Currency);
            context.TenantAccountCreditBalances.Add(created);
            await context.SaveChangesAsync(ct);
            balanceId = created.Id;
        }

        await BillingLockHelper.LockAccountCreditBalanceAsync(context, balanceId.Value, ct);
        var balance = await context.TenantAccountCreditBalances.FirstAsync(b => b.Id == balanceId.Value, ct);
        var key = $"late-overpayment:{payment.Id:N}";
        var fingerprint = BillingEntitlementTerminationHelper.ComputeRequestFingerprint(
            "LateOverpayment", payment.Id, invoice.Id, payment.TenantId,
            payment.Environment, payment.Currency, excessAmount);

        var existing = await context.TenantAccountCreditLedgerEntries.AsNoTracking()
            .FirstOrDefaultAsync(e => e.AccountCreditBalanceId == balance.Id && e.IdempotencyKey == key, ct);
        if (existing is not null)
        {
            if (existing.SourceType != AccountCreditSourceType.Overpayment
                || existing.ReferenceType != nameof(BillingPayment)
                || existing.ReferenceId != payment.Id
                || existing.TenantId != payment.TenantId
                || existing.Environment != payment.Environment
                || existing.Currency != payment.Currency
                || existing.AmountDelta != excessAmount
                || existing.RequestFingerprint != fingerprint)
                throw AppException.Conflict("Recorded overpayment credit conflicts with the verified payment.");
            return existing.Id;
        }

        var entry = balance.Credit(
            excessAmount,
            AccountCreditSourceType.Overpayment,
            $"Late payment excess for invoice {invoice.InvoiceNumber}",
            actorUserId,
            nameof(BillingPayment),
            payment.Id,
            key,
            fingerprint);
        context.TenantAccountCreditLedgerEntries.Add(entry);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingAccountCreditAdjusted,
                EntityType: "TenantAccountCreditBalance",
                EntityId: balance.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["SourceType"] = AccountCreditSourceType.Overpayment.ToString(),
                    ["PaymentId"] = payment.Id,
                    ["InvoiceId"] = invoice.Id,
                    ["LedgerEntryId"] = entry.Id,
                    ["Amount"] = excessAmount,
                    ["Currency"] = payment.Currency,
                    ["Environment"] = payment.Environment.ToString()
                },
                EventKey: HistoryEventKeys.BillingAccountCreditAdjusted,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: invoice.InvoiceNumber,
                Scope: HistoryScope.Platform,
                TenantId: payment.TenantId),
            saveChanges: false,
            ct: ct);

        return entry.Id;
    }
}
