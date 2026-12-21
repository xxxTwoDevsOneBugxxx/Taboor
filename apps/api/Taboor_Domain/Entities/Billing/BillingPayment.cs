namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Represents a financial payment transaction owned by a Tenant.
/// Distinct from subscription entitlements, invoices, and payment attempts.
/// </summary>
public class BillingPayment
{
    private readonly List<BillingPaymentAttempt> _attempts = [];
    private readonly List<BillingPaymentAllocation> _allocations = [];

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid? InvoiceId { get; private set; }
    public Guid? TenantSubscriptionId { get; private set; }
    public Guid? PaymentGatewayId { get; private set; }

    public string GatewayKey { get; private set; } = null!;
    public BillingEnvironment Environment { get; private set; }
    public BillingWorkflowType WorkflowType { get; private set; }
    public ManualPaymentMethod? ManualPaymentMethod { get; private set; }
    public PaymentStatus Status { get; private set; }

    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;
    public decimal Amount { get; private set; }
    public decimal RefundedAmount { get; private set; }

    public string InternalReference { get; private set; } = null!;
    public string? ExternalPaymentId { get; private set; }
    public string? ExternalOrderId { get; private set; }
    public string? IdempotencyKey { get; private set; }
    public string? RequestFingerprint { get; private set; }

