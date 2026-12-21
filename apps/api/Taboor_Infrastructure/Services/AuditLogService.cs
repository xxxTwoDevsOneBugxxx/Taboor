using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Options;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;

namespace Taboor_Infrastructure.Services;

public class AuditLogService(
    ApplicationDbContext dbContext,
    ICurrentUserService currentUserService,
    IHistoryEventRegistry? eventRegistry = null,
    IOptions<HistoryRetentionOptions>? retentionOptions = null) : IAuditLogService
{
    private static readonly HashSet<string> RedactedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "password",
        "newpassword",
        "confirmpassword",
        "passwordhash",
        "token",
        "rawtoken",
        "tokenhash",
        "refreshtoken",
        "accesstoken",
        "jwt",
        "securitystamp",
        "secret",
        "secretkey",
        "hmacsecret",
        "webhooksecret",
        "apikey",
        "privatekey",
        "connectionstring",
        "authorization",
        "cookie",
        "set-cookie",
        "smtp",
        "salt",
        "hash",
        "code",
        "otp",
        "pin"
    };

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IHistoryEventRegistry _registry = eventRegistry ?? HistoryEventRegistry.Default;
    private readonly HistoryRetentionOptions _retention = retentionOptions?.Value ?? new HistoryRetentionOptions();

    public async Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default)
    {
        var log = await BuildAuditLogAsync(entry, ct);
        dbContext.AuditLogs.Add(log);

        if (saveChanges)
        {
            await dbContext.SaveChangesAsync(ct);
        }
    }

    public async Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default)
    {
        var interactionId = string.IsNullOrWhiteSpace(entry.InteractionId)
            ? null
            : entry.InteractionId.Trim();
        var actorId = entry.ActorUserIdOverride ?? currentUserService.UserId;

        if (interactionId is not null)
        {
            var exists = await dbContext.AuditLogs
                .AsNoTracking()
                .AnyAsync(a =>
                    a.ActorUserId == actorId
                    && a.InteractionId == interactionId
                    && a.ActionKey == HistoryActionKeys.View, ct);

            if (exists)
            {
                return false;
            }
        }

        var log = await BuildAuditLogAsync(entry, ct);
        dbContext.AuditLogs.Add(log);

        try
        {
            await dbContext.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (interactionId is not null && IsUniqueConstraintViolation(ex))
        {
            dbContext.Entry(log).State = EntityState.Detached;
            return false;
        }
    }

    private async Task<AuditLog> BuildAuditLogAsync(AuditLogEntry entry, CancellationToken ct)
    {
        var actorId = entry.ActorUserIdOverride ?? currentUserService.UserId;
        string? actorEmail = null;
        string? actorName = null;

        if (!string.IsNullOrWhiteSpace(actorId))
        {
            var actor = await dbContext.ApplicationUsers
                .AsNoTracking()
                .Where(u => u.Id == actorId)
                .Select(u => new { u.Email, u.FullName })
                .FirstOrDefaultAsync(ct);

            actorEmail = actor?.Email;
            actorName = actor?.FullName;
        }

        var resourceNameSnapshot = entry.ResourceNameSnapshot;
        if (string.IsNullOrWhiteSpace(resourceNameSnapshot) && !string.IsNullOrWhiteSpace(entry.TargetUserId))
        {
            var targetUser = await dbContext.ApplicationUsers
                .AsNoTracking()
                .Where(u => u.Id == entry.TargetUserId)
                .Select(u => new { u.FullName, u.Email })
                .FirstOrDefaultAsync(ct);

            resourceNameSnapshot = targetUser?.FullName ?? targetUser?.Email;
        }

        var definition = _registry.Resolve(entry.EventKey, entry.Action);
        var resolvedEventKey = entry.EventKey ?? definition?.EventKey;
        var resolvedActionKey = entry.ActionKey
            ?? definition?.ActionKey
            ?? InferActionKey(entry.Action);
        var resolvedModuleKey = entry.ModuleKey
            ?? definition?.ModuleKey
            ?? InferModuleKey(entry.EntityType, entry.Action);
        var resolvedScope = entry.Scope
            ?? definition?.Scope
            ?? (entry.TenantId.HasValue ? HistoryScope.Tenant : HistoryScope.Unknown);

        var isViewEvent = definition?.IsViewEvent
            ?? string.Equals(resolvedActionKey, HistoryActionKeys.View, StringComparison.OrdinalIgnoreCase);

        var createdAtUtc = DateTime.UtcNow;
        var retentionExpiresAt = _retention.ComputeRetentionExpiresAt(isViewEvent, createdAtUtc);

        var entityType = string.IsNullOrWhiteSpace(entry.EntityType)
            ? definition?.DefaultEntityType ?? "Unknown"
            : entry.EntityType;

        return AuditLog.Create(
            actorUserId: actorId,
            actorEmailSnapshot: actorEmail,
            actorNameSnapshot: actorName,
            action: entry.Action,
            entityType: entityType,
            entityId: entry.EntityId,
            targetUserId: entry.TargetUserId,
            previousValuesJson: SerializeSafe(entry.PreviousValues),
            newValuesJson: SerializeSafe(entry.NewValues),
            metadataJson: SerializeSafe(entry.Metadata),
            ipAddress: currentUserService.IpAddress,
            correlationId: currentUserService.CorrelationId,
            outcome: entry.Outcome,
            eventKey: resolvedEventKey,
            actionKey: resolvedActionKey,
            moduleKey: resolvedModuleKey,
            resourceNameSnapshot: resourceNameSnapshot,
            scope: resolvedScope,
            tenantId: entry.TenantId,
            branchId: entry.BranchId,
            userAgent: currentUserService.UserAgent,
            reason: entry.Reason,
            retentionExpiresAt: retentionExpiresAt,
            retentionPolicyVersion: _retention.PolicyVersion,
            interactionId: entry.InteractionId);
    }

    private static string? InferActionKey(string action)
    {
        if (string.IsNullOrWhiteSpace(action)) return null;
        if (action.Contains("Created", StringComparison.OrdinalIgnoreCase)) return HistoryActionKeys.Create;
        if (action.Contains("Deleted", StringComparison.OrdinalIgnoreCase)) return HistoryActionKeys.Delete;
        if (action.Contains("Activated", StringComparison.OrdinalIgnoreCase)) return HistoryActionKeys.Activate;
        if (action.Contains("Deactivated", StringComparison.OrdinalIgnoreCase)) return HistoryActionKeys.Deactivate;
        if (action.Contains("Unblocked", StringComparison.OrdinalIgnoreCase)) return HistoryActionKeys.Unblock;
        if (action.Contains("Block", StringComparison.OrdinalIgnoreCase)) return HistoryActionKeys.Block;
        if (action.Contains("Restored", StringComparison.OrdinalIgnoreCase)) return HistoryActionKeys.Restore;
        if (action.Contains("Suspended", StringComparison.OrdinalIgnoreCase)) return HistoryActionKeys.Suspend;
        if (action.Contains("Renewed", StringComparison.OrdinalIgnoreCase)) return HistoryActionKeys.Renew;
        if (action.Contains("Cancelled", StringComparison.OrdinalIgnoreCase)) return HistoryActionKeys.Cancel;
        if (action.Contains("Viewed", StringComparison.OrdinalIgnoreCase)) return HistoryActionKeys.View;
        if (action.Contains("Updated", StringComparison.OrdinalIgnoreCase) || action.Contains("Changed", StringComparison.OrdinalIgnoreCase)) return HistoryActionKeys.Update;
        return null;
    }

    private static string? InferModuleKey(string entityType, string action)
    {
        if (action.StartsWith("Role.", StringComparison.OrdinalIgnoreCase) || string.Equals(entityType, "Role", StringComparison.OrdinalIgnoreCase))
            return HistoryModuleKeys.Roles;
        if (action.StartsWith("User.", StringComparison.OrdinalIgnoreCase) || string.Equals(entityType, "User", StringComparison.OrdinalIgnoreCase))
            return HistoryModuleKeys.Users;
        if (action.StartsWith("Plan.", StringComparison.OrdinalIgnoreCase) || string.Equals(entityType, "Plan", StringComparison.OrdinalIgnoreCase))
            return HistoryModuleKeys.Plans;
        if (action.StartsWith("Subscription.", StringComparison.OrdinalIgnoreCase) || string.Equals(entityType, "TenantSubscription", StringComparison.OrdinalIgnoreCase))
            return HistoryModuleKeys.Subscriptions;
        if (action.StartsWith("Tenant.", StringComparison.OrdinalIgnoreCase) || string.Equals(entityType, "Tenant", StringComparison.OrdinalIgnoreCase))
            return HistoryModuleKeys.Tenants;
        if (action.StartsWith("History.", StringComparison.OrdinalIgnoreCase) || string.Equals(entityType, "History", StringComparison.OrdinalIgnoreCase))
            return HistoryModuleKeys.History;
        return null;
    }

    private static string? SerializeSafe(IReadOnlyDictionary<string, object?>? values)
    {
        if (values == null || values.Count == 0)
        {
            return null;
        }

        var sanitized = SanitizeDictionary(values);
        return JsonSerializer.Serialize(sanitized, JsonOptions);
    }

    private static Dictionary<string, object?> SanitizeDictionary(IEnumerable<KeyValuePair<string, object?>> entries)
    {
        var sanitized = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in entries)
        {
            if (IsSensitiveKey(key))
            {
                sanitized[key] = "[REDACTED]";
                continue;
            }

            if (key.Contains("nationalid", StringComparison.OrdinalIgnoreCase) && value is string rawId)
            {
                sanitized[key] = MaskNationalId(rawId);
                continue;
            }

            sanitized[key] = SanitizeValue(value);
        }

        return sanitized;
    }

    private static object? SanitizeValue(object? value)
    {
        if (value is null)
            return null;

        if (value is IReadOnlyDictionary<string, object?> roDict)
            return SanitizeDictionary(roDict);

        if (value is System.Collections.IDictionary dict)
        {
            var converted = new List<KeyValuePair<string, object?>>();
            foreach (System.Collections.DictionaryEntry entry in dict)
            {
                converted.Add(new KeyValuePair<string, object?>(entry.Key?.ToString() ?? string.Empty, entry.Value));
            }
            return SanitizeDictionary(converted);
        }

        if (value is JsonElement el)
            return SanitizeJsonElement(el);

        if (value is not string && value is System.Collections.IEnumerable enumerable)
        {
            var list = new List<object?>();
            foreach (var item in enumerable)
            {
                list.Add(SanitizeValue(item));
            }
            return list;
        }

        return value;
    }

    private static object? SanitizeJsonElement(JsonElement el)
    {
        switch (el.ValueKind)
        {
            case JsonValueKind.Object:
                var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
                foreach (var prop in el.EnumerateObject())
                {
                    if (IsSensitiveKey(prop.Name))
                    {
                        dict[prop.Name] = "[REDACTED]";
                    }
                    else if (prop.Name.Contains("nationalid", StringComparison.OrdinalIgnoreCase)
                             && prop.Value.ValueKind == JsonValueKind.String)
                    {
                        dict[prop.Name] = MaskNationalId(prop.Value.GetString());
                    }
                    else
                    {
                        dict[prop.Name] = SanitizeJsonElement(prop.Value);
                    }
                }
                return dict;

            case JsonValueKind.Array:
                var list = new List<object?>();
                foreach (var item in el.EnumerateArray())
                {
                    list.Add(SanitizeJsonElement(item));
                }
                return list;

            case JsonValueKind.String:
                return el.GetString();
            case JsonValueKind.Number:
                return el.TryGetInt64(out var l) ? l : el.GetDouble();
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            default:
                return null;
        }
    }

    private static bool IsSensitiveKey(string key)
        => RedactedKeys.Any(rk => key.Contains(rk, StringComparison.OrdinalIgnoreCase));

    public static string? MaskNationalId(string? nationalId)
    {
        if (string.IsNullOrWhiteSpace(nationalId)) return null;
        var trimmed = nationalId.Trim();
        if (trimmed.Length <= 4) return new string('*', trimmed.Length);
        return new string('*', trimmed.Length - 4) + trimmed[^4..];
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        if (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627))
        {
            return true;
        }

        return ex.InnerException?.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) == true;
    }
}
