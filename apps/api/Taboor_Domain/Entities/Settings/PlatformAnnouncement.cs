using Taboor_Domain.Entities.Support;

namespace Taboor_Domain.Entities.Settings;

public enum AnnouncementAudienceType
{
    AllUsers = 1,
    Customers = 2,
    Companies = 3,
    SpecificCompanies = 4,
    PlanSubscribers = 5,
    PlatformEmployees = 6
}

public enum AnnouncementStatus
{
    Draft = 1,
    Scheduled = 2,
    Publishing = 3,
    Published = 4,
    Expired = 5,
    Canceled = 6
}

public class PlatformAnnouncement
{
    public Guid Id { get; private set; }
    public string TitleEn { get; private set; } = null!;
    public string TitleAr { get; private set; } = null!;
    public string ContentEn { get; private set; } = null!;
    public string ContentAr { get; private set; } = null!;
    public AnnouncementAudienceType TargetAudience { get; private set; }
    public string? TargetCompanyIdsJson { get; private set; }
    public string? TargetPlanIdsJson { get; private set; }
    public bool SendInApp { get; private set; } = true;
    public bool SendEmail { get; private set; }
    public AnnouncementStatus Status { get; private set; } = AnnouncementStatus.Draft;
    public DateTime? ScheduledAtUtc { get; private set; }
    public DateTime? PublishedAtUtc { get; private set; }
    public DateTime? ExpiresAtUtc { get; private set; }
    public DateTime? CanceledAtUtc { get; private set; }
    public int EstimatedRecipientCount { get; private set; }
    public int TargetRecipientCount { get; private set; }
    public int InAppDeliveredCount { get; private set; }
    public int EmailQueuedCount { get; private set; }
    public int EmailSuppressedCount { get; private set; }
    public string? CreatedByUserId { get; private set; }
    public string? CreatedByDisplayName { get; private set; }
    public string? UpdatedByUserId { get; private set; }
    public string? UpdatedByDisplayName { get; private set; }
    public string? PublishedByUserId { get; private set; }
    public string? PublishedByDisplayName { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = Guid.NewGuid().ToString("N");

    public ICollection<PlatformAnnouncementDelivery> Deliveries { get; private set; } = [];

    private PlatformAnnouncement() { }

    public static PlatformAnnouncement CreateDraft(
        string titleEn,
        string titleAr,
        string contentEn,
        string contentAr,
        AnnouncementAudienceType targetAudience,
        string? targetCompanyIdsJson,
        string? targetPlanIdsJson,
        bool sendInApp,
        bool sendEmail,
        DateTime? expiresAtUtc,
        int estimatedRecipientCount,
        string? actorUserId,
        string? actorDisplayName)
    {
        var now = DateTime.UtcNow;
        return new PlatformAnnouncement
        {
            Id = Guid.NewGuid(),
            TitleEn = titleEn.Trim(),
            TitleAr = titleAr.Trim(),
            ContentEn = contentEn.Trim(),
            ContentAr = contentAr.Trim(),
            TargetAudience = targetAudience,
            TargetCompanyIdsJson = targetCompanyIdsJson,
            TargetPlanIdsJson = targetPlanIdsJson,
            SendInApp = sendInApp,
            SendEmail = sendEmail,
            Status = AnnouncementStatus.Draft,
            ExpiresAtUtc = expiresAtUtc,
            EstimatedRecipientCount = estimatedRecipientCount,
            CreatedByUserId = actorUserId,
            CreatedByDisplayName = actorDisplayName,
            UpdatedByUserId = actorUserId,
            UpdatedByDisplayName = actorDisplayName,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void UpdateDraft(
        string titleEn,
        string titleAr,
        string contentEn,
        string contentAr,
        AnnouncementAudienceType targetAudience,
        string? targetCompanyIdsJson,
        string? targetPlanIdsJson,
        bool sendInApp,
        bool sendEmail,
        DateTime? expiresAtUtc,
        int estimatedRecipientCount,
        string? actorUserId,
        string? actorDisplayName)
    {
        TitleEn = titleEn.Trim();
        TitleAr = titleAr.Trim();
        ContentEn = contentEn.Trim();
        ContentAr = contentAr.Trim();
        TargetAudience = targetAudience;
        TargetCompanyIdsJson = targetCompanyIdsJson;
        TargetPlanIdsJson = targetPlanIdsJson;
        SendInApp = sendInApp;
        SendEmail = sendEmail;
        ExpiresAtUtc = expiresAtUtc;
        EstimatedRecipientCount = estimatedRecipientCount;
        UpdatedByUserId = actorUserId;
        UpdatedByDisplayName = actorDisplayName;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Schedule(DateTime scheduledAtUtc, int estimatedRecipientCount, string? actorUserId, string? actorDisplayName)
    {
        Status = AnnouncementStatus.Scheduled;
        ScheduledAtUtc = scheduledAtUtc;
        EstimatedRecipientCount = estimatedRecipientCount;
        UpdatedByUserId = actorUserId;
        UpdatedByDisplayName = actorDisplayName;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkPublishing(int targetRecipientCount, string? actorUserId, string? actorDisplayName)
    {
        Status = AnnouncementStatus.Publishing;
        TargetRecipientCount = targetRecipientCount;
        PublishedByUserId ??= actorUserId;
        PublishedByDisplayName ??= actorDisplayName;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkPublished(int targetRecipientCount, int inAppDelivered, int emailQueued, int emailSuppressed, DateTime publishedAtUtc)
    {
        Status = AnnouncementStatus.Published;
        TargetRecipientCount = targetRecipientCount;
        InAppDeliveredCount = inAppDelivered;
        EmailQueuedCount = emailQueued;
        EmailSuppressedCount = emailSuppressed;
        PublishedAtUtc ??= publishedAtUtc;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkExpired()
    {
        Status = AnnouncementStatus.Expired;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Cancel(string? actorUserId, string? actorDisplayName)
    {
        Status = AnnouncementStatus.Canceled;
        CanceledAtUtc = DateTime.UtcNow;
        UpdatedByUserId = actorUserId;
        UpdatedByDisplayName = actorDisplayName;
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}

public class PlatformAnnouncementDelivery
{
    public Guid Id { get; private set; }
    public Guid AnnouncementId { get; private set; }
    public string RecipientUserId { get; private set; } = null!;
    public NotificationChannel Channel { get; private set; }
    public string Status { get; private set; } = null!;
    public DateTime CreatedAtUtc { get; private set; }

    public PlatformAnnouncement Announcement { get; private set; } = null!;

    private PlatformAnnouncementDelivery() { }

    public static PlatformAnnouncementDelivery Create(
        Guid announcementId,
        string recipientUserId,
        NotificationChannel channel,
        string status)
    {
        return new PlatformAnnouncementDelivery
        {
            Id = Guid.NewGuid(),
            AnnouncementId = announcementId,
            RecipientUserId = recipientUserId,
            Channel = channel,
            Status = status,
            CreatedAtUtc = DateTime.UtcNow
        };
    }
}
