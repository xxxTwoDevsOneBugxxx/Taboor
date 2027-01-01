using System.Globalization;
using System.Text.Json;
using Taboor_Application.Common.Options;
using Taboor_Application.Features.Settings.Services;

namespace Taboor_Application.Features.Settings.Localization;

public static class LocalizationSettingKeys
{
    public const string DefaultLanguage = "localization.defaultLanguage";
    public const string EnabledLanguages = "localization.enabledLanguages";
    public const string DefaultCountry = "localization.defaultCountry";
    public const string DefaultTimeZone = "localization.defaultTimeZone";
    public const string DefaultCurrency = "localization.defaultCurrency";
    public const string DateFormat = "localization.dateFormat";
    public const string TimeFormat = "localization.timeFormat";
    public const string FirstDayOfWeek = "localization.firstDayOfWeek";
    public const string NumeralSystem = "localization.numeralSystem";
}

/// <summary>
/// Compatibility defaults preserving existing runtime behavior until explicit overrides are saved.
/// </summary>
public static class LocalizationSettingsDefaults
{
    public const string DefaultLanguage = "en";
    public const string EnabledLanguagesJson = "[\"ar\",\"en\"]";
    public static readonly IReadOnlyList<string> SupportedLanguages = ["ar", "en"];
    public const string DefaultCountry = "EG";
    public const string DefaultTimeZone = "Africa/Cairo";
    public const string DefaultCurrency = "EGP";
    public static readonly IReadOnlyList<string> SupportedCurrencies = ["EGP"];
    public const string DateFormat = "DD/MM/YYYY";
    public static readonly IReadOnlyList<string> SupportedDateFormats =
        ["DD/MM/YYYY", "MM/DD/YYYY", "YYYY-MM-DD", "DD MMM YYYY"];
    public const string TimeFormat = "12h";
    public static readonly IReadOnlyList<string> SupportedTimeFormats = ["12h", "24h"];
    public const string FirstDayOfWeek = "Saturday";
    public static readonly IReadOnlyList<string> SupportedWeekDays =
        ["Saturday", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday"];
    public const string NumeralSystem = "Western";
    public static readonly IReadOnlyList<string> SupportedNumeralSystems = ["Western", "ArabicIndic"];
}

public static class LocalizationMetadataCatalog
{
    private static readonly Lazy<IReadOnlySet<string>> CountryCodes = new(() =>
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            try
            {
                var region = new RegionInfo(culture.Name);
                if (region.TwoLetterISORegionName.Length == 2 &&
                    region.TwoLetterISORegionName.All(char.IsLetter))
                {
                    set.Add(region.TwoLetterISORegionName.ToUpperInvariant());
                }
            }
            catch
            {
                // Ignore custom/invariant subcultures
            }
        }
        return set;
    });

    public static bool IsValidCountryCode(string? code)
        => !string.IsNullOrWhiteSpace(code) &&
           code.Trim().Length == 2 &&
           CountryCodes.Value.Contains(code.Trim().ToUpperInvariant());

    public static bool IsValidTimeZone(string? timeZoneId)
        => !string.IsNullOrWhiteSpace(timeZoneId) &&
           TenantDefaultsOptions.TryResolveTimeZone(timeZoneId.Trim(), out _);

    public static string? NormalizeSupportedLanguage(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim().ToLowerInvariant();
        if (trimmed.StartsWith("ar", StringComparison.Ordinal))
        {
            return "ar";
        }

        if (trimmed.StartsWith("en", StringComparison.Ordinal))
        {
            return "en";
        }

        return null;
    }
}

public sealed record LocalizationPlatformSettings(
    string DefaultLanguage,
    IReadOnlyList<string> EnabledLanguages,
    string DefaultCountry,
    string DefaultTimeZone,
    string DefaultCurrency,
    string DateFormat,
    string TimeFormat,
    string FirstDayOfWeek,
    string NumeralSystem,
    long SectionVersion)
{
    public bool IsLanguageEnabled(string? languageCode)
    {
        var norm = LocalizationMetadataCatalog.NormalizeSupportedLanguage(languageCode);
        return norm is not null && EnabledLanguages.Contains(norm, StringComparer.OrdinalIgnoreCase);
    }

    public TimeZoneInfo ResolveTimeZoneInfo()
        => TenantDefaultsOptions.TryResolveTimeZone(DefaultTimeZone, out var tz) && tz is not null
            ? tz
            : TimeZoneInfo.Utc;

    /// <summary>
    /// Deterministic language precedence:
    /// explicit request/selection -> user preference -> tenant default -> platform default -> "en".
    /// Disabled languages safely fall back without mutating stored preferences.
    /// </summary>
    public string ResolveEffectiveLanguage(
        string? explicitLanguage = null,
        string? userPreferredLanguage = null,
        string? tenantDefaultLanguage = null)
    {
        var exp = LocalizationMetadataCatalog.NormalizeSupportedLanguage(explicitLanguage);
        if (exp is not null && IsLanguageEnabled(exp))
        {
            return exp;
        }

        var userPref = LocalizationMetadataCatalog.NormalizeSupportedLanguage(userPreferredLanguage);
        if (userPref is not null && IsLanguageEnabled(userPref))
        {
            return userPref;
        }

        var tenantDef = LocalizationMetadataCatalog.NormalizeSupportedLanguage(tenantDefaultLanguage);
        if (tenantDef is not null && IsLanguageEnabled(tenantDef))
        {
            return tenantDef;
        }

        var platDef = LocalizationMetadataCatalog.NormalizeSupportedLanguage(DefaultLanguage);
        if (platDef is not null && IsLanguageEnabled(platDef))
        {
            return platDef;
        }

        return EnabledLanguages.Count > 0 ? EnabledLanguages[0] : LocalizationSettingsDefaults.DefaultLanguage;
    }
}

