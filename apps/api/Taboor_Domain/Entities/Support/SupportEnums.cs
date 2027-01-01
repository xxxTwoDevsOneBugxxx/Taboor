namespace Taboor_Domain.Entities.Support;

public enum TicketSource
{
    MobileApp = 1,
    BusinessDashboard = 2,
    PlatformAdmin = 3
}

public enum TicketStatus
{
    Open = 1,
    InProgress = 2,
    WaitingForCustomer = 3,
    WaitingForInternalTeam = 4,
    Resolved = 5,
    Closed = 6,
    Reopened = 7
}

public enum TicketPriority
{
    Low = 1,
    Medium = 2,
    High = 3,
    Urgent = 4
}

public enum TicketMessageType
{
    PublicReply = 1,
    InternalNote = 2
}

public enum SupportPresenceStatus
{
    Available = 1,
    Busy = 2,
    Away = 3,
    Offline = 4
}

public enum TemporaryAccessStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    Revoked = 4,
    Expired = 5
}

public enum AttachmentType
{
    Image = 1,
    Document = 2,
    Video = 3,
    Audio = 4
}

public enum AttachmentScanStatus
{
    Verified = 1,
    Quarantined = 2
}

public enum TicketLinkEntityType
{
    User = 1,
    Tenant = 2,
    Branch = 3,
    Subscription = 4,
    Plan = 5,
    Payment = 6,
    Appointment = 7,
    QueueTicket = 8
}

public enum SupportPreferredView
{
    Inbox = 1,
    Table = 2
}

public enum NotificationChannel
{
    InApp = 1,
    Email = 2,
    MobilePush = 3
}

public enum NotificationDeliveryStatus
{
    Pending = 1,
    Delivered = 2,
    Failed = 3,
    Suppressed = 4
}
