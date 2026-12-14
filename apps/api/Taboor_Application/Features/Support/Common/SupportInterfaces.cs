using Taboor_Domain.Entities.Notifications;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Support.Common;

public sealed record SupportRealtimeTicketEvent(
    Guid TicketId,
    string TicketNumber,
    string EventType,
    object? Payload,
    DateTime OccurredAtUtc);

public sealed record SupportRealtimeMessageEvent(
    Guid TicketId,
    Guid MessageId,
    string SenderUserId,
    string SenderName,
    TicketMessageType MessageType,
    string Body,
    Guid? ReplyToMessageId,
    DateTime CreatedAtUtc,
    IReadOnlyList<SupportAttachmentSummary> Attachments);

public sealed record SupportAttachmentSummary(
    Guid Id,
    string OriginalFileName,
    string ContentType,
    AttachmentType AttachmentType,
    long SizeBytes,
    bool IsRedacted,
    bool IsExpired);

public interface ISupportRealtimePublisher
{
    Task PublishTicketCreatedAsync(SupportTicket ticket, CancellationToken ct = default);
    Task PublishTicketUpdatedAsync(SupportTicket ticket, string eventType, object? payload = null, CancellationToken ct = default);
    Task PublishMessageCreatedAsync(SupportTicket ticket, SupportTicketMessage message, string senderName, IReadOnlyList<SupportAttachmentSummary> attachments, CancellationToken ct = default);
    Task PublishReadReceiptAsync(Guid ticketId, string userId, Guid? lastReadMessageId, DateTime readAtUtc, bool staffOnly, CancellationToken ct = default);
    Task PublishPresenceChangedAsync(string agentUserId, SupportPresenceStatus status, CancellationToken ct = default);
    Task PublishNotificationAsync(PlatformNotification notification, CancellationToken ct = default);
    bool IsUserActivelyViewingTicket(string userId, Guid ticketId);
}

public sealed record StoredAttachmentResult(
    string StorageKey,
    string SafeFileName,
    string ContentType,
    AttachmentType AttachmentType,
    long SizeBytes);

public interface ISupportAttachmentStorage
{
    Task<StoredAttachmentResult> SaveAsync(
        Stream content,
        string fileName,
        string contentType,
        SupportSettings settings,
        CancellationToken ct = default);

    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct = default);
    Task DeleteAsync(string storageKey, CancellationToken ct = default);
}

public sealed record NotificationDispatchRequest(
    string RecipientUserId,
    string EventType,
    string TitleEn,
    string TitleAr,
    string BodyEn,
    string BodyAr,
    string ModuleKey,
    string? DeepLink = null,
    string? EntityType = null,
    string? EntityId = null,
    string? DeduplicationKey = null,
    Guid? ActiveViewingTicketId = null,
    bool SendEmail = false,
    string? MetadataJson = null);

public interface INotificationService
{
    Task<PlatformNotification?> NotifyAsync(NotificationDispatchRequest request, CancellationToken ct = default);
    Task<int> ProcessPendingDeliveriesAsync(CancellationToken ct = default);
}
