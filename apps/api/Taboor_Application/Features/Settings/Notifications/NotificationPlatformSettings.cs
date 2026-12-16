using System.Text.Json;

namespace Taboor_Application.Features.Settings.Notifications;

public static class NotificationSettingKeys
{
    public const string InAppEnabled = "notifications.inAppEnabled";
    public const string EmailEnabled = "notifications.emailEnabled";
    public const string EventPoliciesJson = "notifications.eventPoliciesJson";
}

public static class NotificationSettingsDefaults
{
    public const bool InAppEnabled = true;
    public const bool EmailEnabled = true;
    public const string EventPoliciesJson = "{}";
}

public sealed record NotificationEventPolicyOverride(
    bool InAppEnabled,
    bool EmailEnabled);

public sealed record NotificationPlatformSettings(
    bool InAppEnabled,
    bool EmailEnabled,
    IReadOnlyDictionary<string, NotificationEventPolicyOverride> EventPolicies)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static NotificationPlatformSettings FromMap(IReadOnlyDictionary<string, string?> values)
    {
        var inApp = ParseBool(values, NotificationSettingKeys.InAppEnabled, NotificationSettingsDefaults.InAppEnabled);
        var email = ParseBool(values, NotificationSettingKeys.EmailEnabled, NotificationSettingsDefaults.EmailEnabled);
        var policies = ParseEventPolicies(values.GetValueOrDefault(NotificationSettingKeys.EventPoliciesJson));
        return new NotificationPlatformSettings(inApp, email, policies);
    }

    public static IReadOnlyDictionary<string, NotificationEventPolicyOverride> ParseEventPolicies(string? rawJson)
    {
        var result = new Dictionary<string, NotificationEventPolicyOverride>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return result;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, NotificationEventPolicyOverride>>(rawJson, JsonOptions);
            if (parsed is null)
            {
                return result;
            }

            foreach (var (key, value) in parsed)
            {
                var def = NotificationEventRegistry.Find(key);
                if (def is not null)
                {
                    result[def.EventType] = def.IsMandatory
                        ? new NotificationEventPolicyOverride(true, true)
                        : value;
                }
            }
        }
        catch
        {
            // Safe fallback to empty overrides if corrupted value exists
        }

        return result;
    }

    private static bool ParseBool(IReadOnlyDictionary<string, string?> values, string key, bool fallback) =>
        values.TryGetValue(key, out var raw) && bool.TryParse(raw, out var parsed)
            ? parsed
            : fallback;
}
