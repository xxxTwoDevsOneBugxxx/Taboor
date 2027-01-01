using Taboor_Domain.Entities;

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
    string? ActorUserIdOverride = null,
    string? EventKey = null,
    string? ActionKey = null,
    string? ModuleKey = null,
    string? ResourceNameSnapshot = null,
    HistoryScope? Scope = null,
    Guid? TenantId = null,
    Guid? BranchId = null,
    string? Reason = null,
    string? InteractionId = null
);

public interface IAuditLogService
{
    Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default);

    Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default);
}
