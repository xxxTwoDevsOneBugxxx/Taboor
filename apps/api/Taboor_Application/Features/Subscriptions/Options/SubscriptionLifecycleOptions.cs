namespace Taboor_Application.Features.Subscriptions.Options;

public sealed class SubscriptionLifecycleOptions
{
    public const string SectionName = "SubscriptionLifecycle";

    public int StartupDelaySeconds { get; set; } = 15;

    public int IntervalMinutes { get; set; } = 5;

    public int BatchSize { get; set; } = 100;

    public int MaxBatchesPerRun { get; set; } = 50;
}
