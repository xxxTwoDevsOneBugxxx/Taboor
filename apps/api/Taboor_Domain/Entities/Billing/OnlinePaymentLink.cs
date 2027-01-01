namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Represents a time-limited, single-use online payment link generated for an issued invoice.
/// </summary>
public class OnlinePaymentLink
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid InvoiceId { get; private set; }
    public BillingEnvironment Environment { get; private set; }
    public string Currency { get; private set; } = BillingMoney.DefaultCurrency;
    public decimal Amount { get; private set; }
    public string Token { get; private set; } = null!;
    public OnlinePaymentLinkStatus Status { get; private set; }
    public string? GatewayKey { get; private set; }
    public string? ExternalCheckoutUrl { get; private set; }
    public string? ExternalOrderId { get; private set; }
    public Guid? RelatedPaymentId { get; private set; }
    public string? IdempotencyKey { get; private set; }
    public string? RequestFingerprint { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? UsedAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public string? CreatedByUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public Tenant Tenant { get; private set; } = null!;
    public BillingInvoice Invoice { get; private set; } = null!;

    private OnlinePaymentLink() { }

    public static OnlinePaymentLink Create(
        Guid tenantId,
        Guid invoiceId,
        BillingEnvironment environment,
        string currency,
        decimal amount,
        string token,
        DateTime expiresAtUtc,
        string? gatewayKey = null,
        string? externalCheckoutUrl = null,
        string? externalOrderId = null,
        string? createdByUserId = null,
        Guid? relatedPaymentId = null,
        string? idempotencyKey = null,
        string? requestFingerprint = null)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId is required.", nameof(tenantId));
        if (invoiceId == Guid.Empty)
            throw new ArgumentException("InvoiceId is required.", nameof(invoiceId));
        if (string.IsNullOrWhiteSpace(token))
            throw new ArgumentException("Token is required.", nameof(token));

        var now = DateTime.UtcNow;
        if (expiresAtUtc <= now)
            throw new ArgumentException("ExpiresAtUtc must be in the future.", nameof(expiresAtUtc));

        return new OnlinePaymentLink
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            InvoiceId = invoiceId,
            Environment = environment,
            Currency = BillingMoney.NormalizeCurrency(currency),
            Amount = BillingMoney.RequirePositive(amount, nameof(amount)),
            Token = token.Trim(),
            Status = OnlinePaymentLinkStatus.Active,
            GatewayKey = string.IsNullOrWhiteSpace(gatewayKey) ? null : gatewayKey.Trim().ToLowerInvariant(),
            ExternalCheckoutUrl = string.IsNullOrWhiteSpace(externalCheckoutUrl) ? null : externalCheckoutUrl.Trim(),
            ExternalOrderId = string.IsNullOrWhiteSpace(externalOrderId) ? null : externalOrderId.Trim(),
            RelatedPaymentId = relatedPaymentId,
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim(),
            RequestFingerprint = string.IsNullOrWhiteSpace(requestFingerprint) ? null : requestFingerprint.Trim(),
            ExpiresAtUtc = expiresAtUtc,
            CreatedByUserId = string.IsNullOrWhiteSpace(createdByUserId) ? null : createdByUserId.Trim(),
            CreatedAtUtc = now,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void MarkUsed(Guid paymentId)
    {
        if (paymentId == Guid.Empty)
            throw new ArgumentException("PaymentId is required.", nameof(paymentId));

        if (Status == OnlinePaymentLinkStatus.Used && RelatedPaymentId == paymentId)
            return;

        if (Status != OnlinePaymentLinkStatus.Active)
            throw new InvalidOperationException($"Cannot mark link used from '{Status}' status.");

        Status = OnlinePaymentLinkStatus.Used;
        RelatedPaymentId = paymentId;
        UsedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Revoke()
    {
        if (Status == OnlinePaymentLinkStatus.Used)
            throw new InvalidOperationException("Cannot revoke an already used payment link.");

        Status = OnlinePaymentLinkStatus.Revoked;
        RevokedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkExpired()
    {
        if (Status == OnlinePaymentLinkStatus.Active)
        {
            Status = OnlinePaymentLinkStatus.Expired;
            ConcurrencyStamp = Guid.NewGuid().ToString("N");
        }
    }
}
