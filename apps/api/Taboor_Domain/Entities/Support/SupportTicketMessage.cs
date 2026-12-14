namespace Taboor_Domain.Entities.Support;

public class SupportTicketMessage
{
    public Guid Id { get; private set; }
    public Guid TicketId { get; private set; }
    public string SenderUserId { get; private set; } = null!;
    public TicketMessageType MessageType { get; private set; }
    public string Body { get; private set; } = null!;
    public Guid? ReplyToMessageId { get; private set; }
    public string? IdempotencyKey { get; private set; }
    public string? MentionedUserIdsJson { get; private set; }
    public bool IsRedacted { get; private set; }
    public DateTime? RedactedAtUtc { get; private set; }
    public string? RedactedByUserId { get; private set; }
    public string? RedactionReason { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private readonly List<SupportTicketAttachment> _attachments = [];
    public IReadOnlyCollection<SupportTicketAttachment> Attachments => _attachments.AsReadOnly();

    private SupportTicketMessage() { }

    public static SupportTicketMessage Create(
        Guid ticketId,
        string senderUserId,
        TicketMessageType messageType,
        string body,
        Guid? replyToMessageId = null,
        string? idempotencyKey = null,
        string? mentionedUserIdsJson = null,
        DateTime? createdAtUtc = null)
    {
        return new SupportTicketMessage
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            SenderUserId = senderUserId,
            MessageType = messageType,
            Body = body.Trim(),
            ReplyToMessageId = replyToMessageId,
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim(),
            MentionedUserIdsJson = mentionedUserIdsJson,
            CreatedAtUtc = createdAtUtc ?? DateTime.UtcNow
        };
    }

    public void Redact(string redactedByUserId, string reason, DateTime utcNow)
    {
        IsRedacted = true;
        Body = "[REDACTED]";
        MentionedUserIdsJson = null;
        RedactedByUserId = redactedByUserId;
        RedactionReason = reason.Trim();
        RedactedAtUtc = utcNow;
    }

    public void ReassignTicket(Guid primaryTicketId)
    {
        TicketId = primaryTicketId;
    }
}

public class SupportTicketAttachment
{
    public Guid Id { get; private set; }
    public Guid TicketId { get; private set; }
    public Guid? MessageId { get; private set; }
    public string UploadedByUserId { get; private set; } = null!;
    public string OriginalFileName { get; private set; } = null!;
    public string StorageKey { get; private set; } = null!;
    public string ContentType { get; private set; } = null!;
    public AttachmentType AttachmentType { get; private set; }
    public long SizeBytes { get; private set; }
    public AttachmentScanStatus ScanStatus { get; private set; } = AttachmentScanStatus.Verified;
    public bool IsInternalOnly { get; private set; }
    public bool IsRedacted { get; private set; }
    public bool IsExpired { get; private set; }
    public DateTime? ExpiredAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private SupportTicketAttachment() { }

    public static SupportTicketAttachment Create(
        Guid ticketId,
        string uploadedByUserId,
        string originalFileName,
        string storageKey,
        string contentType,
        AttachmentType attachmentType,
        long sizeBytes,
        DateTime expiresAtUtc,
        bool isInternalOnly = false,
        AttachmentScanStatus scanStatus = AttachmentScanStatus.Verified)
    {
        return new SupportTicketAttachment
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            UploadedByUserId = uploadedByUserId,
            OriginalFileName = originalFileName.Trim(),
            StorageKey = storageKey.Trim(),
            ContentType = contentType.Trim(),
            AttachmentType = attachmentType,
            SizeBytes = sizeBytes,
            ScanStatus = scanStatus,
            IsInternalOnly = isInternalOnly,
            ExpiresAtUtc = expiresAtUtc,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public void AttachToMessage(Guid messageId, bool isInternalOnly)
    {
        MessageId = messageId;
        IsInternalOnly = isInternalOnly;
    }

    public void ReassignTicket(Guid primaryTicketId)
    {
        TicketId = primaryTicketId;
    }

    public void MarkRedacted()
    {
        IsRedacted = true;
    }

    public void MarkExpired(DateTime utcNow)
    {
        if (!IsExpired)
        {
            IsExpired = true;
            ExpiredAtUtc = utcNow;
        }
    }
}

public class SupportTicketReadState
{
    public Guid Id { get; private set; }
    public Guid TicketId { get; private set; }
    public string UserId { get; private set; } = null!;
    public Guid? LastReadMessageId { get; private set; }
    public DateTime LastReadAtUtc { get; private set; }

    private SupportTicketReadState() { }

    public static SupportTicketReadState Create(Guid ticketId, string userId, Guid? lastReadMessageId, DateTime utcNow)
    {
        return new SupportTicketReadState
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            UserId = userId,
            LastReadMessageId = lastReadMessageId,
            LastReadAtUtc = utcNow
        };
    }

    public void MarkRead(Guid? lastReadMessageId, DateTime utcNow)
    {
        if (lastReadMessageId.HasValue)
        {
            LastReadMessageId = lastReadMessageId;
        }
        if (utcNow > LastReadAtUtc)
        {
            LastReadAtUtc = utcNow;
        }
    }
}
