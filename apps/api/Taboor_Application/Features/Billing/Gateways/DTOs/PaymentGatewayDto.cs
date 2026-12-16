using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Gateways.DTOs;

public sealed record PaymentGatewayDto(
    Guid Id,
    string Key,
    string DisplayNameEn,
    string DisplayNameAr,
    BillingEnvironment Environment,
    bool IsEnabled,
    bool IsDefault,
    bool SupportsCheckout,
    bool SupportsPaymentLinks,
    bool SupportsWebhooks,
    bool SupportsTokenization,
    bool SupportsSavedCardCharge,
    bool SupportsRefunds,
    bool SupportsReconciliation,
    string? MerchantId,
    string? IntegrationId,
    string? IframeId,
    string? PublicKey,
    IReadOnlyList<string> SupportedPaymentMethods,
    bool HasApiKey,
    string? MaskedApiKey,
    bool HasSecretKey,
    string? MaskedSecretKey,
    bool HasHmacSecret,
    string? MaskedHmacSecret,
    DateTime? LastCredentialRotationAtUtc,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    string ConcurrencyStamp);
