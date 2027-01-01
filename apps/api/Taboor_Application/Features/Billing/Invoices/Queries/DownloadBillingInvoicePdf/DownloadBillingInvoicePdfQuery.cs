using MediatR;
using Taboor_Application.Common.Interfaces.Billing;

namespace Taboor_Application.Features.Billing.Invoices.Queries.DownloadBillingInvoicePdf;

public sealed record DownloadBillingInvoicePdfQuery(
    Guid InvoiceId,
    BillingPdfLanguage Language = BillingPdfLanguage.English) : IRequest<GeneratedBillingPdf>;
