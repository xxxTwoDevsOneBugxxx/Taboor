namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Persisted log of incoming payment gateway webhooks for idempotent deduplication
/// and safe diagnostics without storing raw secrets or cardholder data.
/// </summary>
public class WebhookEventLog
{
    public Guid Id { get; private set; }
    public string ProviderKey { get; private set; } = null!;
    public BillingEnvironment Environment { get; private set; }
    public string ExternalEventId { get; private set; } = null!;
    public string EventType { get; private set; } = null!;
    public string PayloadHash { get; private set; } = null!;
    public string? SanitizedPayloadSummary { get; private set; }
    public WebhookProcessingStatus Status { get; private set; }
    public Guid? RelatedPaymentId { get; private set; }
    public string? ExternalTransactionId { get; private set; }
    public string? ExternalOrderId { get; private set; }
    public string? ErrorMessageSafe { get; private set; }
    public DateTime ReceivedAtUtc { get; private set; }
    public DateTime? ProcessedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    private WebhookEventLog() { }

    public static WebhookEventLog CreateReceived(
        string providerKey,
        BillingEnvironment environment,
        string externalEventId,
        string eventType,
        string payloadHash,
        string? sanitizedPayloadSummary = null,
        string? externalTransactionId = null,
        string? externalOrderId = null)
    {
        if (string.IsNullOrWhiteSpace(providerKey))
            throw new ArgumentException("ProviderKey is required.", nameof(providerKey));
        if (string.IsNullOrWhiteSpace(externalEventId))
            throw new ArgumentException("ExternalEventId is required.", nameof(externalEventId));
        if (string.IsNullOrWhiteSpace(eventType))
            throw new ArgumentException("EventType is required.", nameof(eventType));
        if (string.IsNullOrWhiteSpace(payloadHash))
            throw new ArgumentException("PayloadHash is required.", nameof(payloadHash));

        return new WebhookEventLog
        {
            Id = Guid.NewGuid(),
            ProviderKey = providerKey.Trim().ToLowerInvariant(),
            Environment = environment,
            ExternalEventId = externalEventId.Trim(),
            EventType = eventType.Trim(),
            PayloadHash = payloadHash.Trim().ToLowerInvariant(),
            SanitizedPayloadSummary = TrimMax(sanitizedPayloadSummary, 2000),
            Status = WebhookProcessingStatus.Received,
            ExternalTransactionId = TrimMax(externalTransactionId, 128),
            ExternalOrderId = TrimMax(externalOrderId, 128),
            ReceivedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void MarkProcessed(Guid? relatedPaymentId = null, string? externalTransactionId = null, string? externalOrderId = null)
    {
        Status = WebhookProcessingStatus.Processed;
        RelatedPaymentId = relatedPaymentId ?? RelatedPaymentId;
        if (!string.IsNullOrWhiteSpace(externalTransactionId))
            ExternalTransactionId = TrimMax(externalTransactionId, 128);
        if (!string.IsNullOrWhiteSpace(externalOrderId))
            ExternalOrderId = TrimMax(externalOrderId, 128);
        ErrorMessageSafe = null;
        ProcessedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkIgnored(string? reasonSafe = null, Guid? relatedPaymentId = null)
    {
        Status = WebhookProcessingStatus.Ignored;
        RelatedPaymentId = relatedPaymentId ?? RelatedPaymentId;
        ErrorMessageSafe = TrimMax(reasonSafe, 500);
        ProcessedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkFailed(string errorMessageSafe, Guid? relatedPaymentId = null)
    {
        Status = WebhookProcessingStatus.Failed;
        RelatedPaymentId = relatedPaymentId ?? RelatedPaymentId;
        ErrorMessageSafe = TrimMax(string.IsNullOrWhiteSpace(errorMessageSafe) ? "Webhook processing failed." : errorMessageSafe, 500);
        ProcessedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    private static string? TrimMax(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
