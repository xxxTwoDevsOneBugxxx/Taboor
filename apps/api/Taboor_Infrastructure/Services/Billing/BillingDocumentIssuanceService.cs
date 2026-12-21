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

public sealed class BillingDocumentIssuanceService(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    IBillingDocumentNumberAllocator numberAllocator,
    IAuditLogService auditLogService) : IBillingDocumentIssuanceService
{
    public async Task<BillingReceipt> IssueReceiptAsync(
        Guid invoiceId,
        Guid paymentId,
        CancellationToken ct = default)
    {
        var dbContext = context as DbContext
            ?? throw new InvalidOperationException("BillingDocumentIssuanceService requires EF Core DbContext.");

        var ownsTx = dbContext.Database.CurrentTransaction is null;
        await using var tx = ownsTx
            ? await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct)
            : null;

        // Canonical lock order: BillingInvoice -> BillingPayment -> BillingDocumentSequence
        await BillingLockHelper.LockInvoiceAsync(context, invoiceId, ct);
        await BillingLockHelper.LockPaymentAsync(context, paymentId, ct);

        var invoice = await context.BillingInvoices
            .FirstOrDefaultAsync(i => i.Id == invoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        if (invoice.Environment == BillingEnvironment.Live)
            throw AppException.Conflict("Live receipt issuance is blocked until Step 06 Paymob readiness is verified.");

        var payment = await context.BillingPayments
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct)
            ?? throw AppException.NotFound("Payment was not found.");

        if (invoice.TenantId != payment.TenantId)
            throw AppException.Conflict("Cross-tenant receipt issuance is forbidden.");
        if (invoice.Environment != payment.Environment)
            throw AppException.Conflict("Receipt environment mismatch.");
        if (!string.Equals(invoice.Currency, payment.Currency, StringComparison.OrdinalIgnoreCase))
            throw AppException.Conflict("Receipt currency mismatch.");
        if (invoice.Status is InvoiceStatus.Draft or InvoiceStatus.Void)
            throw AppException.Conflict($"Cannot issue a receipt for an invoice in '{invoice.Status}' status.");
        if (invoice.WorkflowType == BillingWorkflowType.Complimentary || invoice.Total == 0m)
            throw AppException.Conflict("Cannot issue a receipt for a zero-value or complimentary invoice.");
        if (payment.Status != PaymentStatus.Succeeded)
            throw AppException.Conflict($"Receipts can only be issued for confirmed Succeeded payments (current: {payment.Status}).");

        // Derive authoritative receipt amount strictly from persisted BillingPaymentAllocation records.
        var allocatedAmount = await context.BillingPaymentAllocations
            .AsNoTracking()
            .Where(a => a.InvoiceId == invoice.Id
                && a.PaymentId == payment.Id
                && a.TenantId == invoice.TenantId
                && a.Environment == invoice.Environment
                && a.Currency == invoice.Currency)
            .SumAsync(a => (decimal?)a.AllocatedAmount, ct) ?? 0m;

        if (allocatedAmount <= 0m)
        {
            throw AppException.Conflict(
                "Receipt issuance requires a persisted payment allocation associating this payment with the invoice.");
        }

        var existing = await context.BillingReceipts
            .FirstOrDefaultAsync(r => r.InvoiceId == invoiceId && r.PaymentId == paymentId, ct);
        if (existing is not null)
        {
            if (existing.Amount != BillingMoney.Round(allocatedAmount))
            {
                throw AppException.Conflict(
                    "An existing receipt for this invoice and payment has a different amount than current allocations.");
            }

            if (tx is not null) await tx.CommitAsync(ct);
            return existing;
        }

        var existingInvoiceReceiptsTotal = await context.BillingReceipts
            .AsNoTracking()
            .Where(r => r.InvoiceId == invoice.Id)
            .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;

        if (BillingMoney.Round(existingInvoiceReceiptsTotal + allocatedAmount) > invoice.Total)
        {
            throw AppException.Conflict("Aggregate receipt amounts cannot exceed the invoice total.");
        }

        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var nowUtc = DateTime.UtcNow;
        var allocatedNumber = await numberAllocator.AllocateNextAsync(
            BillingDocumentType.Receipt,
            invoice.Environment,
            settings,
            nowUtc,
            ct);

        var receipt = BillingReceipt.Create(
            invoice,
            payment,
            allocatedNumber.DocumentNumber,
            allocatedAmount,
            nowUtc,
            issuerNameEnSnapshot: invoice.IssuerNameEnSnapshot ?? settings.LegalBusinessNameEn,
            issuerNameArSnapshot: invoice.IssuerNameArSnapshot ?? settings.LegalBusinessNameAr,
            issuerAddressEnSnapshot: invoice.IssuerAddressEnSnapshot ?? settings.BillingAddressEn,
            issuerAddressArSnapshot: invoice.IssuerAddressArSnapshot ?? settings.BillingAddressAr,
            issuerCommercialRegSnapshot: invoice.IssuerCommercialRegSnapshot ?? settings.CommercialRegistrationNumber,
            issuerTaxRegSnapshot: invoice.IssuerTaxRegSnapshot ?? settings.TaxRegistrationNumber,
            issuerEmailSnapshot: invoice.IssuerEmailSnapshot ?? settings.SupportBillingEmail,
            issuerPhoneSnapshot: invoice.IssuerPhoneSnapshot ?? settings.SupportBillingPhone);

        context.BillingReceipts.Add(receipt);

        // Write audit log inside the same DB transaction so receipt + audit commit atomically.
        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingReceiptIssued,
                EntityType: "BillingReceipt",
                EntityId: receipt.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["ReceiptNumber"] = receipt.ReceiptNumber,
                    ["InvoiceNumber"] = invoice.InvoiceNumber,
                    ["Amount"] = receipt.Amount,
                    ["Currency"] = receipt.Currency,
                    ["Environment"] = receipt.Environment.ToString()
                },
                EventKey: HistoryEventKeys.BillingReceiptIssued,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: receipt.ReceiptNumber,
                Scope: HistoryScope.Platform,
                TenantId: receipt.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);

        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        return receipt;
    }

    public async Task<BillingCreditNote> IssueCreditNoteAsync(
        Guid invoiceId,
        Guid refundId,
        decimal amount,
        string reason,
        string? issuedByUserId = null,
        CancellationToken ct = default)
    {
        if (refundId == Guid.Empty)
            throw AppException.Validation("A confirmed refund identifier is required to issue a credit note.");
        if (amount <= 0m)
            throw AppException.Validation("Credit note amount must be positive.");
        if (string.IsNullOrWhiteSpace(reason))
            throw AppException.Validation("Credit note reason is required.");

        var normalizedAmount = BillingMoney.Round(amount);
        var normalizedReason = reason.Trim();

        var dbContext = context as DbContext
            ?? throw new InvalidOperationException("BillingDocumentIssuanceService requires EF Core DbContext.");

        var ownsTx = dbContext.Database.CurrentTransaction is null;
        await using var tx = ownsTx
            ? await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct)
            : null;

        // Canonical lock order: BillingInvoice -> BillingPayment -> BillingDocumentSequence
        await BillingLockHelper.LockInvoiceAsync(context, invoiceId, ct);

        var invoice = await context.BillingInvoices
            .FirstOrDefaultAsync(i => i.Id == invoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        if (invoice.Environment == BillingEnvironment.Live)
            throw AppException.Conflict("Live credit note issuance is blocked until Step 06 Paymob readiness is verified.");

        if (invoice.Status == InvoiceStatus.Draft)
            throw AppException.Conflict("Cannot issue a credit note for a Draft invoice.");

        var refund = await context.BillingRefunds
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == refundId, ct)
            ?? throw AppException.NotFound("Referenced refund was not found.");

        await BillingLockHelper.LockPaymentAsync(context, refund.PaymentId, ct);

        if (refund.TenantId != invoice.TenantId)
            throw AppException.Conflict("Cross-tenant credit note issuance is forbidden.");
        if (refund.Environment != invoice.Environment)
            throw AppException.Conflict("Credit note environment mismatch.");
        if (!string.Equals(refund.Currency, invoice.Currency, StringComparison.OrdinalIgnoreCase))
            throw AppException.Conflict("Credit note currency mismatch.");
        if (refund.Status != RefundStatus.Confirmed)
            throw AppException.Conflict("Credit notes require a Confirmed refund.");
        if (refund.InvoiceId.HasValue && refund.InvoiceId.Value != invoice.Id)
            throw AppException.Conflict("Referenced refund is associated with a different invoice.");

        // Verify the refund's payment has persisted allocation evidence for this exact invoice.
        var allocationsForPayment = await context.BillingPaymentAllocations
            .AsNoTracking()
            .Where(a => a.PaymentId == refund.PaymentId
                && a.TenantId == invoice.TenantId
                && a.Environment == invoice.Environment
                && a.Currency == invoice.Currency)
            .Select(a => new { a.InvoiceId, a.AllocatedAmount })
            .ToListAsync(ct);

        var allocatedToThisInvoice = BillingMoney.Round(
            allocationsForPayment.Where(a => a.InvoiceId == invoice.Id).Sum(a => a.AllocatedAmount));

        if (allocatedToThisInvoice <= 0m)
        {
            throw AppException.Conflict(
                "Refund's underlying payment has no allocation evidence for the specified invoice.");
        }

        var distinctAllocatedInvoices = allocationsForPayment.Select(a => a.InvoiceId).Distinct().Count();
        if (distinctAllocatedInvoices > 1 && refund.InvoiceId != invoice.Id)
        {
            throw AppException.Conflict(
                "Multi-invoice payment refund allocation is deferred to Step 10.");
        }

        var existingForPair = await context.BillingCreditNotes
            .FirstOrDefaultAsync(c => c.InvoiceId == invoice.Id && c.RefundId == refundId, ct);
        if (existingForPair is not null)
        {
            if (existingForPair.Amount == normalizedAmount
                && string.Equals(existingForPair.Reason, normalizedReason, StringComparison.Ordinal))
            {
                if (tx is not null) await tx.CommitAsync(ct);
                return existingForPair;
            }

            throw AppException.Conflict(
                "A credit note already exists for this invoice and refund with different parameters.");
        }

        var existingForRefund = await context.BillingCreditNotes
            .AsNoTracking()
            .Where(c => c.RefundId == refundId)
            .SumAsync(c => (decimal?)c.Amount, ct) ?? 0m;

        if (BillingMoney.Round(existingForRefund + normalizedAmount) > refund.Amount)
            throw AppException.Conflict("Aggregate credit notes for this refund cannot exceed the confirmed refund amount.");

        var existingForInvoice = await context.BillingCreditNotes
            .AsNoTracking()
            .Where(c => c.InvoiceId == invoice.Id)
            .SumAsync(c => (decimal?)c.Amount, ct) ?? 0m;

        if (BillingMoney.Round(existingForInvoice + normalizedAmount) > invoice.Total
            || BillingMoney.Round(existingForInvoice + normalizedAmount) > allocatedToThisInvoice)
        {
            throw AppException.Conflict("Aggregate credit notes cannot exceed the invoice total or allocated collection amount.");
        }

        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var nowUtc = DateTime.UtcNow;
        var allocated = await numberAllocator.AllocateNextAsync(
            BillingDocumentType.CreditNote,
            invoice.Environment,
            settings,
            nowUtc,
            ct);

        var creditNote = BillingCreditNote.Create(
            invoice,
            allocated.DocumentNumber,
            normalizedAmount,
            normalizedReason,
            refundId,
            issuedByUserId,
            nowUtc,
            issuerNameEnSnapshot: invoice.IssuerNameEnSnapshot ?? settings.LegalBusinessNameEn,
            issuerNameArSnapshot: invoice.IssuerNameArSnapshot ?? settings.LegalBusinessNameAr,
            issuerAddressEnSnapshot: invoice.IssuerAddressEnSnapshot ?? settings.BillingAddressEn,
            issuerAddressArSnapshot: invoice.IssuerAddressArSnapshot ?? settings.BillingAddressAr,
            issuerCommercialRegSnapshot: invoice.IssuerCommercialRegSnapshot ?? settings.CommercialRegistrationNumber,
            issuerTaxRegSnapshot: invoice.IssuerTaxRegSnapshot ?? settings.TaxRegistrationNumber);

        context.BillingCreditNotes.Add(creditNote);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingCreditNoteIssued,
                EntityType: "BillingCreditNote",
                EntityId: creditNote.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["CreditNoteNumber"] = creditNote.CreditNoteNumber,
                    ["OriginalInvoiceNumber"] = invoice.InvoiceNumber,
                    ["RefundId"] = refundId.ToString(),
                    ["Amount"] = creditNote.Amount,
                    ["Currency"] = creditNote.Currency,
                    ["Environment"] = creditNote.Environment.ToString()
                },
                EventKey: HistoryEventKeys.BillingCreditNoteIssued,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: creditNote.CreditNoteNumber,
                Scope: HistoryScope.Platform,
                TenantId: creditNote.TenantId,
                Reason: normalizedReason),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);

        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        return creditNote;
    }
}
