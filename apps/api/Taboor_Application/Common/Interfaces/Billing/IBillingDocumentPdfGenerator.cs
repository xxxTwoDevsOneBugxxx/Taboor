using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Common.Interfaces.Billing;

public enum BillingPdfLanguage
{
    English = 1,
    Arabic = 2
}

public sealed record GeneratedBillingPdf(
    byte[] Content,
    string FileName,
    string ContentType = "application/pdf");

public interface IBillingDocumentPdfGenerator
{
    Task<GeneratedBillingPdf> GenerateInvoicePdfAsync(
        BillingInvoice invoice,
        BillingPdfLanguage language,
        CancellationToken ct = default);

    Task<GeneratedBillingPdf> GenerateReceiptPdfAsync(
        BillingReceipt receipt,
        BillingInvoice invoice,
        BillingPdfLanguage language,
        CancellationToken ct = default);

    Task<GeneratedBillingPdf> GenerateCreditNotePdfAsync(
        BillingCreditNote creditNote,
        BillingInvoice invoice,
        BillingPdfLanguage language,
        CancellationToken ct = default);
}
