using System.Globalization;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Features.Settings.Services;

namespace Taboor_Application.Features.Settings.Authentication;

public static class AuthenticationSettingKeys
{
    public const string CustomerRegistrationEnabled = "authentication.customerRegistrationEnabled";
    public const string BusinessRegistrationEnabled = "authentication.businessRegistrationEnabled";
    public const string InvitationRegistrationEnabled = "authentication.invitationRegistrationEnabled";
    public const string EmailPasswordEnabled = "authentication.emailPasswordEnabled";
    public const string GoogleEnabled = "authentication.googleEnabled";
    public const string FacebookEnabled = "authentication.facebookEnabled";
    public const string EmailVerificationRequired = "authentication.emailVerificationRequired";
    public const string OtpExpiryMinutes = "authentication.otpExpiryMinutes";
    public const string OtpResendCooldownSeconds = "authentication.otpResendCooldownSeconds";
    public const string OtpMaxVerificationAttempts = "authentication.otpMaxVerificationAttempts";
    public const string OtpVerifiedWindowMinutes = "authentication.otpVerifiedWindowMinutes";
    public const string InvitationExpiryHours = "authentication.invitationExpiryHours";
    public const string PasswordResetExpiryMinutes = "authentication.passwordResetExpiryMinutes";
    public const string EmailChangeExpiryHours = "authentication.emailChangeExpiryHours";
}

/// <summary>
/// Compatibility defaults preserving existing runtime authentication behavior
/// until an authorized administrator explicitly saves overrides.
/// </summary>
public static class AuthenticationSettingsDefaults
{
    public const bool CustomerRegistrationEnabled = true;
    public const bool BusinessRegistrationEnabled = true;
    public const bool InvitationRegistrationEnabled = true;
    public const bool EmailPasswordEnabled = true;
    public const bool GoogleEnabled = true;
    public const bool FacebookEnabled = true;
    public const bool EmailVerificationRequired = true;
    public const int OtpExpiryMinutes = 10;
    public const int OtpResendCooldownSeconds = 0; // 0 = no cooldown (existing behavior); recommended: 60
    public const int OtpMaxVerificationAttempts = 0; // 0 = unlimited (existing behavior); recommended: 5
    public const int OtpVerifiedWindowMinutes = 30;
    public const int InvitationExpiryHours = 48;
    public const int PasswordResetExpiryMinutes = 60;
    public const int EmailChangeExpiryHours = 24;
}

public sealed record AuthenticationPlatformSettings(
    bool CustomerRegistrationEnabled,
    bool BusinessRegistrationEnabled,
    bool InvitationRegistrationEnabled,
    bool EmailPasswordEnabled,
    bool GoogleEnabled,
    bool FacebookEnabled,
    bool EmailVerificationRequired,
    int OtpExpiryMinutes,
    int OtpResendCooldownSeconds,
    int OtpMaxVerificationAttempts,
    int OtpVerifiedWindowMinutes,
    int InvitationExpiryHours,
    int PasswordResetExpiryMinutes,
    int EmailChangeExpiryHours,
    long SectionVersion = 0)
{
    public static AuthenticationPlatformSettings FromMap(
        IReadOnlyDictionary<string, string?> values,
        long sectionVersion = 0)
    {
        return new AuthenticationPlatformSettings(
            CustomerRegistrationEnabled: ParseBool(values, AuthenticationSettingKeys.CustomerRegistrationEnabled, AuthenticationSettingsDefaults.CustomerRegistrationEnabled),
            BusinessRegistrationEnabled: ParseBool(values, AuthenticationSettingKeys.BusinessRegistrationEnabled, AuthenticationSettingsDefaults.BusinessRegistrationEnabled),
            InvitationRegistrationEnabled: ParseBool(values, AuthenticationSettingKeys.InvitationRegistrationEnabled, AuthenticationSettingsDefaults.InvitationRegistrationEnabled),
            EmailPasswordEnabled: ParseBool(values, AuthenticationSettingKeys.EmailPasswordEnabled, AuthenticationSettingsDefaults.EmailPasswordEnabled),
            GoogleEnabled: ParseBool(values, AuthenticationSettingKeys.GoogleEnabled, AuthenticationSettingsDefaults.GoogleEnabled),
            FacebookEnabled: ParseBool(values, AuthenticationSettingKeys.FacebookEnabled, AuthenticationSettingsDefaults.FacebookEnabled),
            EmailVerificationRequired: ParseBool(values, AuthenticationSettingKeys.EmailVerificationRequired, AuthenticationSettingsDefaults.EmailVerificationRequired),
            OtpExpiryMinutes: ParseInt(values, AuthenticationSettingKeys.OtpExpiryMinutes, AuthenticationSettingsDefaults.OtpExpiryMinutes, 1, 30),
            OtpResendCooldownSeconds: ParseInt(values, AuthenticationSettingKeys.OtpResendCooldownSeconds, AuthenticationSettingsDefaults.OtpResendCooldownSeconds, 0, 600),
            OtpMaxVerificationAttempts: ParseInt(values, AuthenticationSettingKeys.OtpMaxVerificationAttempts, AuthenticationSettingsDefaults.OtpMaxVerificationAttempts, 0, 20),
            OtpVerifiedWindowMinutes: ParseInt(values, AuthenticationSettingKeys.OtpVerifiedWindowMinutes, AuthenticationSettingsDefaults.OtpVerifiedWindowMinutes, 5, 120),
            InvitationExpiryHours: ParseInt(values, AuthenticationSettingKeys.InvitationExpiryHours, AuthenticationSettingsDefaults.InvitationExpiryHours, 1, 720),
            PasswordResetExpiryMinutes: ParseInt(values, AuthenticationSettingKeys.PasswordResetExpiryMinutes, AuthenticationSettingsDefaults.PasswordResetExpiryMinutes, 5, 1440),
            EmailChangeExpiryHours: ParseInt(values, AuthenticationSettingKeys.EmailChangeExpiryHours, AuthenticationSettingsDefaults.EmailChangeExpiryHours, 1, 168),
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
}

public static class AuthenticationPlatformSettingsExtensions
{
    public static Task<AuthenticationPlatformSettings> GetAuthenticationSettingsAsync(
        this IPlatformSettingsService settingsService,
        CancellationToken ct = default)
        => settingsService.GetSectionModelAsync(
            PlatformSettingsSections.Authentication,
            static (map, version) => AuthenticationPlatformSettings.FromMap(map, version),
            ct);
}
