namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Immutable receipt issued strictly for confirmed monetary collections.
/// Never generated for unpaid or complimentary invoices.
/// </summary>
public class BillingReceipt
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid InvoiceId { get; private set; }
    public Guid PaymentId { get; private set; }
    public string ReceiptNumber { get; private set; } = null!;
    public BillingEnvironment Environment { get; private set; }
    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;
    public decimal Amount { get; private set; }
    public DateTime IssuedAtUtc { get; private set; }
    public string? IssuerNameEnSnapshot { get; private set; }
    public string? IssuerNameArSnapshot { get; private set; }
    public string? IssuerAddressEnSnapshot { get; private set; }
    public string? IssuerAddressArSnapshot { get; private set; }
    public string? IssuerCommercialRegSnapshot { get; private set; }
    public string? IssuerTaxRegSnapshot { get; private set; }
    public string? IssuerEmailSnapshot { get; private set; }
    public string? IssuerPhoneSnapshot { get; private set; }
    public string? TenantNameSnapshot { get; private set; }
    public string PaymentMethodSnapshot { get; private set; } = "Unspecified";
    public string? PaymentReferenceSnapshot { get; private set; }
    public DateTime PaymentDateUtc { get; private set; }

    public Tenant Tenant { get; private set; } = null!;
    public BillingInvoice Invoice { get; private set; } = null!;
    public BillingPayment Payment { get; private set; } = null!;

    private BillingReceipt() { }

    public static BillingReceipt Create(
        BillingInvoice invoice,
        BillingPayment payment,
        string receiptNumber,
        decimal amount,
        DateTime? issuedAtUtc = null,
        string? paymentMethodSnapshot = null,
        string? paymentReferenceSnapshot = null,
        DateTime? paymentDateUtc = null,
        string? issuerNameEnSnapshot = null,
        string? issuerNameArSnapshot = null,
        string? issuerAddressEnSnapshot = null,
        string? issuerAddressArSnapshot = null,
        string? issuerCommercialRegSnapshot = null,
        string? issuerTaxRegSnapshot = null,
        string? issuerEmailSnapshot = null,
        string? issuerPhoneSnapshot = null)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(payment);

        if (invoice.TenantId != payment.TenantId)
            throw new InvalidOperationException("Cross-tenant receipt creation is forbidden.");
        if (invoice.Environment != payment.Environment)
            throw new InvalidOperationException("Receipt environment mismatch.");
        if (invoice.Status == InvoiceStatus.Draft)
            throw new InvalidOperationException("Cannot issue a receipt for a Draft invoice.");
        if (invoice.WorkflowType == BillingWorkflowType.Complimentary || invoice.Total == 0m)
            throw new InvalidOperationException("Cannot issue a receipt for a zero-value or complimentary invoice.");
        if (string.IsNullOrWhiteSpace(receiptNumber))
            throw new ArgumentException("Receipt number is required.", nameof(receiptNumber));
        if (payment.Status is not (PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded))
            throw new InvalidOperationException("Receipts can only be issued for confirmed payments.");

        BillingMoney.EnsureSameCurrency(invoice.Currency, payment.Currency, nameof(payment));

        var now = issuedAtUtc ?? DateTime.UtcNow;
        var resolvedMethod = string.IsNullOrWhiteSpace(paymentMethodSnapshot)
            ? (payment.ManualPaymentMethod?.ToString() ?? payment.GatewayKey)
            : paymentMethodSnapshot.Trim();
        var resolvedRef = string.IsNullOrWhiteSpace(paymentReferenceSnapshot)
            ? (payment.ExternalPaymentId ?? payment.InternalReference)
            : paymentReferenceSnapshot.Trim();

        return new BillingReceipt
        {
            Id = Guid.NewGuid(),
            TenantId = invoice.TenantId,
            InvoiceId = invoice.Id,
            PaymentId = payment.Id,
            ReceiptNumber = receiptNumber.Trim(),
            Environment = invoice.Environment,
            Currency = invoice.Currency,
            Amount = BillingMoney.RequirePositive(amount, nameof(amount)),
            IssuedAtUtc = now,
            PaymentDateUtc = paymentDateUtc ?? payment.PaidAtUtc ?? now,
            PaymentMethodSnapshot = resolvedMethod,
            PaymentReferenceSnapshot = resolvedRef,
            TenantNameSnapshot = invoice.TenantNameSnapshot,
            IssuerNameEnSnapshot = NormalizeOptional(issuerNameEnSnapshot ?? invoice.IssuerNameEnSnapshot),
            IssuerNameArSnapshot = NormalizeOptional(issuerNameArSnapshot ?? invoice.IssuerNameArSnapshot),
            IssuerAddressEnSnapshot = NormalizeOptional(issuerAddressEnSnapshot ?? invoice.IssuerAddressEnSnapshot),
            IssuerAddressArSnapshot = NormalizeOptional(issuerAddressArSnapshot ?? invoice.IssuerAddressArSnapshot),
            IssuerCommercialRegSnapshot = NormalizeOptional(issuerCommercialRegSnapshot ?? invoice.IssuerCommercialRegSnapshot),
            IssuerTaxRegSnapshot = NormalizeOptional(issuerTaxRegSnapshot ?? invoice.IssuerTaxRegSnapshot),
            IssuerEmailSnapshot = NormalizeOptional(issuerEmailSnapshot ?? invoice.IssuerEmailSnapshot),
            IssuerPhoneSnapshot = NormalizeOptional(issuerPhoneSnapshot ?? invoice.IssuerPhoneSnapshot)
        };
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// Immutable credit note linked to an existing invoice (and optionally a confirmed refund).
/// </summary>
public class BillingCreditNote
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid InvoiceId { get; private set; }
    public Guid? RefundId { get; private set; }
    public string CreditNoteNumber { get; private set; } = null!;
    public BillingEnvironment Environment { get; private set; }
    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;
    public decimal Amount { get; private set; }
    public string Reason { get; private set; } = null!;
    public DateTime IssuedAtUtc { get; private set; }
    public string? IssuedByUserId { get; private set; }
    public string? OriginalInvoiceNumberSnapshot { get; private set; }
    public string? TenantNameSnapshot { get; private set; }
    public string? IssuerNameEnSnapshot { get; private set; }
    public string? IssuerNameArSnapshot { get; private set; }
    public string? IssuerAddressEnSnapshot { get; private set; }
    public string? IssuerAddressArSnapshot { get; private set; }
    public string? IssuerCommercialRegSnapshot { get; private set; }
    public string? IssuerTaxRegSnapshot { get; private set; }

    public Tenant Tenant { get; private set; } = null!;
    public BillingInvoice Invoice { get; private set; } = null!;
    public BillingRefund? Refund { get; private set; }

    private BillingCreditNote() { }

    public static BillingCreditNote Create(
        BillingInvoice invoice,
        string creditNoteNumber,
        decimal amount,
        string reason,
        Guid? refundId = null,
        string? issuedByUserId = null,
        DateTime? issuedAtUtc = null,
        string? issuerNameEnSnapshot = null,
        string? issuerNameArSnapshot = null,
        string? issuerAddressEnSnapshot = null,
        string? issuerAddressArSnapshot = null,
        string? issuerCommercialRegSnapshot = null,
        string? issuerTaxRegSnapshot = null)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        if (invoice.Status == InvoiceStatus.Draft)
            throw new InvalidOperationException("Cannot issue a credit note for a Draft invoice.");
        if (string.IsNullOrWhiteSpace(creditNoteNumber))
            throw new ArgumentException("Credit note number is required.", nameof(creditNoteNumber));
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Credit note reason is required.", nameof(reason));

        return new BillingCreditNote
        {
            Id = Guid.NewGuid(),
            TenantId = invoice.TenantId,
            InvoiceId = invoice.Id,
            RefundId = refundId,
            CreditNoteNumber = creditNoteNumber.Trim(),
            Environment = invoice.Environment,
            Currency = invoice.Currency,
            Amount = BillingMoney.RequirePositive(amount, nameof(amount)),
            Reason = reason.Trim(),
            IssuedAtUtc = issuedAtUtc ?? DateTime.UtcNow,
            IssuedByUserId = string.IsNullOrWhiteSpace(issuedByUserId) ? null : issuedByUserId.Trim(),
            OriginalInvoiceNumberSnapshot = invoice.InvoiceNumber,
            TenantNameSnapshot = invoice.TenantNameSnapshot,
            IssuerNameEnSnapshot = NormalizeOptional(issuerNameEnSnapshot ?? invoice.IssuerNameEnSnapshot),
            IssuerNameArSnapshot = NormalizeOptional(issuerNameArSnapshot ?? invoice.IssuerNameArSnapshot),
            IssuerAddressEnSnapshot = NormalizeOptional(issuerAddressEnSnapshot ?? invoice.IssuerAddressEnSnapshot),
            IssuerAddressArSnapshot = NormalizeOptional(issuerAddressArSnapshot ?? invoice.IssuerAddressArSnapshot),
            IssuerCommercialRegSnapshot = NormalizeOptional(issuerCommercialRegSnapshot ?? invoice.IssuerCommercialRegSnapshot),
            IssuerTaxRegSnapshot = NormalizeOptional(issuerTaxRegSnapshot ?? invoice.IssuerTaxRegSnapshot)
        };
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
