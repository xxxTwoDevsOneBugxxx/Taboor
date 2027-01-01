using System.Globalization;
using System.Net.Mail;
using System.Text.Json;
using Microsoft.Extensions.Localization;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Resources;
using Taboor_Domain.Enums;

namespace Taboor_Application.Features.Settings.Validation;

/// <summary>
/// Deterministic canonical converter between serialized database strings and strongly typed CLR values.
/// </summary>
public static class PlatformSettingValueConverter
{
    public static bool TryNormalize(
        PlatformSettingValueType valueType,
        string? rawValue,
        out string normalizedValue)
    {
        normalizedValue = string.Empty;
        if (rawValue is null)
        {
            return false;
        }

        var trimmed = rawValue.Trim();

        switch (valueType)
        {
            case PlatformSettingValueType.String:
            case PlatformSettingValueType.Enum:
            case PlatformSettingValueType.Url:
            case PlatformSettingValueType.Email:
                normalizedValue = trimmed;
                return true;

            case PlatformSettingValueType.Integer:
                if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intVal))
                {
                    normalizedValue = intVal.ToString(CultureInfo.InvariantCulture);
                    return true;
                }
                return false;

            case PlatformSettingValueType.Decimal:
                if (decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.InvariantCulture, out var decVal))
                {
                    normalizedValue = decVal.ToString(CultureInfo.InvariantCulture);
                    return true;
                }
                return false;

            case PlatformSettingValueType.Boolean:
                if (bool.TryParse(trimmed, out var boolVal))
                {
                    normalizedValue = boolVal ? "true" : "false";
                    return true;
                }
                return false;

            case PlatformSettingValueType.StringList:
                try
                {
                    var items = JsonSerializer.Deserialize<List<string>>(trimmed);
                    if (items is null)
                    {
                        return false;
                    }

                    var cleaned = items
                        .Select(x => x?.Trim() ?? string.Empty)
                        .Where(x => !string.IsNullOrEmpty(x))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    normalizedValue = JsonSerializer.Serialize(cleaned);
                    return true;
                }
                catch (JsonException)
                {
                    return false;
                }

            default:
                return false;
        }
    }

    public static T ConvertTo<T>(PlatformSettingDefinition definition, string? rawValue)
    {
        var effective = rawValue ?? definition.DefaultValue;
        var targetType = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);

        if (effective is null)
        {
            if (default(T) is null)
            {
                return default!;
            }

            throw new InvalidOperationException(
                $"Setting '{definition.Key}' has null value and cannot be converted to non-nullable '{typeof(T).Name}'.");
        }

        if (targetType == typeof(string))
        {
            return (T)(object)effective;
        }

        if (targetType == typeof(int))
        {
            return (T)(object)int.Parse(effective, NumberStyles.Integer, CultureInfo.InvariantCulture);
        }

        if (targetType == typeof(long))
        {
            return (T)(object)long.Parse(effective, NumberStyles.Integer, CultureInfo.InvariantCulture);
        }

        if (targetType == typeof(decimal))
        {
            return (T)(object)decimal.Parse(effective, NumberStyles.Number, CultureInfo.InvariantCulture);
        }

        if (targetType == typeof(bool))
        {
            return (T)(object)bool.Parse(effective);
        }

        if (targetType == typeof(IReadOnlyList<string>) || targetType == typeof(List<string>) || targetType == typeof(string[]))
        {
            var list = JsonSerializer.Deserialize<List<string>>(effective) ?? [];
            if (targetType == typeof(string[]))
            {
                return (T)(object)list.ToArray();
            }

            return (T)(object)list;
        }

        if (targetType.IsEnum)
        {
            return (T)System.Enum.Parse(targetType, effective, ignoreCase: true);
        }

        throw new NotSupportedException(
            $"Target type '{typeof(T).Name}' is not supported for setting '{definition.Key}'.");
    }
}

/// <summary>
/// Server-side validator for setting values and section-level cross-field constraints.
/// </summary>
public interface IPlatformSettingValidator
{
    IDictionary<string, string[]> ValidateSectionUpdate(
        PlatformSettingSectionDefinition section,
        IReadOnlyList<PlatformSettingDefinition> sectionSettings,
        IReadOnlyDictionary<string, string?> submittedValues,
        IReadOnlyDictionary<string, string?> currentEffectiveValues,
        out Dictionary<string, string?> normalizedUpdates);
}

