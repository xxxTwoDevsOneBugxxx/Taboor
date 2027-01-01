namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Tracks a full or partial refund lifecycle separately from the underlying Payment.
/// A refund request is not a completed refund until Confirmed.
/// </summary>
public class BillingRefund
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PaymentId { get; private set; }
    public Guid? InvoiceId { get; private set; }
    public string GatewayKey { get; private set; } = null!;
    public BillingEnvironment Environment { get; private set; }
    public RefundStatus Status { get; private set; }
    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;
    public decimal Amount { get; private set; }
    public string Reason { get; private set; } = null!;
    public string? ExternalRefundId { get; private set; }
    public string? IdempotencyKey { get; private set; }
    public string? RequestFingerprint { get; private set; }
    public string RequestedByUserId { get; private set; } = null!;
    public string? ProcessedByUserId { get; private set; }
    public DateTime RequestedAtUtc { get; private set; }
    public DateTime? ConfirmedAtUtc { get; private set; }
    public DateTime? FailedAtUtc { get; private set; }
    public string? FailureReasonSafe { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public Tenant Tenant { get; private set; } = null!;
    public BillingPayment Payment { get; private set; } = null!;
    public BillingInvoice? Invoice { get; private set; }

    private BillingRefund() { }

    public static BillingRefund CreateRequest(
        BillingPayment payment,
        decimal amount,
        string reason,
        string requestedByUserId,
        Guid? invoiceId = null,
        string? idempotencyKey = null,
        string? requestFingerprint = null)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Refund reason is required.", nameof(reason));
        if (string.IsNullOrWhiteSpace(requestedByUserId))
            throw new ArgumentException("RequestedByUserId is required.", nameof(requestedByUserId));
        if (payment.Status is not (PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded))
            throw new InvalidOperationException("Only succeeded or partially refunded payments can be refunded.");

        var roundedAmount = BillingMoney.RequirePositive(amount, nameof(amount));
        var remainingRefundable = BillingMoney.Round(payment.Amount - payment.RefundedAmount);
        if (roundedAmount > remainingRefundable)
            throw new InvalidOperationException("Refund amount exceeds remaining refundable balance.");

        return new BillingRefund
        {
            Id = Guid.NewGuid(),
            TenantId = payment.TenantId,
            PaymentId = payment.Id,
            InvoiceId = invoiceId ?? payment.InvoiceId,
            GatewayKey = payment.GatewayKey,
            Environment = payment.Environment,
            Status = RefundStatus.Requested,
            Currency = payment.Currency,
            Amount = roundedAmount,
            Reason = reason.Trim(),
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim(),
            RequestFingerprint = string.IsNullOrWhiteSpace(requestFingerprint) ? null : requestFingerprint.Trim(),
            RequestedByUserId = requestedByUserId.Trim(),
            RequestedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void MarkPending(string processedByUserId, string? externalRefundId = null)
    {
        if (Status is RefundStatus.Confirmed or RefundStatus.Failed)
            throw new InvalidOperationException($"Cannot mark refund pending from '{Status}' status.");
        if (string.IsNullOrWhiteSpace(processedByUserId))
            throw new ArgumentException("ProcessedByUserId is required.", nameof(processedByUserId));

        Status = RefundStatus.Pending;
        ProcessedByUserId = processedByUserId.Trim();
        if (!string.IsNullOrWhiteSpace(externalRefundId))
            ExternalRefundId = externalRefundId.Trim();
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkUnknown(string processedByUserId, string? externalRefundId = null, string? failureReasonSafe = null)
    {
        if (Status is RefundStatus.Confirmed or RefundStatus.Failed)
            throw new InvalidOperationException($"Cannot mark refund unknown from '{Status}' status.");
        if (string.IsNullOrWhiteSpace(processedByUserId))
            throw new ArgumentException("ProcessedByUserId is required.", nameof(processedByUserId));

        Status = RefundStatus.Unknown;
        ProcessedByUserId = processedByUserId.Trim();
        if (!string.IsNullOrWhiteSpace(externalRefundId))
            ExternalRefundId = externalRefundId.Trim();
        if (!string.IsNullOrWhiteSpace(failureReasonSafe))
            FailureReasonSafe = failureReasonSafe.Trim();
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Confirm(BillingPayment payment, string? processedByUserId = null, string? externalRefundId = null)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (payment.Id != PaymentId)
            throw new InvalidOperationException("Refund does not belong to the supplied payment.");
        if (Status == RefundStatus.Confirmed) return;
        if (Status == RefundStatus.Failed)
            throw new InvalidOperationException("Cannot confirm a failed refund.");

        payment.ApplyConfirmedRefund(Amount);
        Status = RefundStatus.Confirmed;
        if (!string.IsNullOrWhiteSpace(processedByUserId))
            ProcessedByUserId = processedByUserId.Trim();
        if (!string.IsNullOrWhiteSpace(externalRefundId))
            ExternalRefundId = externalRefundId.Trim();
        ConfirmedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Fail(string? failureReasonSafe = null)
    {
        if (Status == RefundStatus.Confirmed)
            throw new InvalidOperationException("Cannot fail an already confirmed refund.");

        Status = RefundStatus.Failed;
        FailedAtUtc = DateTime.UtcNow;
        FailureReasonSafe = string.IsNullOrWhiteSpace(failureReasonSafe) ? null : failureReasonSafe.Trim();
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}
