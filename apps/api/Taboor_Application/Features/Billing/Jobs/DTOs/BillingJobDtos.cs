using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Jobs.DTOs;

public sealed record BillingScheduledJobDto(
    Guid Id,
    BillingJobType JobType,
    Guid? TargetEntityId,
    Guid? TenantId,
    BillingEnvironment Environment,
    BillingJobStatus Status,
    string IdempotencyKey,
    DateTime ScheduledForUtc,
    int AttemptCount,
    int MaxAttempts,
    DateTime? NextRetryAtUtc,
    string? LastErrorSafe,
    DateTime? CompletedAtUtc,
    DateTime CreatedAtUtc);

public sealed record BillingJobsSummaryDto(
    int ScheduledCount,
    int PendingCount,
    int RunningCount,
    int CompletedCount,
    int FailedCount);