    public DateTime? PaidAtUtc { get; private set; }
    public string? RecordedByUserId { get; private set; }
    public string? Notes { get; private set; }
    public string? ProofStoragePath { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public Tenant Tenant { get; private set; } = null!;
    public BillingInvoice? Invoice { get; private set; }
    public TenantSubscription? TenantSubscription { get; private set; }
    public PaymentGateway? PaymentGateway { get; private set; }

    public IReadOnlyCollection<BillingPaymentAttempt> Attempts => _attempts.AsReadOnly();
    public IReadOnlyCollection<BillingPaymentAllocation> Allocations => _allocations.AsReadOnly();

    private BillingPayment() { }

    public static BillingPayment CreatePending(
        Guid tenantId,
        string gatewayKey,
        BillingEnvironment environment,
        BillingWorkflowType workflowType,
        decimal amount,
        string? currency = null,
        string? internalReference = null,
        Guid? invoiceId = null,
        Guid? tenantSubscriptionId = null,
        Guid? paymentGatewayId = null,
        ManualPaymentMethod? manualPaymentMethod = null,
        string? idempotencyKey = null,
        string? recordedByUserId = null,
        string? notes = null,
        string? requestFingerprint = null)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId is required.", nameof(tenantId));
        if (string.IsNullOrWhiteSpace(gatewayKey))
            throw new ArgumentException("GatewayKey is required.", nameof(gatewayKey));
        if (workflowType == BillingWorkflowType.Manual && !manualPaymentMethod.HasValue)
            throw new ArgumentException("ManualPaymentMethod is required for manual payments.", nameof(manualPaymentMethod));

        return new BillingPayment
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            InvoiceId = invoiceId,
            TenantSubscriptionId = tenantSubscriptionId,
            PaymentGatewayId = paymentGatewayId,
            GatewayKey = gatewayKey.Trim().ToLowerInvariant(),
            Environment = environment,
            WorkflowType = workflowType,
            ManualPaymentMethod = manualPaymentMethod,
            Status = PaymentStatus.Pending,
            Currency = BillingMoney.NormalizeCurrency(currency),
            Amount = BillingMoney.RequirePositive(amount, nameof(amount)),
            RefundedAmount = 0m,
            InternalReference = string.IsNullOrWhiteSpace(internalReference)
                ? $"PAY-{Guid.NewGuid():N}"[..20].ToUpperInvariant()
                : internalReference.Trim(),
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim(),
            RequestFingerprint = string.IsNullOrWhiteSpace(requestFingerprint) ? null : requestFingerprint.Trim(),
            RecordedByUserId = string.IsNullOrWhiteSpace(recordedByUserId) ? null : recordedByUserId.Trim(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            CreatedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public BillingPaymentAttempt RecordAttempt(
        PaymentAttemptStatus status,
        string? externalAttemptId = null,
        string? failureCode = null,
        string? failureMessageSafe = null)
    {
        var attempt = BillingPaymentAttempt.Create(
            Id,
            TenantId,
            _attempts.Count + 1,
            status,
            Currency,
            Amount,
            externalAttemptId,
            failureCode,
            failureMessageSafe);

        _attempts.Add(attempt);
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
        return attempt;
    }

    public void MarkSucceeded(
        string? externalPaymentId = null,
        string? externalOrderId = null,
        DateTime? paidAtUtc = null)
    {
        if (Status == PaymentStatus.Succeeded) return;
        if (Status is PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded)
            throw new InvalidOperationException($"Cannot mark payment succeeded from '{Status}' status.");

        Status = PaymentStatus.Succeeded;
        if (!string.IsNullOrWhiteSpace(externalPaymentId))
            ExternalPaymentId = externalPaymentId.Trim();
        if (!string.IsNullOrWhiteSpace(externalOrderId))
            ExternalOrderId = externalOrderId.Trim();

        PaidAtUtc = paidAtUtc ?? DateTime.UtcNow;
        UpdatedAtUtc = PaidAtUtc;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkFailed()
    {
        if (Status is PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded)
            throw new InvalidOperationException($"Cannot mark confirmed payment '{Status}' as failed.");

        Status = PaymentStatus.Failed;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkUnknown()
    {
        if (Status is PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded)
            throw new InvalidOperationException($"Cannot mark confirmed payment '{Status}' as unknown.");

        Status = PaymentStatus.Unknown;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public BillingPaymentAllocation AllocateToInvoice(
        BillingInvoice invoice,
        decimal allocatedAmount,
        string? allocatedByUserId = null)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        if (invoice.TenantId != TenantId)
            throw new InvalidOperationException("Cross-tenant payment allocation is forbidden.");
        if (invoice.Environment != Environment)
            throw new InvalidOperationException("Cannot allocate a Test payment to a Live invoice or vice versa.");

        BillingMoney.EnsureSameCurrency(Currency, invoice.Currency, nameof(invoice));

        if (Status is not (PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded))
            throw new InvalidOperationException("Only succeeded payments can be allocated to invoices.");

        var amount = BillingMoney.RequirePositive(allocatedAmount, nameof(allocatedAmount));
        var alreadyAllocated = BillingMoney.Round(_allocations.Sum(a => a.AllocatedAmount));
        if (BillingMoney.Round(alreadyAllocated + amount) > Amount)
            throw new InvalidOperationException("Total allocations cannot exceed payment amount.");

        var allocation = BillingPaymentAllocation.Create(
            TenantId,
            Id,
            invoice.Id,
            Environment,
            Currency,
            amount,
            allocatedByUserId);

        _allocations.Add(allocation);
        invoice.ApplyAllocation(amount, PaidAtUtc);
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
        return allocation;
    }

    public void ApplyConfirmedRefund(decimal refundAmount)
    {
        if (Status is not (PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded))
            throw new InvalidOperationException("Only succeeded or partially refunded payments can be refunded.");

        var amount = BillingMoney.RequirePositive(refundAmount, nameof(refundAmount));
        var nextRefunded = BillingMoney.Round(RefundedAmount + amount);
        if (nextRefunded > Amount)
            throw new InvalidOperationException("Confirmed refund total cannot exceed payment amount.");

        RefundedAmount = nextRefunded;
        Status = RefundedAmount == Amount ? PaymentStatus.Refunded : PaymentStatus.PartiallyRefunded;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void SetExternalReferences(string? externalPaymentId = null, string? externalOrderId = null)
    {
        if (!string.IsNullOrWhiteSpace(externalPaymentId))
            ExternalPaymentId = externalPaymentId.Trim();
        if (!string.IsNullOrWhiteSpace(externalOrderId))
            ExternalOrderId = externalOrderId.Trim();
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void SetProofStoragePath(string proofStoragePath)
    {
        if (string.IsNullOrWhiteSpace(proofStoragePath))
            throw new ArgumentException("ProofStoragePath is required.", nameof(proofStoragePath));
        ProofStoragePath = proofStoragePath.Trim();
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}

public class BillingPaymentAttempt
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PaymentId { get; private set; }
    public int AttemptNumber { get; private set; }
    public PaymentAttemptStatus Status { get; private set; }
    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;
    public decimal Amount { get; private set; }
    public string? ExternalAttemptId { get; private set; }
    public string? FailureCode { get; private set; }
    public string? FailureMessageSafe { get; private set; }
    public DateTime AttemptedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }

    public BillingPayment Payment { get; private set; } = null!;

    private BillingPaymentAttempt() { }

    internal static BillingPaymentAttempt Create(
        Guid paymentId,
        Guid tenantId,
        int attemptNumber,
        PaymentAttemptStatus status,
        string currency,
        decimal amount,
        string? externalAttemptId,
        string? failureCode,
        string? failureMessageSafe)
    {
        var now = DateTime.UtcNow;
        return new BillingPaymentAttempt
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PaymentId = paymentId,
            AttemptNumber = attemptNumber,
            Status = status,
            Currency = BillingMoney.NormalizeCurrency(currency),
            Amount = BillingMoney.RequirePositive(amount, nameof(amount)),
            ExternalAttemptId = string.IsNullOrWhiteSpace(externalAttemptId) ? null : externalAttemptId.Trim(),
            FailureCode = string.IsNullOrWhiteSpace(failureCode) ? null : failureCode.Trim(),
            FailureMessageSafe = string.IsNullOrWhiteSpace(failureMessageSafe) ? null : failureMessageSafe.Trim(),
            AttemptedAtUtc = now,
            CompletedAtUtc = status is PaymentAttemptStatus.Succeeded or PaymentAttemptStatus.Failed ? now : null
        };
    }
}

public class BillingPaymentAllocation
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PaymentId { get; private set; }
    public Guid InvoiceId { get; private set; }
    public BillingEnvironment Environment { get; private set; }
    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;
    public decimal AllocatedAmount { get; private set; }
    public DateTime AllocatedAtUtc { get; private set; }
    public string? AllocatedByUserId { get; private set; }

    public BillingPayment Payment { get; private set; } = null!;
    public BillingInvoice Invoice { get; private set; } = null!;

    private BillingPaymentAllocation() { }

    internal static BillingPaymentAllocation Create(
        Guid tenantId,
        Guid paymentId,
        Guid invoiceId,
        BillingEnvironment environment,
        string currency,
        decimal allocatedAmount,
        string? allocatedByUserId)
    {
        return new BillingPaymentAllocation
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PaymentId = paymentId,
            InvoiceId = invoiceId,
            Environment = environment,
            Currency = BillingMoney.NormalizeCurrency(currency),
            AllocatedAmount = BillingMoney.RequirePositive(allocatedAmount, nameof(allocatedAmount)),
            AllocatedAtUtc = DateTime.UtcNow,
            AllocatedByUserId = string.IsNullOrWhiteSpace(allocatedByUserId) ? null : allocatedByUserId.Trim()
        };
    }
}
