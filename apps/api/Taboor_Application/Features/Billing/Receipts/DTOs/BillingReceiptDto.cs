using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Receipts.DTOs;

public sealed record BillingReceiptDto(
    Guid Id,
    Guid TenantId,
    Guid InvoiceId,
    Guid PaymentId,
    string ReceiptNumber,
    string InvoiceNumber,
    BillingEnvironment Environment,
    string Currency,
    decimal Amount,
    string PaymentMethodSnapshot,
    string? PaymentReferenceSnapshot,
    DateTime PaymentDateUtc,
    DateTime IssuedAtUtc,
    string? TenantNameSnapshot,
    string? IssuerNameEnSnapshot,
    string? IssuerNameArSnapshot);
