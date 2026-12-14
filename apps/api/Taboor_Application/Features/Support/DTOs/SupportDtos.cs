using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Support.DTOs;

public sealed record SupportSummaryDto(
    int TotalTickets,
    int OpenTickets,
    int UnassignedTickets,
    int SlaBreachedTickets,
    int ResolvedTickets,
    int MyTickets,
    int UnreadTickets);

public sealed record SupportTicketListItemDto(
    Guid Id,
    string TicketNumber,
    string Subject,
    TicketSource Source,
    TicketPriority Priority,
    TicketStatus Status,
    Guid CategoryId,
    string CategoryNameEn,
    string CategoryNameAr,
    string OwnerUserId,
    string OwnerName,
    string OwnerEmail,
    string? AssignedAgentId,
    string? AssignedAgentName,
    Guid? AssignedTeamId,
    string? AssignedTeamNameEn,
    string? AssignedTeamNameAr,
    Guid? TenantId,
    string? TenantName,
    string? LastMessagePreview,
    bool LastMessageIsInternal,
    int UnreadCount,
    bool FirstResponseBreached,
    bool ResolutionBreached,
    DateTime? FirstResponseDueAtUtc,
    DateTime? ResolutionDueAtUtc,
    bool IsArchived,
    DateTime CreatedAtUtc,
    DateTime LastActivityAtUtc);

public sealed record SupportAttachmentDto(
    Guid Id,
    string OriginalFileName,
    string ContentType,
    AttachmentType AttachmentType,
    long SizeBytes,
    bool IsRedacted,
    bool IsExpired,
    DateTime CreatedAtUtc);

public sealed record SupportMessageDto(
    Guid Id,
    Guid TicketId,
    string SenderUserId,
    string SenderName,
    string? SenderEmail,
    bool IsStaffSender,
    TicketMessageType MessageType,
    string Body,
    Guid? ReplyToMessageId,
    bool IsRedacted,
    DateTime CreatedAtUtc,
    IReadOnlyList<SupportAttachmentDto> Attachments);

public sealed record SupportTicketLinkDto(
    Guid Id,
    TicketLinkEntityType EntityType,
    string EntityId,
    string DisplayLabel,
    bool CanNavigate,
    string? Route);

public sealed record SupportRelatedTicketDto(
    Guid Id,
    Guid RelatedTicketId,
    string TicketNumber,
    string Subject,
    TicketStatus Status,
    string RelationType);

public sealed record SupportTempAccessDto(
    Guid Id,
    Guid TicketId,
    string RequestingAgentId,
    string RequestingAgentName,
    Guid TenantId,
    string? TenantName,
    string RequestedScopes,
    string Reason,
    int DurationMinutes,
    TemporaryAccessStatus Status,
    DateTime RequestedAtUtc,
    DateTime? ReviewedAtUtc,
    DateTime? ExpiresAtUtc,
    DateTime? RevokedAtUtc,
    string? ReviewNote);

public sealed record SupportCsatDto(
    Guid Id,
    int Rating,
    string? Comment,
    DateTime SubmittedAtUtc);

public sealed record SupportTimelineItemDto(
    Guid Id,
    string EventKey,
    string Summary,
    string ActorName,
    DateTime OccurredAtUtc,
    bool IsInternalOnly);

