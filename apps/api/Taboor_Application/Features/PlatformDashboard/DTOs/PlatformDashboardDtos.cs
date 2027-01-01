namespace Taboor_Application.Features.PlatformDashboard.DTOs;

public static class DashboardWidgetStates
{
    public const string Available = "Available";
    public const string Empty = "Empty";
    public const string Unavailable = "Unavailable";
    public const string Stale = "Stale";
    public const string Error = "Error";
}

public static class DashboardReasonCodes
{
    public const string LiveModeDisabled = "LIVE_MODE_DISABLED";
    public const string AuditPersistenceFailed = "AUDIT_PERSISTENCE_FAILED";
    public const string SourceError = "SOURCE_ERROR";
    public const string UnsupportedCurrency = "UNSUPPORTED_CURRENCY";
    public const string Forbidden = "FORBIDDEN";
}

public sealed record DashboardWidgetEnvelope<T>(
    string State,
    T? Data,
    string? ReasonCode = null,
    DateTime? DataAsOfUtc = null);

public sealed record CurrencyMetricValueDto(
    string Currency,
    decimal Amount);

public sealed record PlatformDashboardDateRangeDto(
    string Preset,
    DateOnly StartDate,
    DateOnly EndDate,
    DateTime FromUtc,
    DateTime ToUtc,
    string TimeZoneId);

public sealed record PlatformDashboardSummaryDto(
    DateTime GeneratedAtUtc,
    string Period,
    string Environment,
    string Currency,
    bool IsTestPreview,
    PlatformDashboardDateRangeDto DateRange,
    DashboardWidgetEnvelope<int?>? ActiveTenants,
    DashboardWidgetEnvelope<int?>? ActivePaidSubscriptions,
    DashboardWidgetEnvelope<int?>? ActiveTrials,
    DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>? MonthlyRecurringContractedValue,
    DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>? NetCollections,
    DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>? OutstandingBalance);

public sealed record DashboardActionItemDto(
    string Id,
    string Priority,
    string Category,
    int Count,
    string LabelKey,
    string TargetRoute,
    IReadOnlyDictionary<string, string>? FilterParams = null);

public sealed record PlatformDashboardActionsDto(
    DateTime GeneratedAtUtc,
    string Environment,
    string Currency,
    bool IsTestPreview,
    DashboardWidgetEnvelope<IReadOnlyList<DashboardActionItemDto>>? AssignedToMe,
    DashboardWidgetEnvelope<IReadOnlyList<DashboardActionItemDto>>? PlatformWide);

public sealed record DashboardTrendPointDto(
    string Key,
    string Label,
    decimal Value);

public sealed record DashboardTrendSeriesDto(
    string Key,
    string Title,
    string ChartType,
    IReadOnlyList<DashboardTrendPointDto> Points,
    string? Unit = null,
    string? Currency = null);

public sealed record PlatformDashboardTrendsDto(
    DateTime GeneratedAtUtc,
    string Period,
    string Environment,
    string Currency,
    bool IsTestPreview,
    PlatformDashboardDateRangeDto DateRange,
    DashboardWidgetEnvelope<DashboardTrendSeriesDto>? TenantGrowth,
    DashboardWidgetEnvelope<DashboardTrendSeriesDto>? CollectionsTrend,
    DashboardWidgetEnvelope<DashboardTrendSeriesDto>? SubscriptionDistribution);

public sealed record DashboardActivityItemDto(
    Guid Id,
    string EventKey,
    string ActionKey,
    string ModuleKey,
    string Title,
    string? ActorName,
    string? ResourceName,
    string Outcome,
    DateTime CreatedAtUtc,
    string EnvironmentScope = "Global");

public sealed record PlatformDashboardActivityDto(
    DateTime GeneratedAtUtc,
    string Environment,
    DashboardWidgetEnvelope<IReadOnlyList<DashboardActivityItemDto>> Items);

public sealed record DashboardHealthComponentDto(
    string Key,
    string Name,
    string Status,
    string Summary,
    double? LatencyMs,
    DateTime CheckedAtUtc);

public sealed record PlatformDashboardHealthDto(
    DateTime GeneratedAtUtc,
    bool HasWarnings,
    string OverallState,
    DashboardWidgetEnvelope<IReadOnlyList<DashboardHealthComponentDto>> Components);
