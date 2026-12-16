namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Encrypted-at-rest credentials for a payment gateway in a specific billing environment.
/// Plaintext secrets are never stored on this entity and are never returned to read APIs.
/// </summary>
public class PaymentGatewayCredential
{
    public Guid Id { get; private set; }
    public Guid PaymentGatewayId { get; private set; }
    public BillingEnvironment Environment { get; private set; }

    public string? EncryptedApiKey { get; private set; }
    public string? ApiKeyLastFour { get; private set; }

    public string? EncryptedSecretKey { get; private set; }
    public string? SecretKeyLastFour { get; private set; }

    public string? EncryptedHmacSecret { get; private set; }
    public string? HmacSecretLastFour { get; private set; }

    public DateTime? LastRotatedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public string? UpdatedByUserId { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public PaymentGateway PaymentGateway { get; private set; } = null!;

    public bool HasApiKey => !string.IsNullOrEmpty(EncryptedApiKey);
    public bool HasSecretKey => !string.IsNullOrEmpty(EncryptedSecretKey);
    public bool HasHmacSecret => !string.IsNullOrEmpty(EncryptedHmacSecret);

    private PaymentGatewayCredential() { }

    public static PaymentGatewayCredential Create(Guid paymentGatewayId, BillingEnvironment environment)
    {
        if (paymentGatewayId == Guid.Empty)
            throw new ArgumentException("PaymentGatewayId is required.", nameof(paymentGatewayId));

        return new PaymentGatewayCredential
        {
            Id = Guid.NewGuid(),
            PaymentGatewayId = paymentGatewayId,
            Environment = environment,
            CreatedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void ApplySecretUpdates(
        string? encryptedApiKey,
        string? apiKeyLastFour,
        bool clearApiKey,
        string? encryptedSecretKey,
        string? secretKeyLastFour,
        bool clearSecretKey,
        string? encryptedHmacSecret,
        string? hmacSecretLastFour,
        bool clearHmacSecret,
        string? updatedByUserId)
    {
        var rotated = false;

        if (clearApiKey)
        {
            EncryptedApiKey = null;
            ApiKeyLastFour = null;
            rotated = true;
        }
        else if (!string.IsNullOrWhiteSpace(encryptedApiKey))
        {
            EncryptedApiKey = encryptedApiKey;
            ApiKeyLastFour = apiKeyLastFour;
            rotated = true;
        }

        if (clearSecretKey)
        {
            EncryptedSecretKey = null;
            SecretKeyLastFour = null;
            rotated = true;
        }
        else if (!string.IsNullOrWhiteSpace(encryptedSecretKey))
        {
            EncryptedSecretKey = encryptedSecretKey;
            SecretKeyLastFour = secretKeyLastFour;
            rotated = true;
        }

        if (clearHmacSecret)
        {
            EncryptedHmacSecret = null;
            HmacSecretLastFour = null;
            rotated = true;
        }
        else if (!string.IsNullOrWhiteSpace(encryptedHmacSecret))
        {
            EncryptedHmacSecret = encryptedHmacSecret;
            HmacSecretLastFour = hmacSecretLastFour;
            rotated = true;
        }

        if (rotated)
        {
            LastRotatedAtUtc = DateTime.UtcNow;
        }

        UpdatedAtUtc = DateTime.UtcNow;
        UpdatedByUserId = string.IsNullOrWhiteSpace(updatedByUserId) ? null : updatedByUserId.Trim();
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public static string? FormatMask(bool isConfigured)
        => isConfigured ? "••••••••" : null;
}
