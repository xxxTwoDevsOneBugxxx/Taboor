using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Invoices.Commands.DeleteDraftInvoice;

public sealed class DeleteDraftInvoiceCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<DeleteDraftInvoiceCommand>
{
    public async Task Handle(DeleteDraftInvoiceCommand request, CancellationToken ct)
    {
        var invoice = await context.BillingInvoices
            .Include(i => i.LineItems)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        if (invoice.Status != InvoiceStatus.Draft)
            throw AppException.Conflict("Issued or voided invoices cannot be deleted.");

        if (!string.Equals(invoice.ConcurrencyStamp, request.ConcurrencyStamp.Trim(), StringComparison.Ordinal))
            throw AppException.Conflict("Invoice was modified by another administrator. Please reload and try again.");

        var draftRef = invoice.InvoiceNumber;
        var tenantId = invoice.TenantId;
        var invoiceId = invoice.Id;

        if (invoice.LineItems.Count > 0)
        {
            context.BillingInvoiceLineItems.RemoveRange(invoice.LineItems);
        }
        context.BillingInvoices.Remove(invoice);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingInvoiceDraftDeleted,
                EntityType: "BillingInvoice",
                EntityId: invoiceId.ToString(),
                PreviousValues: new Dictionary<string, object?> { ["DraftReference"] = draftRef },
                EventKey: HistoryEventKeys.BillingInvoiceDraftDeleted,
                ActionKey: HistoryActionKeys.Delete,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: draftRef,
                Scope: HistoryScope.Platform,
                TenantId: tenantId),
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
    }
}
