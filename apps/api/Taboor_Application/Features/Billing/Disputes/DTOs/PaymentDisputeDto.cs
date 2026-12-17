using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Disputes.DTOs;

public sealed record PaymentDisputeDto(
    Guid Id,
    Guid TenantId,
    string TenantName,
    Guid PaymentId,
    BillingEnvironment Environment,
    string ProviderKey,
    string ProviderDisputeId,
    string Currency,
    decimal DisputedAmount,
    decimal ChargebackFeeAmount,
    DisputeStatus Status,
    string Reason,
    string? AdminNotes,
    DateTime OpenedAtUtc,
    DateTime? ResolvedAtUtc,
    string ConcurrencyStamp);