public sealed class PlatformSettingValidator(IStringLocalizer<SettingsResources> localizer)
    : IPlatformSettingValidator
{
    public IDictionary<string, string[]> ValidateSectionUpdate(
        PlatformSettingSectionDefinition section,
        IReadOnlyList<PlatformSettingDefinition> sectionSettings,
        IReadOnlyDictionary<string, string?> submittedValues,
        IReadOnlyDictionary<string, string?> currentEffectiveValues,
        out Dictionary<string, string?> normalizedUpdates)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        normalizedUpdates = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        if (!section.IsImplemented)
        {
            AddError(errors, section.Key, localizer["Validation.SectionNotImplemented", section.Key]);
            return ToArrayDictionary(errors);
        }

        var byKey = sectionSettings.ToDictionary(s => s.Key, StringComparer.OrdinalIgnoreCase);

        foreach (var (rawKey, rawValue) in submittedValues)
        {
            var key = rawKey?.Trim() ?? string.Empty;
            if (!byKey.TryGetValue(key, out var def))
            {
                AddError(errors, string.IsNullOrEmpty(key) ? section.Key : key,
                    localizer["Validation.UnknownSettingKey", key]);
                continue;
            }

            if (!def.IsEditable)
            {
                AddError(errors, def.Key, localizer["Validation.SettingReadOnly", def.Key]);
                continue;
            }

            var trimmed = rawValue?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                if (def.ValidationRules.Required)
                {
                    AddError(errors, def.Key, localizer["Validation.Required", def.Key]);
                    continue;
                }

                normalizedUpdates[def.Key] = null;
                continue;
            }

            if (!PlatformSettingValueConverter.TryNormalize(def.ValueType, trimmed, out var normalized))
            {
                AddError(errors, def.Key, localizer["Validation.InvalidType", def.Key, def.ValueType.ToString()]);
                continue;
            }

            ValidateRules(def, normalized, errors);
            normalizedUpdates[def.Key] = normalized;
        }

        if (errors.Count == 0 && section.SectionValidator is not null)
        {
            var mergedEffective = new Dictionary<string, string?>(currentEffectiveValues, StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in normalizedUpdates)
            {
                mergedEffective[key] = value;
            }

            var crossFieldErrors = section.SectionValidator(mergedEffective);
            foreach (var (fieldKey, messageKeyOrText) in crossFieldErrors)
            {
                var localized = localizer[messageKeyOrText];
                var msg = localized.ResourceNotFound ? messageKeyOrText : localized.Value;
                AddError(errors, fieldKey, msg);
            }
        }

        return ToArrayDictionary(errors);
    }

    private void ValidateRules(
        PlatformSettingDefinition def,
        string normalized,
        Dictionary<string, List<string>> errors)
    {
        var rules = def.ValidationRules;

        if (def.ValueType is PlatformSettingValueType.String or PlatformSettingValueType.Url or PlatformSettingValueType.Email)
        {
            if (rules.MinLength.HasValue && normalized.Length < rules.MinLength.Value)
            {
                AddError(errors, def.Key, localizer["Validation.MinLength", def.Key, rules.MinLength.Value]);
            }

            if (rules.MaxLength.HasValue && normalized.Length > rules.MaxLength.Value)
            {
                AddError(errors, def.Key, localizer["Validation.MaxLength", def.Key, rules.MaxLength.Value]);
            }
        }

        if (def.ValueType == PlatformSettingValueType.Integer)
        {
            var intVal = int.Parse(normalized, CultureInfo.InvariantCulture);
            if (rules.MinValue.HasValue && intVal < rules.MinValue.Value)
            {
                AddError(errors, def.Key, localizer["Validation.MinValue", def.Key, rules.MinValue.Value]);
            }

            if (rules.MaxValue.HasValue && intVal > rules.MaxValue.Value)
            {
                AddError(errors, def.Key, localizer["Validation.MaxValue", def.Key, rules.MaxValue.Value]);
            }
        }

        if (def.ValueType == PlatformSettingValueType.Decimal)
        {
            var decVal = decimal.Parse(normalized, CultureInfo.InvariantCulture);
            if (rules.MinValue.HasValue && decVal < rules.MinValue.Value)
            {
                AddError(errors, def.Key, localizer["Validation.MinValue", def.Key, rules.MinValue.Value]);
            }

            if (rules.MaxValue.HasValue && decVal > rules.MaxValue.Value)
            {
                AddError(errors, def.Key, localizer["Validation.MaxValue", def.Key, rules.MaxValue.Value]);
            }
        }

        if (def.ValueType == PlatformSettingValueType.Enum && rules.AllowedValues is { Count: > 0 })
        {
            var match = rules.AllowedValues.FirstOrDefault(v =>
                string.Equals(v, normalized, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                AddError(errors, def.Key, localizer["Validation.InvalidEnumValue", def.Key]);
            }
        }

        if (def.ValueType == PlatformSettingValueType.Url)
        {
            if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                AddError(errors, def.Key, localizer["Validation.InvalidUrl", def.Key]);
            }
            else if (rules.RequireHttpsUrl && uri.Scheme != Uri.UriSchemeHttps)
            {
                AddError(errors, def.Key, localizer["Validation.RequireHttpsUrl", def.Key]);
            }
        }

        if (def.ValueType == PlatformSettingValueType.Email)
        {
            try
            {
                var address = new MailAddress(normalized);
                if (!string.Equals(address.Address, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    AddError(errors, def.Key, localizer["Validation.InvalidEmail", def.Key]);
                }
            }
            catch (FormatException)
            {
                AddError(errors, def.Key, localizer["Validation.InvalidEmail", def.Key]);
            }
        }

        if (rules.CustomValidator is not null)
        {
            var customError = rules.CustomValidator(normalized);
            if (!string.IsNullOrWhiteSpace(customError))
            {
                var localized = localizer[customError];
                AddError(errors, def.Key, localized.ResourceNotFound ? customError : localized.Value);
            }
        }
    }

    private static void AddError(Dictionary<string, List<string>> errors, string key, string message)
    {
        if (!errors.TryGetValue(key, out var list))
        {
            list = [];
            errors[key] = list;
        }
        list.Add(message);
    }

    private static IDictionary<string, string[]> ToArrayDictionary(Dictionary<string, List<string>> errors)
        => errors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray(), StringComparer.OrdinalIgnoreCase);
}
