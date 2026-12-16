namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Tokenized, provider-referenced saved payment method owned by a Tenant.
/// Never stores full PAN, CVV, or raw card credentials.
/// </summary>
public class TenantPaymentMethod
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public BillingEnvironment Environment { get; private set; }
    public string ProviderKey { get; private set; } = null!;
    public string ProviderTokenReference { get; private set; } = null!;
    public string CardBrand { get; private set; } = null!;
    public string Last4 { get; private set; } = null!;
    public int ExpMonth { get; private set; }
    public int ExpYear { get; private set; }
    public bool IsDefault { get; private set; }
    public bool IsBackup { get; private set; }
    public bool BackupAuthorized { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public DateTime? RemovedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public Tenant Tenant { get; private set; } = null!;

    private TenantPaymentMethod() { }

    public static TenantPaymentMethod Create(
        Guid tenantId,
        BillingEnvironment environment,
        string providerKey,
        string providerTokenReference,
        string cardBrand,
        string last4,
        int expMonth,
        int expYear,
        bool isDefault = false,
        bool isBackup = false,
        bool backupAuthorized = false)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId is required.", nameof(tenantId));
        if (string.IsNullOrWhiteSpace(providerKey))
            throw new ArgumentException("ProviderKey is required.", nameof(providerKey));
        if (string.IsNullOrWhiteSpace(providerTokenReference))
            throw new ArgumentException("ProviderTokenReference is required.", nameof(providerTokenReference));
        if (string.IsNullOrWhiteSpace(cardBrand))
            throw new ArgumentException("CardBrand is required.", nameof(cardBrand));

        var normalizedLast4 = (last4 ?? string.Empty).Trim();
        if (normalizedLast4.Length != 4 || !normalizedLast4.All(char.IsDigit))
            throw new ArgumentException("Last4 must be exactly 4 digits.", nameof(last4));

        if (expMonth is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(expMonth), "ExpMonth must be between 1 and 12.");
        if (expYear is < 2020 or > 2100)
            throw new ArgumentOutOfRangeException(nameof(expYear), "ExpYear is out of valid range.");
        if (isDefault && isBackup)
            throw new InvalidOperationException("A payment method cannot be both Default and Backup.");
        if (backupAuthorized && !isBackup)
            throw new InvalidOperationException("BackupAuthorized can only be set when IsBackup is true.");

        return new TenantPaymentMethod
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Environment = environment,
            ProviderKey = providerKey.Trim().ToLowerInvariant(),
            ProviderTokenReference = providerTokenReference.Trim(),
            CardBrand = cardBrand.Trim(),
            Last4 = normalizedLast4,
            ExpMonth = expMonth,
            ExpYear = expYear,
            IsDefault = isDefault,
            IsBackup = isBackup,
            BackupAuthorized = backupAuthorized,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public bool IsExpired(DateTime utcNow)
    {
        var lastDayOfExpMonth = new DateTime(ExpYear, ExpMonth, DateTime.DaysInMonth(ExpYear, ExpMonth), 23, 59, 59, DateTimeKind.Utc);
        return utcNow > lastDayOfExpMonth;
    }

    public void SetDefault(bool isDefault)
    {
        if (!IsActive && isDefault)
            throw new InvalidOperationException("Inactive payment method cannot be set as default.");

        IsDefault = isDefault;
        if (isDefault)
        {
            IsBackup = false;
            BackupAuthorized = false;
        }
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void SetBackup(bool isBackup, bool backupAuthorized)
    {
        if (!IsActive && isBackup)
            throw new InvalidOperationException("Inactive payment method cannot be set as backup.");
        if (backupAuthorized && !isBackup)
            throw new InvalidOperationException("BackupAuthorized requires IsBackup = true.");

        IsBackup = isBackup;
        BackupAuthorized = backupAuthorized;
        if (isBackup)
        {
            IsDefault = false;
        }
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Remove()
    {
        if (!IsActive) return;

        IsActive = false;
        IsDefault = false;
        IsBackup = false;
        BackupAuthorized = false;
        RemovedAtUtc = DateTime.UtcNow;
        UpdatedAtUtc = RemovedAtUtc;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}
