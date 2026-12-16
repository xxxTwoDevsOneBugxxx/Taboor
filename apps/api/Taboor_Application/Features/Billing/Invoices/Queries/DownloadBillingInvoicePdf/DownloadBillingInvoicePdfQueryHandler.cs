using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;

namespace Taboor_Application.Features.Billing.Invoices.Queries.DownloadBillingInvoicePdf;

public sealed class DownloadBillingInvoicePdfQueryHandler(
    IApplicationDbContext context,
    IBillingDocumentPdfGenerator pdfGenerator)
    : IRequestHandler<DownloadBillingInvoicePdfQuery, GeneratedBillingPdf>
{
    public async Task<GeneratedBillingPdf> Handle(DownloadBillingInvoicePdfQuery request, CancellationToken ct)
    {
        var invoice = await context.BillingInvoices
            .AsNoTracking()
            .Include(i => i.LineItems)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        return await pdfGenerator.GenerateInvoicePdfAsync(invoice, request.Language, ct);
    }
}
