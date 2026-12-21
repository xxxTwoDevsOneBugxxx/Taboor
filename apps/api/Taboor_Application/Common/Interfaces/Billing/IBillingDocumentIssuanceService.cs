using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Common.Interfaces.Billing;

/// <summary>
/// Reusable internal financial document issuance foundations.
/// Receipts derive amounts exclusively from persisted BillingPaymentAllocation evidence.
/// Credit notes require confirmed BillingRefund evidence associated with the original invoice.
/// </summary>
public interface IBillingDocumentIssuanceService
{
    Task<BillingReceipt> IssueReceiptAsync(
        Guid invoiceId,
        Guid paymentId,
        CancellationToken ct = default);

    Task<BillingCreditNote> IssueCreditNoteAsync(
        Guid invoiceId,
        Guid refundId,
        decimal amount,
        string reason,
        string? issuedByUserId = null,
        CancellationToken ct = default);
}
