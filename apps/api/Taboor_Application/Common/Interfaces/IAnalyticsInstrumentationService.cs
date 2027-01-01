namespace Taboor_Application.Common.Interfaces;

/// <summary>
/// Lightweight, privacy-conscious instrumentation for user engagement (DAU/WAU/MAU)
/// and feature adoption (deduplicated daily per tenant).
/// Independent of administrative History audit logs.
/// </summary>
public interface IAnalyticsInstrumentationService
{
    Task RecordUserActivityAsync(string userId, CancellationToken ct = default);

    Task RecordFeatureUsageAsync(
        string featureKey,
        Guid tenantId,
        Guid? branchId = null,
        CancellationToken ct = default);
}
