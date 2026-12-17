using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Refunds.DTOs;

public sealed record BillingRefundDto(
    Guid Id,
    Guid TenantId,
    string TenantName,
    Guid PaymentId,
    Guid? InvoiceId,
    string? InvoiceNumber,
    string GatewayKey,
    BillingEnvironment Environment,
    RefundStatus Status,
    string Currency,
    decimal Amount,
    string Reason,
    string? ExternalRefundId,
    string RequestedByUserId,
    string? ProcessedByUserId,
    DateTime RequestedAtUtc,
    DateTime? ConfirmedAtUtc,
    Guid? CreditNoteId,
    string? CreditNoteNumber);
