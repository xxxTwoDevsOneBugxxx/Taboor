using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Receipts.DTOs;

namespace Taboor_Application.Features.Billing.Receipts.Queries.GetBillingReceiptById;

public sealed record GetBillingReceiptByIdQuery(Guid ReceiptId) : IRequest<BillingReceiptDto>;

public sealed class GetBillingReceiptByIdQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBillingReceiptByIdQuery, BillingReceiptDto>
{
    public async Task<BillingReceiptDto> Handle(GetBillingReceiptByIdQuery request, CancellationToken ct)
    {
        return await context.BillingReceipts
            .AsNoTracking()
            .Where(r => r.Id == request.ReceiptId)
            .Select(r => new BillingReceiptDto(
                r.Id,
                r.TenantId,
                r.InvoiceId,
                r.PaymentId,
                r.ReceiptNumber,
                r.Invoice.InvoiceNumber,
                r.Environment,
                r.Currency,
                r.Amount,
                r.PaymentMethodSnapshot,
                r.PaymentReferenceSnapshot,
                r.PaymentDateUtc,
                r.IssuedAtUtc,
                r.TenantNameSnapshot,
                r.IssuerNameEnSnapshot,
                r.IssuerNameArSnapshot))
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Receipt was not found.");
    }
}

public sealed record DownloadBillingReceiptPdfQuery(
    Guid ReceiptId,
    BillingPdfLanguage Language = BillingPdfLanguage.English) : IRequest<GeneratedBillingPdf>;

public sealed class DownloadBillingReceiptPdfQueryHandler(
    IApplicationDbContext context,
    IBillingDocumentPdfGenerator pdfGenerator)
    : IRequestHandler<DownloadBillingReceiptPdfQuery, GeneratedBillingPdf>
{
    public async Task<GeneratedBillingPdf> Handle(DownloadBillingReceiptPdfQuery request, CancellationToken ct)
    {
        var receipt = await context.BillingReceipts
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == request.ReceiptId, ct)
            ?? throw AppException.NotFound("Receipt was not found.");

        var invoice = await context.BillingInvoices
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == receipt.InvoiceId, ct)
            ?? throw AppException.NotFound("Associated invoice was not found.");

        return await pdfGenerator.GenerateReceiptPdfAsync(receipt, invoice, request.Language, ct);
    }
}