public sealed record SupportTicketDetailDto(
    Guid Id,
    string TicketNumber,
    string Subject,
    string Description,
    TicketSource Source,
    TicketPriority Priority,
    TicketStatus Status,
    Guid CategoryId,
    string CategoryNameEn,
    string CategoryNameAr,
    string OwnerUserId,
    string OwnerName,
    string OwnerEmail,
    string? OwnerPhone,
    string CreatedByUserId,
    string CreatedByName,
    string? AssignedAgentId,
    string? AssignedAgentName,
    Guid? AssignedTeamId,
    string? AssignedTeamNameEn,
    string? AssignedTeamNameAr,
    Guid? TenantId,
    string? TenantName,
    Guid? BranchId,
    string? BranchName,
    Guid? MergedIntoTicketId,
    bool IsArchived,
    DateTime CreatedAtUtc,
    DateTime LastActivityAtUtc,
    DateTime? FirstResponseAtUtc,
    DateTime? ResolvedAtUtc,
    DateTime? ClosedAtUtc,
    DateTime? AutoCloseAtUtc,
    DateTime? ReopenedAtUtc,
    int ReopenCount,
    DateTime? FirstResponseDueAtUtc,
    DateTime? ResolutionDueAtUtc,
    DateTime? ResolutionPausedAtUtc,
    bool FirstResponseBreached,
    bool ResolutionBreached,
    string ConcurrencyStamp,
    IReadOnlyList<SupportTicketLinkDto> Links,
    IReadOnlyList<SupportRelatedTicketDto> RelatedTickets,
    IReadOnlyList<SupportTempAccessDto> TemporaryAccessRequests,
    SupportCsatDto? Csat,
    IReadOnlyList<SupportTimelineItemDto> Timeline);

public sealed record SupportCategoryDto(
    Guid Id,
    string Code,
    string NameEn,
    string NameAr,
    string? DescriptionEn,
    string? DescriptionAr,
    int DisplayOrder,
    bool IsActive,
    bool AllowMobileApp,
    bool AllowBusinessDashboard,
    bool AllowPlatformAdmin);

public sealed record SupportTeamMemberDto(
    string AgentUserId,
    string FullName,
    string Email,
    bool IsTeamLead);

public sealed record SupportTeamDto(
    Guid Id,
    string Code,
    string NameEn,
    string NameAr,
    string? DescriptionEn,
    string? DescriptionAr,
    bool IsActive,
    string? WorkingHoursJson,
    Guid? EscalationTargetTeamId,
    IReadOnlyList<SupportTeamMemberDto> Members,
    IReadOnlyList<Guid> CategoryIds,
    int ActiveTicketCount = 0);

public sealed record SupportAgentDto(
    string UserId,
    string FullName,
    string Email,
    bool IsEligible,
    int MaxActiveTickets,
    int ActiveTicketCount,
    SupportPresenceStatus PresenceStatus,
    string? WorkingHoursJson,
    IReadOnlyList<Guid> TeamIds,
    IReadOnlyList<Guid> CategoryIds);

public sealed record SupportCannedResponseDto(
    Guid Id,
    string? OwnerUserId,
    bool IsShared,
    Guid? CategoryId,
    string TitleEn,
    string TitleAr,
    string BodyEn,
    string BodyAr,
    bool IsActive);

public sealed record SupportSavedViewDto(
    Guid Id,
    string Name,
    string FiltersJson,
    SupportPreferredView PreferredView,
    bool IsDefault);

public sealed record SupportSettingsDto(
    int AutoCloseResolvedHours,
    int ArchiveAfterClosedDays,
    int AttachmentRetentionDays,
    bool AutoAssignmentEnabled,
    string TimezoneId,
    string WorkingHoursJson,
    string HolidaysJson,
    string SlaTargetsJson,
    int SlaWarningThresholdPercent,
    bool AutoEscalationEnabled,
    int MaxImageMb,
    int MaxDocumentMb,
    int MaxVideoMb,
    int MaxAudioMb,
    int MaxAttachmentsPerMessage,
    int MaxNewTicketsPerDay,
    int MaxSimultaneousActiveTickets,
    int MaxMessagesPerMinute,
    int MaxMessageLength,
    int MaxSubjectLength,
    bool CsatEnabled,
    int CsatWindowDays,
    int MaxTempAccessHours,
    bool InAppNotificationsEnabled,
    bool EmailNotificationsEnabled,
    bool SuppressEmailWhenViewing,
    string ConcurrencyStamp);

public sealed record SupportUserLookupDto(
    string Id,
    string FullName,
    string Email,
    string? PhoneNumber);

public sealed record SupportAgentPreferenceDto(
    SupportPreferredView PreferredView,
    bool DetailsPanelCollapsed);
