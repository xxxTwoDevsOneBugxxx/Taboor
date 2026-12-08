using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;

namespace Taboor_Infrastructure.Services;

public class AuditLogService(
    ApplicationDbContext dbContext,
    ICurrentUserService currentUserService) : IAuditLogService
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
        "connectionstring",
        "smtp",
        "code",
        "otp"
    };

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default)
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

        var log = AuditLog.Create(
            actorUserId: actorId,
            actorEmailSnapshot: actorEmail,
            actorNameSnapshot: actorName,
            action: entry.Action,
            entityType: entry.EntityType,
            entityId: entry.EntityId,
            targetUserId: entry.TargetUserId,
            previousValuesJson: SerializeSafe(entry.PreviousValues),
            newValuesJson: SerializeSafe(entry.NewValues),
            metadataJson: SerializeSafe(entry.Metadata),
            ipAddress: currentUserService.IpAddress,
            correlationId: currentUserService.CorrelationId,
            outcome: entry.Outcome);

        dbContext.AuditLogs.Add(log);

        if (saveChanges)
        {
            await dbContext.SaveChangesAsync(ct);
        }
    }

    private static string? SerializeSafe(IReadOnlyDictionary<string, object?>? values)
    {
        if (values == null || values.Count == 0)
        {
            return null;
        }

        var sanitized = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            if (RedactedKeys.Any(rk => key.Contains(rk, StringComparison.OrdinalIgnoreCase)))
            {
                sanitized[key] = "[REDACTED]";
                continue;
            }

            if (key.Contains("nationalid", StringComparison.OrdinalIgnoreCase) && value is string rawId)
            {
                sanitized[key] = MaskNationalId(rawId);
                continue;
            }

            sanitized[key] = value;
        }

        return JsonSerializer.Serialize(sanitized, JsonOptions);
    }

    public static string? MaskNationalId(string? nationalId)
    {
        if (string.IsNullOrWhiteSpace(nationalId)) return null;
        var trimmed = nationalId.Trim();
        if (trimmed.Length <= 4) return new string('*', trimmed.Length);
        return new string('*', trimmed.Length - 4) + trimmed[^4..];
    }
}
