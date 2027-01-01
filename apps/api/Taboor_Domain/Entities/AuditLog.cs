namespace Taboor_Domain.Entities;

/// <summary>
/// Immutable, centralized history and audit log entry.
/// Preserves actor and resource snapshots even if original records are later deleted.
/// </summary>
public class AuditLog
{
    public Guid Id { get; private set; }

    public string? ActorUserId { get; private set; }

    public string? ActorEmailSnapshot { get; private set; }

    public string? ActorNameSnapshot { get; private set; }

    public string Action { get; private set; } = null!;

    public string EventKey { get; private set; } = null!;

    public string ActionKey { get; private set; } = null!;

    public string ModuleKey { get; private set; } = null!;

    public string EntityType { get; private set; } = null!;

    public string EntityId { get; private set; } = null!;

    public string? ResourceNameSnapshot { get; private set; }

    public string? TargetUserId { get; private set; }

    public HistoryScope Scope { get; private set; } = HistoryScope.Platform;

    public Guid? TenantId { get; private set; }

    public Guid? BranchId { get; private set; }

    public string? PreviousValuesJson { get; private set; }

    public string? NewValuesJson { get; private set; }

    public string? MetadataJson { get; private set; }

    public string? IpAddress { get; private set; }

    public string? UserAgent { get; private set; }

    public string? CorrelationId { get; private set; }

    public string? Reason { get; private set; }

    public string Outcome { get; private set; } = "Success";

    public DateTime CreatedAt { get; private set; }

    public DateTime? RetentionExpiresAt { get; private set; }

    public int RetentionPolicyVersion { get; private set; } = 1;

    public string? InteractionId { get; private set; }

    private AuditLog() { }

    public static AuditLog Create(
        string? actorUserId,
        string? actorEmailSnapshot,
        string? actorNameSnapshot,
        string action,
        string entityType,
        string entityId,
        string? targetUserId = null,
        string? previousValuesJson = null,
        string? newValuesJson = null,
        string? metadataJson = null,
        string? ipAddress = null,
        string? correlationId = null,
        string outcome = "Success",
        string? eventKey = null,
        string? actionKey = null,
        string? moduleKey = null,
        string? resourceNameSnapshot = null,
        HistoryScope scope = HistoryScope.Platform,
        Guid? tenantId = null,
        Guid? branchId = null,
        string? userAgent = null,
        string? reason = null,
        DateTime? retentionExpiresAt = null,
        int retentionPolicyVersion = 1,
        string? interactionId = null)
    {
        var trimmedAction = action.Trim();

        return new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorUserId,
            ActorEmailSnapshot = actorEmailSnapshot,
            ActorNameSnapshot = actorNameSnapshot,
            Action = trimmedAction,
            EventKey = string.IsNullOrWhiteSpace(eventKey) ? trimmedAction.ToLowerInvariant() : eventKey.Trim(),
            ActionKey = string.IsNullOrWhiteSpace(actionKey) ? "other" : actionKey.Trim().ToLowerInvariant(),
            ModuleKey = string.IsNullOrWhiteSpace(moduleKey) ? "system" : moduleKey.Trim().ToLowerInvariant(),
            EntityType = entityType.Trim(),
            EntityId = entityId.Trim(),
            ResourceNameSnapshot = string.IsNullOrWhiteSpace(resourceNameSnapshot) ? null : resourceNameSnapshot.Trim(),
            TargetUserId = targetUserId,
            Scope = scope,
            TenantId = tenantId,
            BranchId = branchId,
            PreviousValuesJson = previousValuesJson,
            NewValuesJson = newValuesJson,
            MetadataJson = metadataJson,
            IpAddress = ipAddress,
            UserAgent = string.IsNullOrWhiteSpace(userAgent) ? null : userAgent.Trim(),
            CorrelationId = correlationId,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            Outcome = outcome.Trim(),
            CreatedAt = DateTime.UtcNow,
            RetentionExpiresAt = retentionExpiresAt,
            RetentionPolicyVersion = retentionPolicyVersion,
            InteractionId = string.IsNullOrWhiteSpace(interactionId) ? null : interactionId.Trim()
        };
    }
}
