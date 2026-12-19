using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.ManualBilling.DTOs;

public sealed record OnlinePaymentLinkDto(
    Guid Id,
    Guid TenantId,
    Guid InvoiceId,
    BillingEnvironment Environment,
    string Currency,
    decimal Amount,
    string Token,
    OnlinePaymentLinkStatus Status,
    string? GatewayKey,
    string? ExternalCheckoutUrl,
    string? ExternalOrderId,
    DateTime ExpiresAtUtc,
    DateTime CreatedAtUtc,
    Guid? RelatedPaymentId = null);

public sealed record ManualPaymentProofInput(
    string FileName,
    string ContentType,
    Stream Content);

public sealed record ActivationOverrideResultDto(
    Guid SubscriptionId,
    Guid TenantId,
    string Status,
    DateTime EndDateUtc,
    string Reason);
