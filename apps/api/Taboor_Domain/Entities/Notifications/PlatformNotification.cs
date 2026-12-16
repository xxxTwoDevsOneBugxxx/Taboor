using Taboor_Domain.Entities.Support;

namespace Taboor_Domain.Entities.Notifications;

public class PlatformNotification
{
    public Guid Id { get; private set; }
    public string RecipientUserId { get; private set; } = null!;
    public string EventType { get; private set; } = null!;
    public string TitleEn { get; private set; } = null!;
    public string TitleAr { get; private set; } = null!;
    public string BodyEn { get; private set; } = null!;
    public string BodyAr { get; private set; } = null!;
    public string? DeepLink { get; private set; }
    public string ModuleKey { get; private set; } = null!;
    public string? EntityType { get; private set; }
    public string? EntityId { get; private set; }
    public bool IsRead { get; private set; }
    public DateTime? ReadAtUtc { get; private set; }
    public string? DeduplicationKey { get; private set; }
    public string? MetadataJson { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private PlatformNotification() { }

    public static PlatformNotification Create(
        string recipientUserId,
        string eventType,
        string titleEn,
        string titleAr,
        string bodyEn,
        string bodyAr,
        string moduleKey,
        string? deepLink = null,
        string? entityType = null,
        string? entityId = null,
        string? deduplicationKey = null,
        string? metadataJson = null)
    {
        return new PlatformNotification
        {
            Id = Guid.NewGuid(),
            RecipientUserId = recipientUserId,
            EventType = eventType.Trim(),
            TitleEn = titleEn.Trim(),
            TitleAr = titleAr.Trim(),
            BodyEn = bodyEn.Trim(),
            BodyAr = bodyAr.Trim(),
            ModuleKey = moduleKey.Trim(),
            DeepLink = string.IsNullOrWhiteSpace(deepLink) ? null : deepLink.Trim(),
            EntityType = entityType,
            EntityId = entityId,
            DeduplicationKey = string.IsNullOrWhiteSpace(deduplicationKey) ? null : deduplicationKey.Trim(),
            MetadataJson = metadataJson,
            IsRead = false,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public void MarkAsRead(DateTime utcNow)
    {
        if (!IsRead)
        {
            IsRead = true;
            ReadAtUtc = utcNow;
        }
    }
}

public class NotificationPreference
{
    public Guid Id { get; private set; }
    public string UserId { get; private set; } = null!;
    public string EventType { get; private set; } = null!;
    public bool InAppEnabled { get; private set; } = true;
    public bool EmailEnabled { get; private set; } = true;
    public bool PushEnabled { get; private set; } = true;
    public DateTime UpdatedAtUtc { get; private set; }

    private NotificationPreference() { }

    public static NotificationPreference Create(
        string userId,
        string eventType,
        bool inAppEnabled = true,
        bool emailEnabled = true,
        bool pushEnabled = true)
    {
        return new NotificationPreference
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            EventType = eventType.Trim(),
            InAppEnabled = inAppEnabled,
            EmailEnabled = emailEnabled,
            PushEnabled = pushEnabled,
            UpdatedAtUtc = DateTime.UtcNow
        };
    }

    public void Update(bool inAppEnabled, bool emailEnabled, bool pushEnabled)
    {
        InAppEnabled = inAppEnabled;
        EmailEnabled = emailEnabled;
        PushEnabled = pushEnabled;
        UpdatedAtUtc = DateTime.UtcNow;
    }
}

public class NotificationDeliveryLog
{
    public Guid Id { get; private set; }
    public Guid NotificationId { get; private set; }
    public NotificationChannel Channel { get; private set; }
    public NotificationDeliveryStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public string? LastError { get; private set; }
    public DateTime? NextAttemptAtUtc { get; private set; }
    public DateTime? DeliveredAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private NotificationDeliveryLog() { }

    public static NotificationDeliveryLog CreatePending(Guid notificationId, NotificationChannel channel)
    {
        return new NotificationDeliveryLog
        {
            Id = Guid.NewGuid(),
            NotificationId = notificationId,
            Channel = channel,
            Status = NotificationDeliveryStatus.Pending,
            AttemptCount = 0,
            NextAttemptAtUtc = DateTime.UtcNow,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public void MarkDelivered(DateTime utcNow)
    {
        AttemptCount++;
        Status = NotificationDeliveryStatus.Delivered;
        DeliveredAtUtc = utcNow;
        LastError = null;
        NextAttemptAtUtc = null;
    }

    public void MarkSuppressed(string reason, DateTime utcNow)
    {
        Status = NotificationDeliveryStatus.Suppressed;
        LastError = reason.Length > 500 ? reason[..500] : reason;
        NextAttemptAtUtc = null;
        DeliveredAtUtc = null;
    }

    public void MarkFailed(string error, DateTime utcNow, TimeSpan? retryDelay = null)
    {
        AttemptCount++;
        LastError = error.Length > 500 ? error[..500] : error;
        if (AttemptCount >= 3 || retryDelay is null)
        {
            Status = NotificationDeliveryStatus.Failed;
            NextAttemptAtUtc = null;
        }
        else
        {
            Status = NotificationDeliveryStatus.Pending;
            NextAttemptAtUtc = utcNow.Add(retryDelay.Value);
        }
    }
}
