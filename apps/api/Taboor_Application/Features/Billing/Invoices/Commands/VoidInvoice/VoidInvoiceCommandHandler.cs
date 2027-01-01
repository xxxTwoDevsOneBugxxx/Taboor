using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoiceById;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Invoices.Commands.VoidInvoice;

public sealed class VoidInvoiceCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<VoidInvoiceCommand, BillingInvoiceDetailDto>
{
    public async Task<BillingInvoiceDetailDto> Handle(VoidInvoiceCommand request, CancellationToken ct)
    {
        var invoice = await context.BillingInvoices
            .Include(i => i.LineItems)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        if (invoice.Status == InvoiceStatus.Draft)
        {
            throw AppException.Conflict("Draft invoices cannot be voided; delete the draft instead.");
        }

        if (invoice.Status == InvoiceStatus.Void)
        {
            return GetBillingInvoiceByIdQueryHandler.MapDetail(invoice, [], []);
        }

        if (!string.Equals(invoice.ConcurrencyStamp, request.ConcurrencyStamp.Trim(), StringComparison.Ordinal))
        {
            throw AppException.Conflict("Invoice was modified by another administrator. Please reload and try again.");
        }

        var hasAllocations = await context.BillingPaymentAllocations
            .AsNoTracking()
            .AnyAsync(a => a.InvoiceId == invoice.Id, ct);

        var hasReceipts = await context.BillingReceipts
            .AsNoTracking()
            .AnyAsync(r => r.InvoiceId == invoice.Id, ct);

        var hasCreditNotes = await context.BillingCreditNotes
            .AsNoTracking()
            .AnyAsync(c => c.InvoiceId == invoice.Id, ct);

        var hasActivePayments = await context.BillingPayments
            .AsNoTracking()
            .AnyAsync(p => p.InvoiceId == invoice.Id && p.Status != PaymentStatus.Failed, ct);

        if (invoice.Status == InvoiceStatus.Paid
            || invoice.AmountPaid > 0m
            || hasAllocations
            || hasReceipts
            || hasCreditNotes
            || hasActivePayments)
        {
            throw AppException.Conflict(
                "Cannot void an invoice with recorded collections, payment allocations, receipts, credit notes, or non-failed payment attempts.");
        }

        var previousStatus = invoice.Status;
        invoice.Void(request.Reason, currentUserService.UserId);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingInvoiceVoided,
                EntityType: "BillingInvoice",
                EntityId: invoice.Id.ToString(),
                PreviousValues: new Dictionary<string, object?> { ["Status"] = previousStatus.ToString() },
                NewValues: new Dictionary<string, object?> { ["Status"] = invoice.Status.ToString(), ["VoidReason"] = invoice.VoidReason },
                EventKey: HistoryEventKeys.BillingInvoiceVoided,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: invoice.InvoiceNumber,
                Scope: HistoryScope.Platform,
                TenantId: invoice.TenantId,
                Reason: invoice.VoidReason),
            saveChanges: false,
            ct: ct);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict("Invoice was modified by another administrator. Please reload and try again.");
        }

        return GetBillingInvoiceByIdQueryHandler.MapDetail(invoice, [], []);
    }
}
