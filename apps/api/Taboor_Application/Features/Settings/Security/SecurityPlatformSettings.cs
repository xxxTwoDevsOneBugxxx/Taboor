using System.Globalization;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Features.Settings.Services;

namespace Taboor_Application.Features.Settings.Security;

public static class SecuritySettingKeys
{
    // A. Password Policy
    public const string PasswordMinLength = "security.passwordMinLength";
    public const string PasswordMaxLength = "security.passwordMaxLength";
    public const string PasswordRequireUppercase = "security.passwordRequireUppercase";
    public const string PasswordRequireLowercase = "security.passwordRequireLowercase";
    public const string PasswordRequireDigit = "security.passwordRequireDigit";
    public const string PasswordRequireNonAlphanumeric = "security.passwordRequireNonAlphanumeric";
    public const string PasswordRejectCommonPasswords = "security.passwordRejectCommonPasswords";
    public const string PasswordHistoryCount = "security.passwordHistoryCount";

    // B. Account Lockout
    public const string AccountLockoutEnabled = "security.accountLockoutEnabled";
    public const string MaxFailedLoginAttempts = "security.maxFailedLoginAttempts";
    public const string AccountLockoutMinutes = "security.accountLockoutMinutes";

    // C. Token Configuration
    public const string AccessTokenExpiryMinutes = "security.accessTokenExpiryMinutes";
    public const string RefreshTokenExpiryDays = "security.refreshTokenExpiryDays";
    public const string RememberMeExpiryDays = "security.rememberMeExpiryDays";

    // D. Session Management
    public const string MaxConcurrentSessions = "security.maxConcurrentSessions";

    // E. Security Notifications
    public const string NotifyNewSession = "security.notifyNewSession";
    public const string NotifyPasswordChanged = "security.notifyPasswordChanged";
    public const string NotifyAccountLockout = "security.notifyAccountLockout";
    public const string NotifySessionRevoked = "security.notifySessionRevoked";
}

/// <summary>
/// Compatibility defaults preserving existing runtime security behavior
/// until an authorized administrator explicitly saves overrides.
/// </summary>
public static class SecuritySettingsDefaults
{
    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 128;
    public const bool PasswordRequireUppercase = true;
    public const bool PasswordRequireLowercase = false;
    public const bool PasswordRequireDigit = true;
    public const bool PasswordRequireNonAlphanumeric = false;
    public const bool PasswordRejectCommonPasswords = false;
    public const int PasswordHistoryCount = 0;

    public const bool AccountLockoutEnabled = true;
    public const int MaxFailedLoginAttempts = 10;
    public const int AccountLockoutMinutes = 120;

    public const int AccessTokenExpiryMinutes = 15;
    public const int RefreshTokenExpiryDays = 7;
    public const int RememberMeExpiryDays = 30;

    public static readonly int? MaxConcurrentSessions = null;

    public const bool NotifyNewSession = false;
    public const bool NotifyPasswordChanged = true;
    public const bool NotifyAccountLockout = true;
    public const bool NotifySessionRevoked = true;
}

