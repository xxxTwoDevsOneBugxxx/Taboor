namespace Taboor_Application.Features.History.Options;

/// <summary>
/// Configurable retention and cleanup settings for history and audit logs.
/// </summary>
public sealed class HistoryRetentionOptions
{
    public const string SectionName = "HistoryRetention";

    /// <summary>
    /// Retention period in days for intentional view events. Set to null to retain indefinitely.
    /// Default: 90 days.
    /// </summary>
    public int? ViewRetentionDays { get; set; } = 90;

    /// <summary>
    /// Retention period in days for mutation/security/lifecycle events. Set to null to retain indefinitely.
    /// Default: null (indefinite).
    /// </summary>
    public int? MutationRetentionDays { get; set; } = null;

    /// <summary>
    /// Monotonic policy version stamped onto newly written records.
    /// </summary>
    public int PolicyVersion { get; set; } = 1;

    /// <summary>
    /// Delay before initial startup catch-up cleanup runs.
    /// </summary>
    public int StartupDelaySeconds { get; set; } = 15;

    /// <summary>
    /// Interval between scheduled cleanup cycles.
    /// </summary>
    public int CleanupIntervalMinutes { get; set; } = 60;

    /// <summary>
    /// Maximum rows deleted per batch to avoid long table locks.
    /// </summary>
    public int BatchSize { get; set; } = 1000;

    /// <summary>
    /// Maximum batches executed in a single scheduled run.
    /// </summary>
    public int MaxBatchesPerRun { get; set; } = 20;

    public DateTime? ComputeRetentionExpiresAt(bool isViewEvent, DateTime createdAtUtc)
    {
        var days = isViewEvent ? ViewRetentionDays : MutationRetentionDays;
        return days is > 0 ? createdAtUtc.AddDays(days.Value) : null;
    }
}
