using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.CreditNotes.DTOs;

public sealed record BillingCreditNoteDto(
    Guid Id,
    Guid TenantId,
    Guid InvoiceId,
    Guid? RefundId,
    string CreditNoteNumber,
    string OriginalInvoiceNumber,
    BillingEnvironment Environment,
    string Currency,
    decimal Amount,
    string Reason,
    DateTime IssuedAtUtc,
    string? IssuedByUserId,
    string? TenantNameSnapshot,
    string? IssuerNameEnSnapshot,
    string? IssuerNameArSnapshot);
