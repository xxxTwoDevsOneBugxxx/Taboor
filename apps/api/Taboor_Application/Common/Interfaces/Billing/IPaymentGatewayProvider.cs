using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Common.Interfaces.Billing;

/// <summary>
/// Explicit capability flags declared by each payment gateway adapter.
/// Prevents callers from assuming unconfirmed provider features (e.g. recurring/MOTO/tokenization).
/// </summary>
public sealed record PaymentGatewayCapabilities(
    bool SupportsCheckout,
    bool SupportsPaymentLinks,
    bool SupportsWebhooks,
    bool SupportsTokenization,
    bool SupportsSavedCardCharge,
    bool SupportsRefunds,
    bool SupportsReconciliation);

public sealed record GatewayCheckoutRequest(
    Guid TenantId,
    Guid InvoiceId,
    Guid PaymentId,
    decimal Amount,
    string Currency,
    BillingEnvironment Environment,
    string CustomerEmail,
    string CustomerName,
    string? ReturnUrl = null);

public sealed record GatewayCheckoutResult(
    bool Succeeded,
    string? ExternalOrderId,
    string? ExternalSessionId,
    string? RedirectUrl,
    string? FailureCode = null,
    string? FailureMessageSafe = null,
    bool IsOutcomeUnknown = false);

public sealed record GatewayTransactionVerification(
    PaymentAttemptStatus Outcome,
    decimal? VerifiedAmount,
    string? VerifiedCurrency,
    string? ExternalTransactionId,
    string? ExternalOrderId,
    string? FailureCode = null,
    string? FailureMessageSafe = null,
    string? VerifiedMerchantOrderId = null,
    BillingEnvironment? VerifiedEnvironment = null,
    string? VerifiedIntegrationId = null);

/// <summary>
/// Provider-independent payment gateway contract implemented by concrete adapters in Taboor_Infrastructure.
/// </summary>
public interface IPaymentGatewayProvider
{
    string ProviderKey { get; }
    PaymentGatewayCapabilities Capabilities { get; }

    Task<GatewayCheckoutResult> CreateCheckoutAsync(
        GatewayCheckoutRequest request,
        CancellationToken ct = default);

    Task<GatewayTransactionVerification> VerifyTransactionAsync(
        string externalTransactionId,
        BillingEnvironment environment,
        CancellationToken ct = default);
}

public interface IPaymentGatewayRegistry
{
    IPaymentGatewayProvider? GetProvider(string providerKey);
    IReadOnlyCollection<IPaymentGatewayProvider> GetAllProviders();
}

public interface IPaymentGatewayConnectionTester
{
    string ProviderKey { get; }
    Task<(bool Succeeded, string MessageSafe)> TestConnectionAsync(
        BillingEnvironment environment,
        CancellationToken ct = default);
}

public sealed record GatewayRefundRequest(
    Guid RefundId,
    Guid PaymentId,
    string ExternalTransactionId,
    decimal Amount,
    string Currency,
    BillingEnvironment Environment,
    string Reason,
    string? IdempotencyKey = null);

public sealed record GatewayRefundResult(
    RefundStatus Outcome,
    string? ExternalRefundId = null,
    string? FailureCode = null,
    string? FailureMessageSafe = null,
    string? OriginalExternalTransactionId = null,
    decimal? VerifiedAmount = null,
    string? VerifiedCurrency = null,
    BillingEnvironment? VerifiedEnvironment = null,
    string? VerifiedMerchantId = null,
    string? VerifiedInternalRefundId = null,
    string? VerifiedIdempotencyKey = null);

public sealed record GatewayRefundVerificationRequest(
    Guid RefundId,
    string? ExternalRefundId,
    string OriginalExternalTransactionId,
    string? IdempotencyKey,
    BillingEnvironment Environment);

public interface IRefundCapablePaymentGatewayProvider : IPaymentGatewayProvider
{
    Task<GatewayRefundResult> ExecuteRefundAsync(
        GatewayRefundRequest request,
        CancellationToken ct = default);

    Task<GatewayRefundResult> VerifyRefundAsync(
        GatewayRefundVerificationRequest request,
        CancellationToken ct = default);
}
