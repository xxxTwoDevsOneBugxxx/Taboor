namespace Taboor_Domain.Entities.Support;

public class SupportTicketLink
{
    public Guid Id { get; private set; }
    public Guid TicketId { get; private set; }
    public TicketLinkEntityType EntityType { get; private set; }
    public string EntityId { get; private set; } = null!;
    public string DisplayLabel { get; private set; } = null!;
    public string CreatedByUserId { get; private set; } = null!;
    public DateTime CreatedAtUtc { get; private set; }

    private SupportTicketLink() { }

    public static SupportTicketLink Create(
        Guid ticketId,
        TicketLinkEntityType entityType,
        string entityId,
        string displayLabel,
        string createdByUserId)
    {
        return new SupportTicketLink
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            EntityType = entityType,
            EntityId = entityId.Trim(),
            DisplayLabel = displayLabel.Trim(),
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = DateTime.UtcNow
        };
    }
}

public class SupportRelatedTicket
{
    public Guid Id { get; private set; }
    public Guid TicketId { get; private set; }
    public Guid RelatedTicketId { get; private set; }
    public string RelationType { get; private set; } = "Related";
    public string CreatedByUserId { get; private set; } = null!;
    public DateTime CreatedAtUtc { get; private set; }

    private SupportRelatedTicket() { }

    public static SupportRelatedTicket Create(
        Guid ticketId,
        Guid relatedTicketId,
        string relationType,
        string createdByUserId)
    {
        return new SupportRelatedTicket
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            RelatedTicketId = relatedTicketId,
            RelationType = relationType.Trim(),
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = DateTime.UtcNow
        };
    }
}

public class SupportCannedResponse
{
    public Guid Id { get; private set; }
    public string? OwnerUserId { get; private set; }
    public Guid? CategoryId { get; private set; }
    public string TitleEn { get; private set; } = null!;
    public string TitleAr { get; private set; } = null!;
    public string BodyEn { get; private set; } = null!;
    public string BodyAr { get; private set; } = null!;
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }

    private SupportCannedResponse() { }

    public static SupportCannedResponse Create(
        string? ownerUserId,
        Guid? categoryId,
        string titleEn,
        string titleAr,
        string bodyEn,
        string bodyAr,
        bool isActive = true)
    {
        return new SupportCannedResponse
        {
            Id = Guid.NewGuid(),
            OwnerUserId = string.IsNullOrWhiteSpace(ownerUserId) ? null : ownerUserId,
            CategoryId = categoryId,
            TitleEn = titleEn.Trim(),
            TitleAr = titleAr.Trim(),
            BodyEn = bodyEn.Trim(),
            BodyAr = bodyAr.Trim(),
            IsActive = isActive,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public void Update(Guid? categoryId, string titleEn, string titleAr, string bodyEn, string bodyAr, bool isActive)
    {
        CategoryId = categoryId;
        TitleEn = titleEn.Trim();
        TitleAr = titleAr.Trim();
        BodyEn = bodyEn.Trim();
        BodyAr = bodyAr.Trim();
        IsActive = isActive;
        UpdatedAtUtc = DateTime.UtcNow;
    }
}

public class SupportSavedView
{
    public Guid Id { get; private set; }
    public string OwnerUserId { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string FiltersJson { get; private set; } = "{}";
    public SupportPreferredView PreferredView { get; private set; } = SupportPreferredView.Inbox;
    public bool IsDefault { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }

    private SupportSavedView() { }

    public static SupportSavedView Create(
        string ownerUserId,
        string name,
        string filtersJson,
        SupportPreferredView preferredView = SupportPreferredView.Inbox,
        bool isDefault = false)
    {
        return new SupportSavedView
        {
            Id = Guid.NewGuid(),
            OwnerUserId = ownerUserId,
            Name = name.Trim(),
            FiltersJson = string.IsNullOrWhiteSpace(filtersJson) ? "{}" : filtersJson,
            PreferredView = preferredView,
            IsDefault = isDefault,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public void Update(string name, string filtersJson, SupportPreferredView preferredView, bool isDefault)
    {
        Name = name.Trim();
        FiltersJson = string.IsNullOrWhiteSpace(filtersJson) ? "{}" : filtersJson;
        PreferredView = preferredView;
        IsDefault = isDefault;
        UpdatedAtUtc = DateTime.UtcNow;
    }
}

public class SupportTicketCsat
{
    public Guid Id { get; private set; }
    public Guid TicketId { get; private set; }
    public string OwnerUserId { get; private set; } = null!;
    public int Rating { get; private set; }
    public string? Comment { get; private set; }
    public DateTime SubmittedAtUtc { get; private set; }

    private SupportTicketCsat() { }

    public static SupportTicketCsat Create(Guid ticketId, string ownerUserId, int rating, string? comment, DateTime utcNow)
    {
        return new SupportTicketCsat
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            OwnerUserId = ownerUserId,
            Rating = Math.Clamp(rating, 1, 5),
            Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(),
            SubmittedAtUtc = utcNow
        };
    }
}
