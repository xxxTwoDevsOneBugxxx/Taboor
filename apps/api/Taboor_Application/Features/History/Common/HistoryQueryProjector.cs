using System.Globalization;
using System.Text.Json;
using Taboor_Application.Features.History.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.History.Common;

public static class HistoryQueryProjector
{
    private static readonly HashSet<string> SensitiveFieldKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "nationalid",
        "email",
        "phone",
        "ipaddress",
        "useragent",
        "correlationid",
        "session"
    };

    private static readonly HashSet<string> LimitNullableUnlimitedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "maxBranches",
        "maxServices",
        "maxServicesPerBranch",
        "maxStaff",
        "maxDailyTickets",
        "maxConcurrentActiveTickets",
        "maxCountersPerBranch",
        "analyticsHistoryDays",
        "webhookEndpointsLimit"
    };

    public static IQueryable<AuditLog> ApplyPlatformScopeAndAuthorization(
        IQueryable<AuditLog> query,
        IReadOnlySet<string> allowedModules)
    {
        var allowedArray = allowedModules.ToArray();
        return query.Where(a => a.Scope == HistoryScope.Platform && allowedArray.Contains(a.ModuleKey));
    }

    public static HistoryItemDto ToItemDto(
        AuditLog log,
        IHistoryLocalizer localizer,
        IReadOnlySet<string> allowedModules,
        bool canViewSensitiveData)
    {
        var actorName = ResolveActorDisplayName(log, localizer);
        var eventTitle = localizer.GetEventTitle(log.EventKey, log.Action);
        var actionLabel = localizer.GetActionLabel(log.ActionKey);
        var moduleLabel = localizer.GetModuleLabel(log.ModuleKey);
        var outcomeLabel = localizer.GetOutcomeLabel(log.Outcome);
        var (canNavigate, route) = ResolveResourceLink(log, allowedModules);
        var changes = ParseChanges(log.PreviousValuesJson, log.NewValuesJson, localizer, canViewSensitiveData);

        var resourceName = ResolveLocalizedResourceName(log, localizer);

        return new HistoryItemDto(
            Id: log.Id,
            CreatedAt: log.CreatedAt,
            ActorUserId: log.ActorUserId,
            ActorDisplayName: actorName,
            ActorEmail: canViewSensitiveData ? log.ActorEmailSnapshot : null,
            EventKey: log.EventKey,
            ActionKey: log.ActionKey,
            ModuleKey: log.ModuleKey,
            ActionLabel: actionLabel,
            EventTitle: eventTitle,
            ModuleLabel: moduleLabel,
            EntityType: log.EntityType,
            EntityId: log.EntityId,
            ResourceName: resourceName,
            TargetUserId: log.TargetUserId,
            TenantId: log.TenantId,
            Scope: log.Scope.ToString(),
            Outcome: log.Outcome,
            OutcomeLabel: outcomeLabel,
            CanNavigateToResource: canNavigate,
            ResourceRoute: route,
            HasChanges: changes.Count > 0,
            ChangeCount: changes.Count);
    }

    public static HistoryDetailDto ToDetailDto(
        AuditLog log,
        IHistoryLocalizer localizer,
        IReadOnlySet<string> allowedModules,
        bool canViewSensitiveData)
    {
        var actorName = ResolveActorDisplayName(log, localizer);
        var eventTitle = localizer.GetEventTitle(log.EventKey, log.Action);
        var actionLabel = localizer.GetActionLabel(log.ActionKey);
        var moduleLabel = localizer.GetModuleLabel(log.ModuleKey);
        var scopeLabel = localizer.GetScopeLabel(log.Scope);
        var outcomeLabel = localizer.GetOutcomeLabel(log.Outcome);
        var (canNavigate, route) = ResolveResourceLink(log, allowedModules);
        var changes = ParseChanges(log.PreviousValuesJson, log.NewValuesJson, localizer, canViewSensitiveData);
        var metadata = canViewSensitiveData
            ? ParseMetadata(log.MetadataJson, localizer)
            : null;

        var resourceName = ResolveLocalizedResourceName(log, localizer);

        return new HistoryDetailDto(
            Id: log.Id,
            CreatedAt: log.CreatedAt,
            ActorUserId: log.ActorUserId,
            ActorDisplayName: actorName,
            ActorEmail: canViewSensitiveData ? log.ActorEmailSnapshot : null,
            EventKey: log.EventKey,
            ActionKey: log.ActionKey,
            ModuleKey: log.ModuleKey,
            ActionLabel: actionLabel,
            EventTitle: eventTitle,
            ModuleLabel: moduleLabel,
            EntityType: log.EntityType,
            EntityId: log.EntityId,
            ResourceName: resourceName,
            TargetUserId: log.TargetUserId,
            TenantId: log.TenantId,
            BranchId: log.BranchId,
            Scope: log.Scope.ToString(),
            ScopeLabel: scopeLabel,
            Outcome: log.Outcome,
            OutcomeLabel: outcomeLabel,
            Reason: log.Reason,
            CanNavigateToResource: canNavigate,
            ResourceRoute: route,
            CanViewSensitiveData: canViewSensitiveData,
            IpAddress: canViewSensitiveData ? log.IpAddress : null,
            UserAgent: canViewSensitiveData ? log.UserAgent : null,
            CorrelationId: canViewSensitiveData ? log.CorrelationId : null,
            RetentionExpiresAt: log.RetentionExpiresAt,
            RetentionPolicyVersion: log.RetentionPolicyVersion,
            Changes: changes,
            Metadata: metadata);
    }

    public static IReadOnlyList<HistoryChangeItemDto> ParseChanges(
        string? previousJson,
        string? newJson,
        IHistoryLocalizer localizer,
        bool canViewSensitiveData)
    {
        var prevDict = ParseJsonDictionary(previousJson);
        var nextDict = ParseJsonDictionary(newJson);

        if (prevDict.Count == 0 && nextDict.Count == 0)
        {
            return [];
        }

        var allKeys = prevDict.Keys
            .Concat(nextDict.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var items = new List<HistoryChangeItemDto>(allKeys.Count);
        foreach (var key in allKeys)
        {
            prevDict.TryGetValue(key, out var prevEl);
            nextDict.TryGetValue(key, out var nextEl);

            var isSensitive = IsSensitiveField(key);
            var (prevFormatted, prevType) = FormatElement(key, prevEl, prevDict.ContainsKey(key), localizer, isSensitive && !canViewSensitiveData);
            var (nextFormatted, nextType) = FormatElement(key, nextEl, nextDict.ContainsKey(key), localizer, isSensitive && !canViewSensitiveData);
            var valueType = nextType != "empty" ? nextType : prevType;

            items.Add(new HistoryChangeItemDto(
                FieldKey: key,
                FieldLabel: localizer.GetFieldLabel(key),
                PreviousValue: prevFormatted,
                NewValue: nextFormatted,
                ValueType: valueType,
                IsSensitive: isSensitive));
        }

        return items;
    }

    private static IReadOnlyDictionary<string, string?>? ParseMetadata(string? metadataJson, IHistoryLocalizer localizer)
    {
        var dict = ParseJsonDictionary(metadataJson);
        if (dict.Count == 0) return null;

        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, el) in dict)
        {
            var (formatted, _) = FormatElement(key, el, true, localizer, maskSensitive: false);
            result[localizer.GetFieldLabel(key)] = formatted;
        }
        return result;
    }

    private static Dictionary<string, JsonElement> ParseJsonDictionary(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);

            var dict = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                dict[prop.Name] = prop.Value.Clone();
            }
            return dict;
        }
        catch (JsonException)
        {
            return new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static (string? formatted, string valueType) FormatElement(
        string fieldKey,
        JsonElement el,
        bool hasKey,
        IHistoryLocalizer localizer,
        bool maskSensitive)
    {
        if (!hasKey)
            return (null, "empty");

        if (maskSensitive)
            return ("••••••", "sensitive");

        if (el.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            if (LimitNullableUnlimitedKeys.Contains(fieldKey))
                return (localizer.GetSpecialValue("Unlimited"), "limit");

            return (localizer.GetSpecialValue("Empty"), "empty");
        }

        switch (el.ValueKind)
        {
            case JsonValueKind.True:
                return (localizer.GetSpecialValue("Yes"), "boolean");
            case JsonValueKind.False:
                return (localizer.GetSpecialValue("No"), "boolean");
            case JsonValueKind.Number:
                if (LimitNullableUnlimitedKeys.Contains(fieldKey) && el.TryGetInt32(out var num) && num == 0)
                    return ($"0 ({localizer.GetSpecialValue("Disabled")})", "limit");
                return (el.ToString(), "number");
            case JsonValueKind.Array:
                var arr = el.EnumerateArray().Select(item => item.ToString()).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
                return (arr.Count == 0 ? localizer.GetSpecialValue("Empty") : string.Join(", ", arr), "list");
            case JsonValueKind.Object:
                return (el.GetRawText(), "json");
            default:
                var str = el.GetString();
                if (string.IsNullOrWhiteSpace(str))
                    return (localizer.GetSpecialValue("Empty"), "empty");
                if (DateTime.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt))
                    return (dt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture), "datetime");
                return (str, "text");
        }
    }

    private static bool IsSensitiveField(string fieldKey)
        => SensitiveFieldKeywords.Any(kw => fieldKey.Contains(kw, StringComparison.OrdinalIgnoreCase));

    private static string? ResolveLocalizedResourceName(AuditLog log, IHistoryLocalizer localizer)
    {
        if (string.Equals(log.ModuleKey, HistoryModuleKeys.History, StringComparison.OrdinalIgnoreCase)
            && string.Equals(log.EntityType, "History", StringComparison.OrdinalIgnoreCase)
            && string.Equals(log.EntityId, "platform", StringComparison.OrdinalIgnoreCase))
        {
            return localizer.GetSystemResourceLabel("history.platform");
        }

        return log.ResourceNameSnapshot;
    }

    private static string ResolveActorDisplayName(AuditLog log, IHistoryLocalizer localizer)
    {
        if (!string.IsNullOrWhiteSpace(log.ActorNameSnapshot))
            return log.ActorNameSnapshot;
        if (!string.IsNullOrWhiteSpace(log.ActorEmailSnapshot))
            return log.ActorEmailSnapshot;
        if (!string.IsNullOrWhiteSpace(log.ActorUserId))
            return log.ActorUserId;
        return localizer.GetSystemActorLabel();
    }

    public static (bool CanNavigate, string? Route) ResolveResourceLink(
        AuditLog log,
        IReadOnlySet<string> allowedModules)
    {
        if (string.Equals(log.ActionKey, HistoryActionKeys.Delete, StringComparison.OrdinalIgnoreCase)
            || string.Equals(log.EventKey, HistoryEventKeys.UserPermanentlyDeleted, StringComparison.OrdinalIgnoreCase)
            || string.Equals(log.EventKey, HistoryEventKeys.RoleDeleted, StringComparison.OrdinalIgnoreCase)
            || string.Equals(log.EventKey, HistoryEventKeys.PlanDeleted, StringComparison.OrdinalIgnoreCase))
        {
            return (false, null);
        }

        if (!allowedModules.Contains(log.ModuleKey))
        {
            return (false, null);
        }

        return log.ModuleKey switch
        {
            HistoryModuleKeys.Roles when !string.IsNullOrWhiteSpace(log.EntityId)
                => (true, $"/roles?roleId={Uri.EscapeDataString(log.EntityId)}"),
            HistoryModuleKeys.Users when !string.IsNullOrWhiteSpace(log.TargetUserId ?? log.EntityId)
                => (true, $"/users?userId={Uri.EscapeDataString(log.TargetUserId ?? log.EntityId)}"),
            HistoryModuleKeys.Plans when !string.IsNullOrWhiteSpace(log.EntityId)
                => (true, $"/plans?planId={Uri.EscapeDataString(log.EntityId)}"),
            HistoryModuleKeys.Tenants when !string.IsNullOrWhiteSpace(log.EntityId)
                => (true, $"/tenants?tenantId={Uri.EscapeDataString(log.EntityId)}"),
            HistoryModuleKeys.Subscriptions when log.TenantId.HasValue
                => (true, $"/tenants?tenantId={Uri.EscapeDataString(log.TenantId.Value.ToString())}"),
            _ => (false, null)
        };
    }
}
