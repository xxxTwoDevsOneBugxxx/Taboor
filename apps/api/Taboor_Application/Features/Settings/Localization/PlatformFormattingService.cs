using System.Globalization;
using System.Text;

namespace Taboor_Application.Features.Settings.Localization;

/// <summary>
/// Shared backend presentation formatter respecting platform timezone,
/// Gregorian date format, 12h/24h time format, currency, and numeral system.
/// Never alters underlying UTC timestamps or machine-readable identifiers.
/// </summary>
public static class PlatformFormattingService
{
    public static DateTime ConvertUtcToPlatformTime(DateTime utcDateTime, LocalizationPlatformSettings settings)
    {
        var utc = utcDateTime.Kind == DateTimeKind.Utc
            ? utcDateTime
            : DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc);
        var tz = settings.ResolveTimeZoneInfo();
        return TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
    }

    public static string FormatDate(DateTime utcDateTime, LocalizationPlatformSettings settings, string language)
    {
        var local = ConvertUtcToPlatformTime(utcDateTime, settings);
        var culture = CreateGregorianCulture(language);
        var pattern = settings.DateFormat switch
        {
            "MM/DD/YYYY" => "MM/dd/yyyy",
            "YYYY-MM-DD" => "yyyy-MM-dd",
            "DD MMM YYYY" => "dd MMM yyyy",
            _ => "dd/MM/yyyy"
        };

        var formatted = local.ToString(pattern, culture);
        return ApplyNumeralSystem(formatted, settings.NumeralSystem);
    }

    public static string FormatTime(DateTime utcDateTime, LocalizationPlatformSettings settings, string language)
    {
        var local = ConvertUtcToPlatformTime(utcDateTime, settings);
        var culture = CreateGregorianCulture(language);
        var pattern = string.Equals(settings.TimeFormat, "24h", StringComparison.OrdinalIgnoreCase)
            ? "HH:mm"
            : "hh:mm tt";

        var formatted = local.ToString(pattern, culture);
        return ApplyNumeralSystem(formatted, settings.NumeralSystem);
    }

    public static string FormatDateTime(DateTime utcDateTime, LocalizationPlatformSettings settings, string language)
        => $"{FormatDate(utcDateTime, settings, language)} {FormatTime(utcDateTime, settings, language)}";

    public static string FormatNumber(decimal value, LocalizationPlatformSettings settings, string language, int decimals = 0)
    {
        var culture = CreateGregorianCulture(language);
        var formatted = value.ToString($"N{decimals}", culture);
        return ApplyNumeralSystem(formatted, settings.NumeralSystem);
    }

    public static string FormatPercent(decimal value, LocalizationPlatformSettings settings, string language, int decimals = 1)
        => $"{FormatNumber(value, settings, language, decimals)}%";

    public static string FormatCurrency(decimal amount, string? currencyCode, LocalizationPlatformSettings settings, string language)
    {
        var effectiveCurrency = string.IsNullOrWhiteSpace(currencyCode) ? settings.DefaultCurrency : currencyCode.Trim().ToUpperInvariant();
        var formattedNumber = FormatNumber(amount, settings, language, decimals: 2);
        var isArabic = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase);
        return isArabic && string.Equals(effectiveCurrency, "EGP", StringComparison.OrdinalIgnoreCase)
            ? $"{formattedNumber} ج.م."
            : $"{effectiveCurrency} {formattedNumber}";
    }

    public static string ApplyNumeralSystem(string input, string? numeralSystem)
    {
        if (string.IsNullOrEmpty(input) ||
            !string.Equals(numeralSystem, "ArabicIndic", StringComparison.OrdinalIgnoreCase))
        {
            return input;
        }

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            sb.Append(ch is >= '0' and <= '9' ? (char)('٠' + (ch - '0')) : ch);
        }

        return sb.ToString();
    }

    public static CultureInfo CreateGregorianCulture(string? language)
    {
        var isArabic = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase);
        var culture = (CultureInfo)CultureInfo.GetCultureInfo(isArabic ? "ar-EG" : "en-US").Clone();
        culture.DateTimeFormat.Calendar = new GregorianCalendar();
        return culture;
    }
}
