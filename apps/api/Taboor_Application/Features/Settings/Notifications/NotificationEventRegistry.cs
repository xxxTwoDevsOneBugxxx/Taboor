using System.Collections.ObjectModel;

namespace Taboor_Application.Features.Settings.Notifications;

public static class NotificationEventCategories
{
    public const string Security = "Security";
    public const string Support = "Support";
    public const string Announcements = "Announcements";
}

public static class NotificationEventTypes
{
    public const string SecurityNewSession = "Security.NewSession";
    public const string SecurityPasswordChanged = "Security.PasswordChanged";
    public const string SecurityAccountLockout = "Security.AccountLockout";
    public const string SecuritySessionRevoked = "Security.SessionRevoked";

    public const string SupportTicketCreated = "support.ticket_created";
    public const string SupportTicketReplied = "support.ticket_replied";
    public const string SupportTempAccessRequested = "support.temp_access_requested";
    public const string SupportTempAccessDecided = "support.temp_access_decided";
    public const string SupportTicketResolved = "support.ticket_resolved";
    public const string SupportTicketClosed = "support.ticket_closed";
    public const string SupportTicketAssigned = "support.ticket_assigned";
    public const string SupportTicketEscalated = "support.ticket_escalated";

    public const string PlatformAnnouncement = "platform.announcement";
}

public sealed record NotificationEventDefinition(
    string EventType,
    string Category,
    string TitleKey,
    string DescriptionKey,
    string ProducerKey,
    string AudienceKey,
    bool SupportsInApp,
    bool SupportsEmail,
    bool IsMandatory,
    bool DefaultInAppEnabled = true,
    bool DefaultEmailEnabled = true);