public sealed record SecurityPlatformSettings(
    int PasswordMinLength,
    int PasswordMaxLength,
    bool PasswordRequireUppercase,
    bool PasswordRequireLowercase,
    bool PasswordRequireDigit,
    bool PasswordRequireNonAlphanumeric,
    bool PasswordRejectCommonPasswords,
    int PasswordHistoryCount,
    bool AccountLockoutEnabled,
    int MaxFailedLoginAttempts,
    int AccountLockoutMinutes,
    int AccessTokenExpiryMinutes,
    int RefreshTokenExpiryDays,
    int RememberMeExpiryDays,
    int? MaxConcurrentSessions,
    bool NotifyNewSession,
    bool NotifyPasswordChanged,
    bool NotifyAccountLockout,
    bool NotifySessionRevoked,
    long SectionVersion = 0)
{
    public static SecurityPlatformSettings FromMap(
        IReadOnlyDictionary<string, string?> values,
        long sectionVersion = 0)
    {
        var minLen = ParseInt(values, SecuritySettingKeys.PasswordMinLength, SecuritySettingsDefaults.PasswordMinLength, 6, 64);
        var maxLen = ParseInt(values, SecuritySettingKeys.PasswordMaxLength, SecuritySettingsDefaults.PasswordMaxLength, 32, 256);
        if (minLen > maxLen)
        {
            minLen = SecuritySettingsDefaults.PasswordMinLength;
            maxLen = SecuritySettingsDefaults.PasswordMaxLength;
        }

        var refreshDays = ParseInt(values, SecuritySettingKeys.RefreshTokenExpiryDays, SecuritySettingsDefaults.RefreshTokenExpiryDays, 1, 90);
        var rememberDays = ParseInt(values, SecuritySettingKeys.RememberMeExpiryDays, SecuritySettingsDefaults.RememberMeExpiryDays, 1, 365);
        if (rememberDays < refreshDays)
        {
            rememberDays = refreshDays;
        }

        return new SecurityPlatformSettings(
            PasswordMinLength: minLen,
            PasswordMaxLength: maxLen,
            PasswordRequireUppercase: ParseBool(values, SecuritySettingKeys.PasswordRequireUppercase, SecuritySettingsDefaults.PasswordRequireUppercase),
            PasswordRequireLowercase: ParseBool(values, SecuritySettingKeys.PasswordRequireLowercase, SecuritySettingsDefaults.PasswordRequireLowercase),
            PasswordRequireDigit: ParseBool(values, SecuritySettingKeys.PasswordRequireDigit, SecuritySettingsDefaults.PasswordRequireDigit),
            PasswordRequireNonAlphanumeric: ParseBool(values, SecuritySettingKeys.PasswordRequireNonAlphanumeric, SecuritySettingsDefaults.PasswordRequireNonAlphanumeric),
            PasswordRejectCommonPasswords: ParseBool(values, SecuritySettingKeys.PasswordRejectCommonPasswords, SecuritySettingsDefaults.PasswordRejectCommonPasswords),
            PasswordHistoryCount: ParseInt(values, SecuritySettingKeys.PasswordHistoryCount, SecuritySettingsDefaults.PasswordHistoryCount, 0, 20),
            AccountLockoutEnabled: ParseBool(values, SecuritySettingKeys.AccountLockoutEnabled, SecuritySettingsDefaults.AccountLockoutEnabled),
            MaxFailedLoginAttempts: ParseInt(values, SecuritySettingKeys.MaxFailedLoginAttempts, SecuritySettingsDefaults.MaxFailedLoginAttempts, 3, 30),
            AccountLockoutMinutes: ParseInt(values, SecuritySettingKeys.AccountLockoutMinutes, SecuritySettingsDefaults.AccountLockoutMinutes, 5, 1440),
            AccessTokenExpiryMinutes: ParseInt(values, SecuritySettingKeys.AccessTokenExpiryMinutes, SecuritySettingsDefaults.AccessTokenExpiryMinutes, 5, 120),
            RefreshTokenExpiryDays: refreshDays,
            RememberMeExpiryDays: rememberDays,
            MaxConcurrentSessions: ParseNullableInt(values, SecuritySettingKeys.MaxConcurrentSessions, 1, 50),
            NotifyNewSession: ParseBool(values, SecuritySettingKeys.NotifyNewSession, SecuritySettingsDefaults.NotifyNewSession),
            NotifyPasswordChanged: ParseBool(values, SecuritySettingKeys.NotifyPasswordChanged, SecuritySettingsDefaults.NotifyPasswordChanged),
            NotifyAccountLockout: ParseBool(values, SecuritySettingKeys.NotifyAccountLockout, SecuritySettingsDefaults.NotifyAccountLockout),
            NotifySessionRevoked: ParseBool(values, SecuritySettingKeys.NotifySessionRevoked, SecuritySettingsDefaults.NotifySessionRevoked),
            SectionVersion: sectionVersion);
    }

    private static bool ParseBool(IReadOnlyDictionary<string, string?> values, string key, bool fallback)
    {
        if (values.TryGetValue(key, out var raw) && bool.TryParse(raw, out var parsed))
        {
            return parsed;
        }

        return fallback;
    }

    private static int ParseInt(
        IReadOnlyDictionary<string, string?> values,
        string key,
        int fallback,
        int min,
        int max)
    {
        if (values.TryGetValue(key, out var raw) &&
            int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) &&
            parsed >= min &&
            parsed <= max)
        {
            return parsed;
        }

        return fallback;
    }

    private static int? ParseNullableInt(
        IReadOnlyDictionary<string, string?> values,
        string key,
        int min,
        int max)
    {
        if (!values.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) &&
            parsed >= min &&
            parsed <= max)
        {
            return parsed;
        }

        return null;
    }
}

public static class SecurityPlatformSettingsExtensions
{
    public static Task<SecurityPlatformSettings> GetSecuritySettingsAsync(
        this IPlatformSettingsService settingsService,
        CancellationToken ct = default)
        => settingsService.GetSectionModelAsync(
            PlatformSettingsSections.Security,
            static (map, version) => SecurityPlatformSettings.FromMap(map, version),
            ct);
}
