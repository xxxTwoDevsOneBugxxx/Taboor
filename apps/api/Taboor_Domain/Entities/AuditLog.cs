namespace Taboor_Domain.Entities;

/// <summary>
/// Immutable, platform-wide audit log entry.
/// Preserves historical records even if actor or target users are later deleted.
/// </summary>
public class AuditLog
{
    public Guid Id { get; private set; }

    public string? ActorUserId { get; private set; }

    public string? ActorEmailSnapshot { get; private set; }

    public string? ActorNameSnapshot { get; private set; }

    public string Action { get; private set; } = null!;

    public string EntityType { get; private set; } = null!;

    public string EntityId { get; private set; } = null!;

    public string? TargetUserId { get; private set; }

    public string? PreviousValuesJson { get; private set; }

    public string? NewValuesJson { get; private set; }

    public string? MetadataJson { get; private set; }

    public string? IpAddress { get; private set; }

    public string? CorrelationId { get; private set; }

    public string Outcome { get; private set; } = "Success";

    public DateTime CreatedAt { get; private set; }

    private AuditLog() { }

    public static AuditLog Create(
        string? actorUserId,
        string? actorEmailSnapshot,
        string? actorNameSnapshot,
        string action,
        string entityType,
        string entityId,
        string? targetUserId,
        string? previousValuesJson,
        string? newValuesJson,
        string? metadataJson,
        string? ipAddress,
        string? correlationId,
        string outcome = "Success")
    {
        return new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorUserId,
            ActorEmailSnapshot = actorEmailSnapshot,
            ActorNameSnapshot = actorNameSnapshot,
            Action = action.Trim(),
            EntityType = entityType.Trim(),
            EntityId = entityId.Trim(),
            TargetUserId = targetUserId,
            PreviousValuesJson = previousValuesJson,
            NewValuesJson = newValuesJson,
            MetadataJson = metadataJson,
            IpAddress = ipAddress,
            CorrelationId = correlationId,
            Outcome = outcome.Trim(),
            CreatedAt = DateTime.UtcNow
        };
    }
}
