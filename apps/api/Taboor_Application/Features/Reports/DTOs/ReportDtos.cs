namespace Taboor_Application.Features.Reports.DTOs;

public sealed record ReportKpiCardDto(
    string Key,
    string Label,
    decimal? NumericValue,
    string? DisplayValue,
    string ValueType, // "number" | "currency" | "percent" | "text" | "unavailable"
    decimal? PreviousNumericValue = null,
    decimal? ChangePercent = null,
    bool IsPeriodMetric = false,
    string? Note = null);

public sealed record ReportChartPointDto(
    string Key,
    string Label,
    decimal Value,
    decimal? SecondaryValue = null,
    string? FilterKey = null,
    string? FilterValue = null);

public sealed record ReportChartSeriesDto(
    string Key,
    string Title,
    string ChartType, // "line" | "bar" | "donut"
    IReadOnlyList<ReportChartPointDto> Points,
    string? PrimarySeriesLabel = null,
    string? SecondarySeriesLabel = null,
    string? Note = null);

public sealed record ReportLandingSecondaryMetricDto(
    string Label,
    string Value,
    decimal? NumericValue = null,
    string ValueType = "number");

public sealed record ReportLandingSegmentDto(
    string Label,
    decimal Value,
    string Tone = "primary"); // "primary" | "success" | "warning" | "danger" | "muted"

public sealed record ReportLandingCardDto(
    string Key,
    string Route,
    string Title,
    string Description,
    string HeadlineLabel,
    string HeadlineValue,
    string? SecondaryLabel,
    string? SecondaryValue,
    decimal? TrendPercent,
    IReadOnlyList<decimal> Sparkline,
    string ChartType = "area",
    IReadOnlyList<ReportLandingSecondaryMetricDto>? SecondaryMetrics = null,
    bool CanCompare = false,
    decimal? HeadlineNumericValue = null,
    string HeadlineValueType = "number",
    IReadOnlyList<ReportLandingSegmentDto>? Segments = null);

public sealed record ReportsLandingDto(
    IReadOnlyList<ReportLandingCardDto> Cards,
    DateTime GeneratedAtUtc);

public sealed record ReportPeriodMetadataDto(
    string Preset,
    DateOnly? StartDateCairo,
    DateOnly EndDateCairo,
    bool CanCompare,
    bool CompareEnabled,
    string Granularity,
    string TimeZoneId,
    DateTime? InstrumentationStartedAtUtc = null,
    bool? HasFullPeriodCoverage = null);

public sealed record TenantsReportDto(
    ReportPeriodMetadataDto Period,
    IReadOnlyList<ReportKpiCardDto> Kpis,
    IReadOnlyList<ReportChartSeriesDto> Charts);

public sealed record TenantReportRowDto(
    Guid Id,
    string Name,
    string? LogoUrl,
    string Category,
    string CategoryLabel,
    string Status,
    string StatusLabel,
    string? PlanName,
    int? BranchesCount,
    int? MembersCount,
    DateTime CreatedAt);

public sealed record SubscriptionsReportDto(
    ReportPeriodMetadataDto Period,
    IReadOnlyList<ReportKpiCardDto> Kpis,
    IReadOnlyList<ReportChartSeriesDto> Charts);

public sealed record SubscriptionReportRowDto(
    Guid Id,
    Guid TenantId,
    string TenantName,
    string PlanName,
    string BillingCycle,
    string BillingCycleLabel,
    string Status,
    string StatusLabel,
    bool CancelAtPeriodEnd,
    decimal AgreedPrice,
    string Currency,
    DateTime StartDate,
    DateTime EndDate,
    string? CancellationReason);

public sealed record PlansReportDto(
    ReportPeriodMetadataDto Period,
    IReadOnlyList<ReportKpiCardDto> Kpis,
    IReadOnlyList<ReportChartSeriesDto> Charts);

public sealed record PlanQuotaUtilizationItemDto(
    string LimitKey,
    string LimitLabel,
    int? Used,
    int? Limit,
    decimal? UtilizationPercent,
    string State); // "Normal" | "Approaching" | "Exceeded" | "Unlimited" | "Unavailable"

public sealed record TenantQuotaUtilizationRowDto(
    Guid TenantId,
    string TenantName,
    string PlanName,
    string SubscriptionStatus,
    IReadOnlyList<PlanQuotaUtilizationItemDto> Limits,
    int ApproachingCount,
    int ExceededCount);

public sealed record UsersReportDto(
    ReportPeriodMetadataDto Period,
    IReadOnlyList<ReportKpiCardDto> Kpis,
    IReadOnlyList<ReportChartSeriesDto> Charts,
    IReadOnlyList<ReportKpiCardDto> EngagementKpis);

public sealed record UserReportRowDto(
    string Id,
    string FullName,
    string? Email,
    string? PhoneNumber,
    string AccountStatus,
    string AccountStatusLabel,
    IReadOnlyList<string> Roles,
    int TenantsCount,
    DateTime CreatedAt,
    DateTime? LastLoginAt);

public sealed record FeaturesReportDto(
    ReportPeriodMetadataDto Period,
    IReadOnlyList<ReportKpiCardDto> Kpis,
    IReadOnlyList<ReportChartSeriesDto> Charts);

public sealed record FeatureReportRowDto(
    string FeatureKey,
    string FeatureName,
    string Category,
    string CategoryLabel,
    string LifecycleStatus,
    string LifecycleLabel,
    string GlobalStatusLabel,
    int EntitledCompaniesCount,
    int PermittedCompaniesCount,
    int UsingCompaniesCount,
    decimal? EntitledPercent,
    int TenantOverridesCount,
    int BranchOverridesCount);

public sealed record CommercialReportDto(
    ReportPeriodMetadataDto Period,
    IReadOnlyList<ReportKpiCardDto> Kpis,
    IReadOnlyList<ReportChartSeriesDto> Charts);

public sealed record CommercialReportRowDto(
    Guid SubscriptionId,
    Guid TenantId,
    string TenantName,
    string PlanName,
    string BillingCycle,
    string BillingCycleLabel,
    string Status,
    string StatusLabel,
    bool CancelAtPeriodEnd,
    decimal AgreedPrice,
    decimal MonthlyEquivalentEgp,
    decimal AnnualizedValueEgp,
    string Currency,
    DateTime StartDate,
    DateTime EndDate);