public static class LocalizationPlatformSettingsExtensions
{
    public static LocalizationPlatformSettings CompatibilityFallback { get; } = new(
        DefaultLanguage: LocalizationSettingsDefaults.DefaultLanguage,
        EnabledLanguages: LocalizationSettingsDefaults.SupportedLanguages,
        DefaultCountry: LocalizationSettingsDefaults.DefaultCountry,
        DefaultTimeZone: LocalizationSettingsDefaults.DefaultTimeZone,
        DefaultCurrency: LocalizationSettingsDefaults.DefaultCurrency,
        DateFormat: LocalizationSettingsDefaults.DateFormat,
        TimeFormat: LocalizationSettingsDefaults.TimeFormat,
        FirstDayOfWeek: LocalizationSettingsDefaults.FirstDayOfWeek,
        NumeralSystem: LocalizationSettingsDefaults.NumeralSystem,
        SectionVersion: 0L);

    public static async Task<LocalizationPlatformSettings> GetLocalizationSettingsAsync(
        this IPlatformSettingsService settingsService,
        CancellationToken ct = default)
    {
        return await settingsService.GetSectionModelAsync(
            Registry.PlatformSettingsSections.Localization,
            (dict, version) =>
            {
                var enabledRaw = dict.GetValueOrDefault(LocalizationSettingKeys.EnabledLanguages)
                    ?? LocalizationSettingsDefaults.EnabledLanguagesJson;

                IReadOnlyList<string> enabled;
                try
                {
                    enabled = JsonSerializer.Deserialize<List<string>>(enabledRaw)?
                        .Select(LocalizationMetadataCatalog.NormalizeSupportedLanguage)
                        .Where(x => x is not null)
                        .Select(x => x!)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList() ?? [];
                }
                catch (JsonException)
                {
                    enabled = [];
                }

                if (enabled.Count == 0)
                {
                    enabled = LocalizationSettingsDefaults.SupportedLanguages;
                }

                var defLang = LocalizationMetadataCatalog.NormalizeSupportedLanguage(
                    dict.GetValueOrDefault(LocalizationSettingKeys.DefaultLanguage))
                    ?? LocalizationSettingsDefaults.DefaultLanguage;

                if (!enabled.Contains(defLang, StringComparer.OrdinalIgnoreCase))
                {
                    defLang = enabled[0];
                }

                return new LocalizationPlatformSettings(
                    DefaultLanguage: defLang,
                    EnabledLanguages: enabled,
                    DefaultCountry: (dict.GetValueOrDefault(LocalizationSettingKeys.DefaultCountry) ?? LocalizationSettingsDefaults.DefaultCountry).ToUpperInvariant(),
                    DefaultTimeZone: dict.GetValueOrDefault(LocalizationSettingKeys.DefaultTimeZone) ?? LocalizationSettingsDefaults.DefaultTimeZone,
                    DefaultCurrency: dict.GetValueOrDefault(LocalizationSettingKeys.DefaultCurrency) ?? LocalizationSettingsDefaults.DefaultCurrency,
                    DateFormat: dict.GetValueOrDefault(LocalizationSettingKeys.DateFormat) ?? LocalizationSettingsDefaults.DateFormat,
                    TimeFormat: dict.GetValueOrDefault(LocalizationSettingKeys.TimeFormat) ?? LocalizationSettingsDefaults.TimeFormat,
                    FirstDayOfWeek: dict.GetValueOrDefault(LocalizationSettingKeys.FirstDayOfWeek) ?? LocalizationSettingsDefaults.FirstDayOfWeek,
                    NumeralSystem: dict.GetValueOrDefault(LocalizationSettingKeys.NumeralSystem) ?? LocalizationSettingsDefaults.NumeralSystem,
                    SectionVersion: version);
            },
            ct);
    }
}
