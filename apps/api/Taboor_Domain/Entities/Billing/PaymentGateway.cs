namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Provider-independent gateway registry record storing non-secret capability and environment metadata.
/// Credentials/secrets are never persisted on this entity.
/// </summary>
public class PaymentGateway
{
    public Guid Id { get; private set; }
    public string Key { get; private set; } = null!;
    public string DisplayNameEn { get; private set; } = null!;
    public string DisplayNameAr { get; private set; } = null!;
    public BillingEnvironment Environment { get; private set; }
    public bool IsEnabled { get; private set; }
    public bool IsDefault { get; private set; }

    public bool SupportsCheckout { get; private set; }
    public bool SupportsPaymentLinks { get; private set; }
    public bool SupportsWebhooks { get; private set; }
    public bool SupportsTokenization { get; private set; }
    public bool SupportsSavedCardCharge { get; private set; }
    public bool SupportsRefunds { get; private set; }
    public bool SupportsReconciliation { get; private set; }

    // Non-secret gateway configuration metadata
    public string? MerchantId { get; private set; }
    public string? IntegrationId { get; private set; }
    public string? IframeId { get; private set; }
    public string? PublicKey { get; private set; }
    public string? SupportedPaymentMethodsCsv { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    private PaymentGateway() { }

    public static PaymentGateway Create(
        string key,
        string displayNameEn,
        string displayNameAr,
        BillingEnvironment environment,
        bool isEnabled = false,
        bool isDefault = false,
        bool supportsCheckout = false,
        bool supportsPaymentLinks = false,
        bool supportsWebhooks = false,
        bool supportsTokenization = false,
        bool supportsSavedCardCharge = false,
        bool supportsRefunds = false,
        bool supportsReconciliation = false)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("Gateway key is required.", nameof(key));
        if (string.IsNullOrWhiteSpace(displayNameEn))
            throw new ArgumentException("English display name is required.", nameof(displayNameEn));
        if (string.IsNullOrWhiteSpace(displayNameAr))
            throw new ArgumentException("Arabic display name is required.", nameof(displayNameAr));

        if (isDefault && !isEnabled)
            throw new ArgumentException("A disabled payment gateway cannot be marked as default.", nameof(isDefault));

        return new PaymentGateway
        {
            Id = Guid.NewGuid(),
            Key = key.Trim().ToLowerInvariant(),
            DisplayNameEn = displayNameEn.Trim(),
            DisplayNameAr = displayNameAr.Trim(),
            Environment = environment,
            IsEnabled = isEnabled,
            IsDefault = isDefault,
            SupportsCheckout = supportsCheckout,
            SupportsPaymentLinks = supportsPaymentLinks,
            SupportsWebhooks = supportsWebhooks,
            SupportsTokenization = supportsTokenization,
            SupportsSavedCardCharge = supportsSavedCardCharge,
            SupportsRefunds = supportsRefunds,
            SupportsReconciliation = supportsReconciliation,
            CreatedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void UpdateCapabilities(
        bool supportsCheckout,
        bool supportsPaymentLinks,
        bool supportsWebhooks,
        bool supportsTokenization,
        bool supportsSavedCardCharge,
        bool supportsRefunds,
        bool supportsReconciliation)
    {
        SupportsCheckout = supportsCheckout;
        SupportsPaymentLinks = supportsPaymentLinks;
        SupportsWebhooks = supportsWebhooks;
        SupportsTokenization = supportsTokenization;
        SupportsSavedCardCharge = supportsSavedCardCharge;
        SupportsRefunds = supportsRefunds;
        SupportsReconciliation = supportsReconciliation;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void SetEnabled(bool enabled, bool isDefault = false)
    {
        if (isDefault && !enabled)
            throw new ArgumentException("A disabled payment gateway cannot be marked as default.", nameof(isDefault));

        IsEnabled = enabled;
        IsDefault = enabled && isDefault;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void UpdateConfiguration(
        string displayNameEn,
        string displayNameAr,
        string? merchantId,
        string? integrationId,
        string? iframeId,
        string? publicKey,
        string? supportedPaymentMethodsCsv)
    {
        if (string.IsNullOrWhiteSpace(displayNameEn))
            throw new ArgumentException("English display name is required.", nameof(displayNameEn));
        if (string.IsNullOrWhiteSpace(displayNameAr))
            throw new ArgumentException("Arabic display name is required.", nameof(displayNameAr));

        DisplayNameEn = displayNameEn.Trim();
        DisplayNameAr = displayNameAr.Trim();
        MerchantId = NormalizeOptional(merchantId);
        IntegrationId = NormalizeOptional(integrationId);
        IframeId = NormalizeOptional(iframeId);
        PublicKey = NormalizeOptional(publicKey);
        SupportedPaymentMethodsCsv = NormalizeMethodsCsv(supportedPaymentMethodsCsv);
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeMethodsCsv(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
            return null;

        var normalized = csv
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return normalized.Length == 0 ? null : string.Join(',', normalized);
    }
}
