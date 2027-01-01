using Microsoft.Extensions.Options;

namespace Taboor_Application.Common.Options;

/// <summary>
/// Centralized regional defaults applied automatically when creating tenants (Egypt-first).
/// </summary>
public sealed class TenantDefaultsOptions
{
    public const string SectionName = "TenantDefaults";

    public string CountryCode { get; set; } = "EG";
    public string DefaultLanguage { get; set; } = "ar";
    public string TimeZone { get; set; } = "Africa/Cairo";
    public string Currency { get; set; } = "EGP";

    public static bool TryResolveTimeZone(string? timeZoneId, out TimeZoneInfo? timeZone)
    {
        timeZone = null;
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return false;
        }

        var trimmed = timeZoneId.Trim();
        if (TimeZoneInfo.TryFindSystemTimeZoneById(trimmed, out timeZone))
        {
            return true;
        }

        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(trimmed, out var windowsId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(windowsId, out timeZone))
        {
            return true;
        }

        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(trimmed, out var ianaId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(ianaId, out timeZone))
        {
            return true;
        }

        return false;
    }
}

public sealed class TenantDefaultsOptionsValidator : IValidateOptions<TenantDefaultsOptions>
{
    public ValidateOptionsResult Validate(string? name, TenantDefaultsOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.CountryCode) ||
            options.CountryCode.Trim().Length != 2 ||
            !options.CountryCode.Trim().All(char.IsLetter))
        {
            failures.Add("TenantDefaults:CountryCode must be a 2-letter ISO country code.");
        }

        var lang = options.DefaultLanguage?.Trim().ToLowerInvariant();
        if (lang is not ("ar" or "en"))
        {
            failures.Add("TenantDefaults:DefaultLanguage must be 'ar' or 'en'.");
        }

        if (string.IsNullOrWhiteSpace(options.Currency) ||
            options.Currency.Trim().Length != 3 ||
            !options.Currency.Trim().All(char.IsLetter))
        {
            failures.Add("TenantDefaults:Currency must be a 3-letter ISO currency code.");
        }

        if (!TenantDefaultsOptions.TryResolveTimeZone(options.TimeZone, out _))
        {
            failures.Add($"TenantDefaults:TimeZone '{options.TimeZone}' is not a valid IANA or Windows timezone.");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }
}
