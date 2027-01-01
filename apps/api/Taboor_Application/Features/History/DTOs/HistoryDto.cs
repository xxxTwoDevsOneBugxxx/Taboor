namespace Taboor_Application.Features.History.DTOs;

public sealed record HistorySummaryDto(
    long TotalRecords,
    long TodayActivity,
    long DataChanges,
    long ViewActivity
);

public sealed record HistoryChangeItemDto(
    string FieldKey,
    string FieldLabel,
    string? PreviousValue,
    string? NewValue,
    string ValueType,
    bool IsSensitive
);

public sealed record HistoryItemDto(
    Guid Id,
    DateTime CreatedAt,
    string? ActorUserId,
    string ActorDisplayName,
    string? ActorEmail,
    string EventKey,
    string ActionKey,
    string ModuleKey,
    string ActionLabel,
    string EventTitle,
    string ModuleLabel,
    string EntityType,
    string EntityId,
    string? ResourceName,
    string? TargetUserId,
    Guid? TenantId,
    string Scope,
    string Outcome,
    string OutcomeLabel,
    bool CanNavigateToResource,
    string? ResourceRoute,
    bool HasChanges,
    int ChangeCount
);

public sealed record HistoryDetailDto(
    Guid Id,
    DateTime CreatedAt,
    string? ActorUserId,
    string ActorDisplayName,
    string? ActorEmail,
    string EventKey,
    string ActionKey,
    string ModuleKey,
    string ActionLabel,
    string EventTitle,
    string ModuleLabel,
    string EntityType,
    string EntityId,
    string? ResourceName,
    string? TargetUserId,
    Guid? TenantId,
    Guid? BranchId,
    string Scope,
    string ScopeLabel,
    string Outcome,
    string OutcomeLabel,
    string? Reason,
    bool CanNavigateToResource,
    string? ResourceRoute,
    bool CanViewSensitiveData,
    string? IpAddress,
    string? UserAgent,
    string? CorrelationId,
    DateTime? RetentionExpiresAt,
    int RetentionPolicyVersion,
    IReadOnlyList<HistoryChangeItemDto> Changes,
    IReadOnlyDictionary<string, string?>? Metadata
);

public sealed record HistoryPagedResponseDto(
    IReadOnlyList<HistoryItemDto> Items,
    int TotalCount,
    int PageNumber,
    int PageSize,
    int TotalPages
);

public sealed record HistoryFilterOptionDto(
    string Key,
    string Label
);

public sealed record HistoryFiltersDto(
    IReadOnlyList<HistoryFilterOptionDto> Modules,
    IReadOnlyList<HistoryFilterOptionDto> Actions
);

public sealed record HistoryActorOptionDto(
    string ActorUserId,
    string DisplayName,
    string? Email
);

public sealed record RecordHistoryViewRequest(
    string ModuleKey,
    string EntityType,
    string EntityId,
    string? ResourceName = null,
    string? InteractionId = null,
    string? TargetUserId = null,
    Guid? TenantId = null
);