/// <summary>
/// Authoritative code-defined registry of operational notification events with real producers.
/// </summary>
public static class NotificationEventRegistry
{
    private static readonly IReadOnlyList<NotificationEventDefinition> _all = new ReadOnlyCollection<NotificationEventDefinition>(
    [
        // Security events (Mandatory — cannot be disabled via optional notification settings)
        new(
            NotificationEventTypes.SecurityNewSession,
            NotificationEventCategories.Security,
            "Notifications.Event.SecurityNewSession.Title",
            "Notifications.Event.SecurityNewSession.Description",
            "Notifications.Producer.SecurityRuntime",
            "Notifications.Audience.AffectedUser",
            SupportsInApp: true,
            SupportsEmail: true,
            IsMandatory: true),
        new(
            NotificationEventTypes.SecurityPasswordChanged,
            NotificationEventCategories.Security,
            "Notifications.Event.SecurityPasswordChanged.Title",
            "Notifications.Event.SecurityPasswordChanged.Description",
            "Notifications.Producer.SecurityRuntime",
            "Notifications.Audience.AffectedUser",
            SupportsInApp: true,
            SupportsEmail: true,
            IsMandatory: true),
        new(
            NotificationEventTypes.SecurityAccountLockout,
            NotificationEventCategories.Security,
            "Notifications.Event.SecurityAccountLockout.Title",
            "Notifications.Event.SecurityAccountLockout.Description",
            "Notifications.Producer.SecurityRuntime",
            "Notifications.Audience.AffectedUser",
            SupportsInApp: true,
            SupportsEmail: true,
            IsMandatory: true),
        new(
            NotificationEventTypes.SecuritySessionRevoked,
            NotificationEventCategories.Security,
            "Notifications.Event.SecuritySessionRevoked.Title",
            "Notifications.Event.SecuritySessionRevoked.Description",
            "Notifications.Producer.SecurityRuntime",
            "Notifications.Audience.AffectedUser",
            SupportsInApp: true,
            SupportsEmail: true,
            IsMandatory: true),

        // Support events (Optional — subject to global, event, and user preference policies)
        new(
            NotificationEventTypes.SupportTicketCreated,
            NotificationEventCategories.Support,
            "Notifications.Event.SupportTicketCreated.Title",
            "Notifications.Event.SupportTicketCreated.Description",
            "Notifications.Producer.SupportCommands",
            "Notifications.Audience.TicketParticipants",
            SupportsInApp: true,
            SupportsEmail: true,
            IsMandatory: false),
        new(
            NotificationEventTypes.SupportTicketReplied,
            NotificationEventCategories.Support,
            "Notifications.Event.SupportTicketReplied.Title",
            "Notifications.Event.SupportTicketReplied.Description",
            "Notifications.Producer.SupportCommands",
            "Notifications.Audience.TicketParticipants",
            SupportsInApp: true,
            SupportsEmail: true,
            IsMandatory: false),
        new(
            NotificationEventTypes.SupportTempAccessRequested,
            NotificationEventCategories.Support,
            "Notifications.Event.SupportTempAccessRequested.Title",
            "Notifications.Event.SupportTempAccessRequested.Description",
            "Notifications.Producer.SupportCommands",
            "Notifications.Audience.TenantOwner",
            SupportsInApp: true,
            SupportsEmail: true,
            IsMandatory: false),
        new(
            NotificationEventTypes.SupportTempAccessDecided,
            NotificationEventCategories.Support,
            "Notifications.Event.SupportTempAccessDecided.Title",
            "Notifications.Event.SupportTempAccessDecided.Description",
            "Notifications.Producer.SupportCommands",
            "Notifications.Audience.SupportAgent",
            SupportsInApp: true,
            SupportsEmail: true,
            IsMandatory: false),
        new(
            NotificationEventTypes.SupportTicketResolved,
            NotificationEventCategories.Support,
            "Notifications.Event.SupportTicketResolved.Title",
            "Notifications.Event.SupportTicketResolved.Description",
            "Notifications.Producer.SupportCommands",
            "Notifications.Audience.TicketOwner",
            SupportsInApp: true,
            SupportsEmail: true,
            IsMandatory: false),
        new(
            NotificationEventTypes.SupportTicketClosed,
            NotificationEventCategories.Support,
            "Notifications.Event.SupportTicketClosed.Title",
            "Notifications.Event.SupportTicketClosed.Description",
            "Notifications.Producer.SupportCommands",
            "Notifications.Audience.TicketOwner",
            SupportsInApp: true,
            SupportsEmail: true,
            IsMandatory: false),
        new(
            NotificationEventTypes.SupportTicketAssigned,
            NotificationEventCategories.Support,
            "Notifications.Event.SupportTicketAssigned.Title",
            "Notifications.Event.SupportTicketAssigned.Description",
            "Notifications.Producer.SupportCommands",
            "Notifications.Audience.SupportAgent",
            SupportsInApp: true,
            SupportsEmail: true,
            IsMandatory: false),
        new(
            NotificationEventTypes.SupportTicketEscalated,
            NotificationEventCategories.Support,
            "Notifications.Event.SupportTicketEscalated.Title",
            "Notifications.Event.SupportTicketEscalated.Description",
            "Notifications.Producer.SupportCommands",
            "Notifications.Audience.SupportTeam",
            SupportsInApp: true,
            SupportsEmail: true,
            IsMandatory: false),

        // Platform Announcements (Step 8)
        new(
            NotificationEventTypes.PlatformAnnouncement,
            NotificationEventCategories.Announcements,
            "Notifications.Event.PlatformAnnouncement.Title",
            "Notifications.Event.PlatformAnnouncement.Description",
            "Notifications.Producer.AnnouncementService",
            "Notifications.Audience.TargetedRecipients",
            SupportsInApp: true,
            SupportsEmail: true,
            IsMandatory: false),
    ]);

    private static readonly IReadOnlyDictionary<string, NotificationEventDefinition> _byKey =
        _all.ToDictionary(e => e.EventType, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<NotificationEventDefinition> All => _all;

    public static NotificationEventDefinition? Find(string? eventType) =>
        string.IsNullOrWhiteSpace(eventType) ? null : _byKey.GetValueOrDefault(eventType.Trim());
}
