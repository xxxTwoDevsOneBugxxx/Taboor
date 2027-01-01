namespace Taboor_Domain.Entities.Support;

public class SupportCategory
{
    public Guid Id { get; private set; }
    public string Code { get; private set; } = null!;
    public string NameEn { get; private set; } = null!;
    public string NameAr { get; private set; } = null!;
    public string? DescriptionEn { get; private set; }
    public string? DescriptionAr { get; private set; }
    public int DisplayOrder { get; private set; }
    public bool IsActive { get; private set; } = true;
    public bool AllowMobileApp { get; private set; } = true;
    public bool AllowBusinessDashboard { get; private set; } = true;
    public bool AllowPlatformAdmin { get; private set; } = true;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }

    private SupportCategory() { }

    public static SupportCategory Create(
        string code,
        string nameEn,
        string nameAr,
        string? descriptionEn,
        string? descriptionAr,
        int displayOrder,
        bool allowMobileApp = true,
        bool allowBusinessDashboard = true,
        bool allowPlatformAdmin = true,
        bool isActive = true)
    {
        return new SupportCategory
        {
            Id = Guid.NewGuid(),
            Code = code.Trim().ToLowerInvariant(),
            NameEn = nameEn.Trim(),
            NameAr = nameAr.Trim(),
            DescriptionEn = string.IsNullOrWhiteSpace(descriptionEn) ? null : descriptionEn.Trim(),
            DescriptionAr = string.IsNullOrWhiteSpace(descriptionAr) ? null : descriptionAr.Trim(),
            DisplayOrder = displayOrder,
            IsActive = isActive,
            AllowMobileApp = allowMobileApp,
            AllowBusinessDashboard = allowBusinessDashboard,
            AllowPlatformAdmin = allowPlatformAdmin,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public void Update(
        string nameEn,
        string nameAr,
        string? descriptionEn,
        string? descriptionAr,
        int displayOrder,
        bool allowMobileApp,
        bool allowBusinessDashboard,
        bool allowPlatformAdmin)
    {
        NameEn = nameEn.Trim();
        NameAr = nameAr.Trim();
        DescriptionEn = string.IsNullOrWhiteSpace(descriptionEn) ? null : descriptionEn.Trim();
        DescriptionAr = string.IsNullOrWhiteSpace(descriptionAr) ? null : descriptionAr.Trim();
        DisplayOrder = displayOrder;
        AllowMobileApp = allowMobileApp;
        AllowBusinessDashboard = allowBusinessDashboard;
        AllowPlatformAdmin = allowPlatformAdmin;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void SetOrder(int displayOrder)
    {
        DisplayOrder = displayOrder;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void Activate()
    {
        IsActive = true;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void Deactivate()
    {
        IsActive = false;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public bool SupportsSource(TicketSource source) => source switch
    {
        TicketSource.MobileApp => AllowMobileApp,
        TicketSource.BusinessDashboard => AllowBusinessDashboard,
        TicketSource.PlatformAdmin => AllowPlatformAdmin,
        _ => false
    };
}
