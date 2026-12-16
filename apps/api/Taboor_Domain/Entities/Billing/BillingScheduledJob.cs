namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Database-backed durable billing job record compatible with MonsterASP/IIS idle app-pool recycles.
/// </summary>
public class BillingScheduledJob
{
    public Guid Id { get; private set; }
    public BillingJobType JobType { get; private set; }
    public Guid? TargetEntityId { get; private set; }
    public Guid? TenantId { get; private set; }
    public BillingEnvironment Environment { get; private set; }
    public BillingJobStatus Status { get; private set; }
    public string IdempotencyKey { get; private set; } = null!;
    public DateTime ScheduledForUtc { get; private set; }
    public int AttemptCount { get; private set; }
    public int MaxAttempts { get; private set; }
    public DateTime? NextRetryAtUtc { get; private set; }
    public string? LockedByInstance { get; private set; }
    public DateTime? LockedAtUtc { get; private set; }
    public string? LastErrorSafe { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    private BillingScheduledJob() { }

    public static BillingScheduledJob Schedule(
        BillingJobType jobType,
        BillingEnvironment environment,
        string idempotencyKey,
        DateTime scheduledForUtc,
        Guid? targetEntityId = null,
        Guid? tenantId = null,
        int maxAttempts = 3)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ArgumentException("IdempotencyKey is required.", nameof(idempotencyKey));

        return new BillingScheduledJob
        {
            Id = Guid.NewGuid(),
            JobType = jobType,
            Environment = environment,
            IdempotencyKey = idempotencyKey.Trim(),
            ScheduledForUtc = scheduledForUtc,
            TargetEntityId = targetEntityId,
            TenantId = tenantId,
            Status = BillingJobStatus.Scheduled,
            AttemptCount = 0,
            MaxAttempts = Math.Clamp(maxAttempts, 1, 20),
            CreatedAtUtc = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void MarkRunning(string instanceId)
    {
        Status = BillingJobStatus.Running;
        AttemptCount++;
        LockedByInstance = string.IsNullOrWhiteSpace(instanceId) ? Environment.ToString() : instanceId.Trim();
        LockedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkCompleted()
    {
        Status = BillingJobStatus.Completed;
        LockedByInstance = null;
        LockedAtUtc = null;
        LastErrorSafe = null;
        CompletedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkFailed(string errorSafe, DateTime? nextRetryAtUtc = null)
    {
        Status = BillingJobStatus.Failed;
        LockedByInstance = null;
        LockedAtUtc = null;
        LastErrorSafe = TrimMax(string.IsNullOrWhiteSpace(errorSafe) ? "Job execution failed." : errorSafe, 500);
        NextRetryAtUtc = nextRetryAtUtc;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void RequeueForRetry(DateTime? scheduledForUtc = null)
    {
        Status = BillingJobStatus.Pending;
        ScheduledForUtc = scheduledForUtc ?? DateTime.UtcNow;
        NextRetryAtUtc = null;
        LockedByInstance = null;
        LockedAtUtc = null;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    private static string? TrimMax(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
