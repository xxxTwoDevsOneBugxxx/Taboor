using System.Globalization;
using System.Resources;
using Microsoft.Extensions.Localization;
using Taboor_Application.Resources;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.History.Registry;

public sealed class HistoryLocalizer(
    IStringLocalizer<HistoryResources> localizer,
    IHistoryEventRegistry registry) : IHistoryLocalizer
{
    private static readonly ResourceManager ResourceManager =
        new(typeof(HistoryResources).FullName!, typeof(HistoryResources).Assembly);

    private static readonly CultureInfo EnglishCulture = new("en");
    private static readonly CultureInfo ArabicCulture = new("ar");

    public string GetEventTitle(string? eventKey, string? fallbackAction = null)
    {
        if (!string.IsNullOrWhiteSpace(eventKey))
        {
            var key = $"Events.{eventKey.Trim()}";
            var localized = GetWithEnglishFallback(key);
            if (localized is not null)
                return localized;
        }

        return string.IsNullOrWhiteSpace(fallbackAction)
            ? GetWithEnglishFallback("Events.unknown") ?? "Activity"
            : fallbackAction;
    }

    public string GetModuleLabel(string? moduleKey)
    {
        if (string.IsNullOrWhiteSpace(moduleKey))
            return GetWithEnglishFallback("Modules.system") ?? "System";

        return GetWithEnglishFallback($"Modules.{moduleKey.Trim().ToLowerInvariant()}") ?? moduleKey;
    }

    public string GetActionLabel(string? actionKey)
    {
        if (string.IsNullOrWhiteSpace(actionKey))
            return GetWithEnglishFallback("Actions.update") ?? "Updated";

        return GetWithEnglishFallback($"Actions.{actionKey.Trim().ToLowerInvariant()}") ?? actionKey;
    }

    public string GetFieldLabel(string fieldKey)
    {
        if (string.IsNullOrWhiteSpace(fieldKey))
            return fieldKey;

        var normalized = fieldKey.Trim();
        return GetWithEnglishFallback($"Fields.{normalized}")
            ?? GetWithEnglishFallback($"Fields.{ToCamelCase(normalized)}")
            ?? normalized;
    }

    public string GetScopeLabel(HistoryScope scope)
        => GetWithEnglishFallback($"Scope.{scope}") ?? scope.ToString();

    public string GetOutcomeLabel(string? outcome)
    {
        var normalized = string.IsNullOrWhiteSpace(outcome) ? "Success" : outcome.Trim();
        return GetWithEnglishFallback($"Outcome.{normalized}") ?? normalized;
    }

    public string GetSystemActorLabel()
        => GetWithEnglishFallback("Actor.System") ?? "System";

    public string GetSystemResourceLabel(string key)
        => GetWithEnglishFallback($"SystemResources.{key}") ?? key;

    public string GetSpecialValue(string key)
        => GetWithEnglishFallback($"Values.{key}") ?? key;

    public IReadOnlySet<string> ResolveMatchingEventKeys(string searchTerm)
    {
        var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(searchTerm))
            return matches;

        var term = searchTerm.Trim();
        foreach (var def in registry.All)
        {
            var en = ResourceManager.GetString($"Events.{def.EventKey}", EnglishCulture);
            var ar = ResourceManager.GetString($"Events.{def.EventKey}", ArabicCulture);
            if ((en is not null && en.Contains(term, StringComparison.OrdinalIgnoreCase))
                || (ar is not null && ar.Contains(term, StringComparison.OrdinalIgnoreCase))
                || def.EventKey.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(def.EventKey);
            }
        }

        return matches;
    }

    public IReadOnlySet<string> ResolveMatchingModuleKeys(string searchTerm)
    {
        var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(searchTerm))
            return matches;

        var term = searchTerm.Trim();
        foreach (var moduleKey in registry.AllModuleKeys)
        {
            var en = ResourceManager.GetString($"Modules.{moduleKey}", EnglishCulture);
            var ar = ResourceManager.GetString($"Modules.{moduleKey}", ArabicCulture);
            if ((en is not null && en.Contains(term, StringComparison.OrdinalIgnoreCase))
                || (ar is not null && ar.Contains(term, StringComparison.OrdinalIgnoreCase))
                || moduleKey.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(moduleKey);
            }
        }

        return matches;
    }

    public IReadOnlySet<string> ResolveMatchingActionKeys(string searchTerm)
    {
        var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(searchTerm))
            return matches;

        var term = searchTerm.Trim();
        foreach (var actionKey in registry.AllActionKeys)
        {
            var en = ResourceManager.GetString($"Actions.{actionKey}", EnglishCulture);
            var ar = ResourceManager.GetString($"Actions.{actionKey}", ArabicCulture);
            if ((en is not null && en.Contains(term, StringComparison.OrdinalIgnoreCase))
                || (ar is not null && ar.Contains(term, StringComparison.OrdinalIgnoreCase))
                || actionKey.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(actionKey);
            }
        }

        return matches;
    }

    private string? GetWithEnglishFallback(string resourceKey)
    {
        var value = localizer[resourceKey];
        if (!value.ResourceNotFound && !string.IsNullOrWhiteSpace(value.Value))
            return value.Value;

        return ResourceManager.GetString(resourceKey, EnglishCulture);
    }

    private static string ToCamelCase(string value)
        => value.Length <= 1
            ? value.ToLowerInvariant()
            : char.ToLowerInvariant(value[0]) + value[1..];
}
