namespace Taboor_Domain.Entities;

/// <summary>
/// Represents a business organization/tenant (e.g., clinic, salon, auto workshop, service center)
/// subscribing to the Taboor SaaS platform.
/// Fully encapsulated Rich Domain Entity: state changes are strictly governed by domain methods.
/// </summary>
public class Tenant
{
    public Guid Id { get; private set; }

    /// <summary>
    /// The public commercial display name of the tenant (e.g., "Al-Amal Medical Center").
    /// </summary>
    public string Name { get; private set; } = null!;

    /// <summary>
    /// Unique URL-friendly slug used for subdomain or routing (e.g., "al-amal-medical").
    /// </summary>
    public string Slug { get; private set; } = null!;

    /// <summary>
    /// URL to the business logo image.
    /// </summary>
    public string? LogoUrl { get; private set; }

    /// <summary>
    /// Business category (Healthcare, Banking, Retail, etc.).
    /// </summary>
    public BusinessCategory Category { get; private set; } = BusinessCategory.Unspecified;

    /// <summary>
    /// Optional commercial description of the company.
    /// </summary>
    public string? Description { get; private set; }

    /// <summary>
    /// Optional headquarters street address.
    /// </summary>
    public string? HeadquartersAddress { get; private set; }

    /// <summary>
    /// Optional official website URL.
    /// </summary>
    public string? WebsiteUrl { get; private set; }

    /// <summary>
    /// Primary business contact and billing email address.
    /// </summary>
    public string ContactEmail { get; private set; } = null!;

    /// <summary>
    /// Primary business contact phone number.
    /// </summary>
    public string ContactPhone { get; private set; } = null!;

    /// <summary>
    /// System-managed ISO 3166-1 alpha-2 country code (e.g., "EG").
    /// </summary>
    public string CountryCode { get; private set; } = "EG";

    /// <summary>
    /// System-managed default communication language (e.g., "ar").
    /// </summary>
    public string DefaultLanguage { get; private set; } = "ar";

    /// <summary>
    /// System-managed IANA timezone identifier (e.g., "Africa/Cairo").
    /// </summary>
    public string TimeZone { get; private set; } = "Africa/Cairo";

    /// <summary>
    /// System-managed ISO 4217 currency code (e.g., "EGP").
    /// </summary>
    public string Currency { get; private set; } = "EGP";

    /// <summary>
    /// Origin of how the tenant was onboarded.
    /// </summary>
    public TenantCreationSource CreationSource { get; private set; } = TenantCreationSource.PlatformAdmin;

    /// <summary>
    /// Administrative lifecycle status of the tenant.
    /// </summary>
    public TenantStatus Status { get; private set; } = TenantStatus.Active;

    public DateTime? SuspendedAt { get; private set; }

    public string? SuspendedByUserId { get; private set; }

    public string? SuspensionReason { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTime? DeletedAt { get; private set; }

    public string? DeletedByUserId { get; private set; }

    public TenantStatus? PreviousStatusBeforeDelete { get; private set; }

    public string? DeletionReason { get; private set; }

    public string ConcurrencyStamp { get; private set; } = Guid.NewGuid().ToString("N");

    public DateTime CreatedAt { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    /// <summary>
    /// Private constructor for EF Core reflection materialization.
    /// </summary>
    private Tenant() { }

    /// <summary>
    /// Named Static Factory Method to create a newly registered valid tenant.
    /// </summary>
    public static Tenant Create(
        string name,
        string slug,
        string contactEmail,
        string contactPhone,
        string? logoUrl = null,
        BusinessCategory category = BusinessCategory.Unspecified,
        string? description = null,
        string? headquartersAddress = null,
        string? websiteUrl = null,
        string countryCode = "EG",
        string defaultLanguage = "ar",
        string timeZone = "Africa/Cairo",
        string currency = "EGP",
        TenantCreationSource creationSource = TenantCreationSource.PlatformAdmin,
        TenantStatus initialStatus = TenantStatus.Active)
    {
        return new Tenant
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            Slug = slug.Trim().ToLowerInvariant(),
            ContactEmail = contactEmail.Trim().ToLowerInvariant(),
            ContactPhone = contactPhone.Trim(),
            LogoUrl = NormalizeOptional(logoUrl),
            Category = category,
            Description = NormalizeOptional(description),
            HeadquartersAddress = NormalizeOptional(headquartersAddress),
            WebsiteUrl = NormalizeOptional(websiteUrl),
            CountryCode = string.IsNullOrWhiteSpace(countryCode) ? "EG" : countryCode.Trim().ToUpperInvariant(),
            DefaultLanguage = string.IsNullOrWhiteSpace(defaultLanguage) ? "ar" : defaultLanguage.Trim().ToLowerInvariant(),
            TimeZone = string.IsNullOrWhiteSpace(timeZone) ? "Africa/Cairo" : timeZone.Trim(),
            Currency = string.IsNullOrWhiteSpace(currency) ? "EGP" : currency.Trim().ToUpperInvariant(),
            CreationSource = creationSource,
            Status = initialStatus,
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            CreatedAt = DateTime.UtcNow
        };
    }

    #region Domain Behaviors

    /// <summary>
    /// Updates the commercial profile details of the tenant.
    /// </summary>
    public void UpdateProfile(
        string name,
        string contactEmail,
        string contactPhone,
        string? logoUrl,
        BusinessCategory? category = null,
        string? description = null,
        string? headquartersAddress = null,
        string? websiteUrl = null)
    {
        Name = name.Trim();
        ContactEmail = contactEmail.Trim().ToLowerInvariant();
        ContactPhone = contactPhone.Trim();
        LogoUrl = NormalizeOptional(logoUrl);
        if (category.HasValue)
        {
            Category = category.Value;
        }
        Description = NormalizeOptional(description);
        HeadquartersAddress = NormalizeOptional(headquartersAddress);
        WebsiteUrl = NormalizeOptional(websiteUrl);
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void UpdateLogo(string? logoUrl)
    {
        LogoUrl = NormalizeOptional(logoUrl);
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    /// <summary>
    /// Administratively suspends the tenant, blocking management operations.
    /// </summary>
    public void Suspend(string? reason = null, string? actorUserId = null)
    {
        Status = TenantStatus.Suspended;
        SuspendedAt = DateTime.UtcNow;
        SuspendedByUserId = NormalizeOptional(actorUserId);
        SuspensionReason = NormalizeOptional(reason);
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    /// <summary>
    /// Re-activates a previously suspended or pending tenant.
    /// </summary>
    public void Activate()
    {
        Status = TenantStatus.Active;
        SuspendedAt = null;
        SuspendedByUserId = null;
        SuspensionReason = null;
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    /// <summary>
    /// Soft-deletes the tenant while preserving its slug, relationships, and history.
    /// </summary>
    public void SoftDelete(string? actorUserId, string? reason = null)
    {
        if (IsDeleted)
        {
            return;
        }

        PreviousStatusBeforeDelete = Status;
        IsDeleted = true;
        DeletedAt = DateTime.UtcNow;
        DeletedByUserId = NormalizeOptional(actorUserId);
        DeletionReason = NormalizeOptional(reason);
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    /// <summary>
    /// Restores a soft-deleted tenant back to its previous administrative status.
    /// </summary>
    public void Restore()
    {
        if (!IsDeleted)
        {
            return;
        }

        Status = PreviousStatusBeforeDelete ?? TenantStatus.Pending;
        IsDeleted = false;
        DeletedAt = null;
        DeletedByUserId = null;
        PreviousStatusBeforeDelete = null;
        DeletionReason = null;
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void TouchConcurrencyStamp()
    {
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    #endregion
}
