using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Payments.DTOs;

public sealed record BillingPaymentListItemDto(
    Guid Id,
    Guid TenantId,
    string TenantName,
    Guid? InvoiceId,
    string? InvoiceNumber,
    Guid? TenantSubscriptionId,
    string GatewayKey,
    BillingEnvironment Environment,
    BillingWorkflowType WorkflowType,
    ManualPaymentMethod? ManualPaymentMethod,
    PaymentStatus Status,
    string Currency,
    decimal Amount,
    decimal RefundedAmount,
    string InternalReference,
    string? ExternalPaymentId,
    string? ExternalOrderId,
    DateTime? PaidAtUtc,
    DateTime CreatedAtUtc,
    string ConcurrencyStamp);

public sealed record BillingPaymentAttemptDto(
    Guid Id,
    int AttemptNumber,
    PaymentAttemptStatus Status,
    string Currency,
    decimal Amount,
    string? ExternalAttemptId,
    string? FailureCode,
    string? FailureMessageSafe,
    DateTime AttemptedAtUtc);

public sealed record BillingPaymentAllocationDto(
    Guid Id,
    Guid InvoiceId,
    string InvoiceNumber,
    string Currency,
    decimal AllocatedAmount,
    DateTime AllocatedAtUtc,
    string? AllocatedByUserId);

public sealed record BillingPaymentDetailDto(
    Guid Id,
    Guid TenantId,
    string TenantName,
    Guid? InvoiceId,
    string? InvoiceNumber,
    Guid? TenantSubscriptionId,
    Guid? PaymentGatewayId,
    string GatewayKey,
    BillingEnvironment Environment,
    BillingWorkflowType WorkflowType,
    ManualPaymentMethod? ManualPaymentMethod,
    PaymentStatus Status,
    string Currency,
    decimal Amount,
    decimal RefundedAmount,
    string InternalReference,
    string? ExternalPaymentId,
    string? ExternalOrderId,
    string? IdempotencyKey,
    DateTime? PaidAtUtc,
    string? RecordedByUserId,
    string? Notes,
    bool HasProof,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    string ConcurrencyStamp,
    IReadOnlyList<BillingPaymentAttemptDto> Attempts,
    IReadOnlyList<BillingPaymentAllocationDto> Allocations,
    Guid? ReceiptId,
    string? ReceiptNumber);

public sealed record InitiateBillingPaymentResultDto(
    Guid PaymentId,
    string InternalReference,
    PaymentStatus Status,
    string GatewayKey,
    BillingEnvironment Environment,
    decimal Amount,
    string Currency,
    string? ExternalOrderId,
    string? RedirectUrl);
