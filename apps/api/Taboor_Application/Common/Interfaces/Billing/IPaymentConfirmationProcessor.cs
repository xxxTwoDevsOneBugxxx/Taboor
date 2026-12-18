using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Common.Interfaces.Billing;

public sealed record PaymentConfirmationRequest(
    Guid PaymentId,
    string? ExternalPaymentId = null,
    string? ExternalOrderId = null,
    decimal? VerifiedAmount = null,
    string? VerifiedCurrency = null,
    DateTime? PaidAtUtc = null,
    string? ExternalAttemptId = null,
    string? ActorUserId = null,
    string? Source = null,
    string? VerifiedMerchantOrderId = null,
    BillingEnvironment? VerifiedEnvironment = null,
    string? VerifiedIntegrationId = null,
    PaymentAttemptStatus? VerifiedOutcome = null);

public sealed record PaymentConfirmationResult(
    Guid PaymentId,
    PaymentStatus Status,
    bool AlreadyConfirmed,
    Guid? InvoiceId,
    Guid? ReceiptId,
    string? ReceiptNumber);

public sealed record PaymentOutcomeRequest(
    Guid PaymentId,
    PaymentAttemptStatus AttemptOutcome,
    string? ExternalAttemptId = null,
    string? FailureCode = null,
    string? FailureMessageSafe = null,
    string? ActorUserId = null);

/// <summary>
/// Authoritative, idempotent processor for confirming payments, allocating them to invoices,
/// issuing allocation-backed receipts, and recording non-success (Failed / Unknown / Pending) outcomes.
/// </summary>
public interface IPaymentConfirmationProcessor
{
    Task<PaymentConfirmationResult> ConfirmPaymentAsync(
        PaymentConfirmationRequest request,
        CancellationToken ct = default);

    Task<PaymentStatus> RecordNonSuccessOutcomeAsync(
        PaymentOutcomeRequest request,
        CancellationToken ct = default);
}
