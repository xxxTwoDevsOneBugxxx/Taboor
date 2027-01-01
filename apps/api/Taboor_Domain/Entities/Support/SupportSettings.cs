namespace Taboor_Domain.Entities.Support;

public class SupportSettings
{
    public int Id { get; private set; } = 1;
    public int AutoCloseResolvedHours { get; private set; } = 48;
    public int ArchiveAfterClosedDays { get; private set; } = 90;
    public int AttachmentRetentionDays { get; private set; } = 365;
    public bool AutoAssignmentEnabled { get; private set; }
    public string TimezoneId { get; private set; } = "Africa/Cairo";
    public string WorkingHoursJson { get; private set; } = DefaultWorkingHoursJson;
    public string HolidaysJson { get; private set; } = "[]";
    public string SlaTargetsJson { get; private set; } = DefaultSlaTargetsJson;
    public int SlaWarningThresholdPercent { get; private set; } = 80;
    public bool AutoEscalationEnabled { get; private set; }
    public int MaxImageMb { get; private set; } = 10;
    public int MaxDocumentMb { get; private set; } = 20;
    public int MaxVideoMb { get; private set; } = 50;
    public int MaxAudioMb { get; private set; } = 10;
    public int MaxAttachmentsPerMessage { get; private set; } = 5;
    public int MaxNewTicketsPerDay { get; private set; } = 5;
    public int MaxSimultaneousActiveTickets { get; private set; } = 3;
    public int MaxMessagesPerMinute { get; private set; } = 30;
    public int MaxMessageLength { get; private set; } = 5000;
    public int MaxSubjectLength { get; private set; } = 200;
    public bool CsatEnabled { get; private set; } = true;
    public int CsatWindowDays { get; private set; } = 7;
    public int MaxTempAccessHours { get; private set; } = 24;
    public bool InAppNotificationsEnabled { get; private set; } = true;
    public bool EmailNotificationsEnabled { get; private set; } = true;
    public bool SuppressEmailWhenViewing { get; private set; } = true;
    public DateTime UpdatedAtUtc { get; private set; } = DateTime.UtcNow;
    public string? UpdatedByUserId { get; private set; }
    public string ConcurrencyStamp { get; private set; } = Guid.NewGuid().ToString("N");

    public const string DefaultWorkingHoursJson =
        """{"sunday":{"enabled":true,"start":"09:00","end":"18:00"},"monday":{"enabled":true,"start":"09:00","end":"18:00"},"tuesday":{"enabled":true,"start":"09:00","end":"18:00"},"wednesday":{"enabled":true,"start":"09:00","end":"18:00"},"thursday":{"enabled":true,"start":"09:00","end":"18:00"},"friday":{"enabled":false,"start":"09:00","end":"18:00"},"saturday":{"enabled":false,"start":"09:00","end":"18:00"}}""";

    public const string DefaultSlaTargetsJson =
        """{"Low":{"firstResponseMinutes":480,"resolutionMinutes":4320},"Medium":{"firstResponseMinutes":120,"resolutionMinutes":1440},"High":{"firstResponseMinutes":30,"resolutionMinutes":480},"Urgent":{"firstResponseMinutes":10,"resolutionMinutes":120}}""";

    private SupportSettings() { }

    public static SupportSettings CreateDefault() => new()
    {
        Id = 1,
        UpdatedAtUtc = DateTime.UtcNow,
        ConcurrencyStamp = Guid.NewGuid().ToString("N")
    };

    public void UpdateGeneral(int autoCloseResolvedHours, int archiveAfterClosedDays, int attachmentRetentionDays, string updatedByUserId)
    {
        AutoCloseResolvedHours = Math.Clamp(autoCloseResolvedHours, 1, 720);
        ArchiveAfterClosedDays = Math.Clamp(archiveAfterClosedDays, 1, 3650);
        AttachmentRetentionDays = Math.Clamp(attachmentRetentionDays, 7, 3650);
        Touch(updatedByUserId);
    }

    public void UpdateAssignment(bool autoAssignmentEnabled, string updatedByUserId)
    {
        AutoAssignmentEnabled = autoAssignmentEnabled;
        Touch(updatedByUserId);
    }

    public void UpdateSlaAndSchedule(
        string timezoneId,
        string workingHoursJson,
        string holidaysJson,
        string slaTargetsJson,
        int warningThresholdPercent,
        bool autoEscalationEnabled,
        string updatedByUserId)
    {
        TimezoneId = string.IsNullOrWhiteSpace(timezoneId) ? "Africa/Cairo" : timezoneId.Trim();
        WorkingHoursJson = string.IsNullOrWhiteSpace(workingHoursJson) ? DefaultWorkingHoursJson : workingHoursJson;
        HolidaysJson = string.IsNullOrWhiteSpace(holidaysJson) ? "[]" : holidaysJson;
        SlaTargetsJson = string.IsNullOrWhiteSpace(slaTargetsJson) ? DefaultSlaTargetsJson : slaTargetsJson;
        SlaWarningThresholdPercent = Math.Clamp(warningThresholdPercent, 50, 99);
        AutoEscalationEnabled = autoEscalationEnabled;
        Touch(updatedByUserId);
    }

    public void UpdateAttachments(int maxImageMb, int maxDocumentMb, int maxVideoMb, int maxAudioMb, int maxAttachmentsPerMessage, string updatedByUserId)
    {
        MaxImageMb = Math.Clamp(maxImageMb, 1, 50);
        MaxDocumentMb = Math.Clamp(maxDocumentMb, 1, 100);
        MaxVideoMb = Math.Clamp(maxVideoMb, 1, 200);
        MaxAudioMb = Math.Clamp(maxAudioMb, 1, 50);
        MaxAttachmentsPerMessage = Math.Clamp(maxAttachmentsPerMessage, 1, 10);
        Touch(updatedByUserId);
    }

    public void UpdateAbusePrevention(int maxNewTicketsPerDay, int maxSimultaneousActiveTickets, int maxMessagesPerMinute, int maxMessageLength, int maxSubjectLength, string updatedByUserId)
    {
        MaxNewTicketsPerDay = Math.Clamp(maxNewTicketsPerDay, 1, 100);
        MaxSimultaneousActiveTickets = Math.Clamp(maxSimultaneousActiveTickets, 1, 50);
        MaxMessagesPerMinute = Math.Clamp(maxMessagesPerMinute, 1, 300);
        MaxMessageLength = Math.Clamp(maxMessageLength, 100, 20000);
        MaxSubjectLength = Math.Clamp(maxSubjectLength, 20, 500);
        Touch(updatedByUserId);
    }

    public void UpdateNotificationsAndFeedback(
        bool inAppEnabled,
        bool emailEnabled,
        bool suppressEmailWhenViewing,
        bool csatEnabled,
        int csatWindowDays,
        int maxTempAccessHours,
        string updatedByUserId)
    {
        InAppNotificationsEnabled = inAppEnabled;
        EmailNotificationsEnabled = emailEnabled;
        SuppressEmailWhenViewing = suppressEmailWhenViewing;
        CsatEnabled = csatEnabled;
        CsatWindowDays = Math.Clamp(csatWindowDays, 1, 90);
        MaxTempAccessHours = Math.Clamp(maxTempAccessHours, 1, 24);
        Touch(updatedByUserId);
    }

    private void Touch(string updatedByUserId)
    {
        UpdatedAtUtc = DateTime.UtcNow;
        UpdatedByUserId = updatedByUserId;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}
