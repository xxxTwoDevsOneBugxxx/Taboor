namespace Taboor_Application.ServiceInterfaces;

public record AuditLogEntry(
    string Action,
    string EntityType,
    string EntityId,
    string? TargetUserId = null,
    IReadOnlyDictionary<string, object?>? PreviousValues = null,
    IReadOnlyDictionary<string, object?>? NewValues = null,
    IReadOnlyDictionary<string, object?>? Metadata = null,
    string Outcome = "Success",
    string? ActorUserIdOverride = null
);

/// <summary>
/// Platform-wide audit logging service with explicit redaction of sensitive fields.
/// </summary>
public interface IAuditLogService
{
    Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default);
}
