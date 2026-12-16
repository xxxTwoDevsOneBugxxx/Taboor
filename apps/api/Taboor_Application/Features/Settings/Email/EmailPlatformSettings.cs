using Taboor_Application.Features.Settings.General;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Features.Settings.Services;

namespace Taboor_Application.Features.Settings.Email;

public static class EmailSettingKeys
{
    public const string SenderNameEn = "email.senderNameEn";
    public const string SenderNameAr = "email.senderNameAr";
    public const string SenderEmail = "email.senderEmail";
    public const string ReplyToEmail = "email.replyToEmail";
}

/// <summary>
/// Compatibility defaults preserving existing EmailSender behavior
/// until an authorized administrator explicitly configures overrides.
/// </summary>
public static class EmailSettingsDefaults
{
    public const string FallbackSenderEmail = "taboor15@gmail.com";
}

public sealed record EmailPlatformSettings(
    string? SenderNameEn,
    string? SenderNameAr,
    string? SenderEmail,
    string? ReplyToEmail,
    long SectionVersion)
{
    public static EmailPlatformSettings FromMap(
        IReadOnlyDictionary<string, string?> values,
        long sectionVersion = 0)
    {
        return new EmailPlatformSettings(
            SenderNameEn: NormalizeOptional(values, EmailSettingKeys.SenderNameEn),
            SenderNameAr: NormalizeOptional(values, EmailSettingKeys.SenderNameAr),
            SenderEmail: NormalizeOptional(values, EmailSettingKeys.SenderEmail),
            ReplyToEmail: NormalizeOptional(values, EmailSettingKeys.ReplyToEmail),
            SectionVersion: sectionVersion);
    }

    public string ResolveSenderName(string? language, GeneralPlatformSettings? general = null)
    {
        var isArabic = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase);
        if (isArabic)
        {
            if (!string.IsNullOrWhiteSpace(SenderNameAr)) return SenderNameAr;
            if (!string.IsNullOrWhiteSpace(SenderNameEn)) return SenderNameEn;
            return general?.GetPlatformName("ar") ?? GeneralSettingsDefaults.PlatformNameAr;
        }

        if (!string.IsNullOrWhiteSpace(SenderNameEn)) return SenderNameEn;
        if (!string.IsNullOrWhiteSpace(SenderNameAr)) return SenderNameAr;
        return general?.GetPlatformName("en") ?? GeneralSettingsDefaults.PlatformNameEn;
    }

    public string ResolveSenderEmail(string? configuredSmtpUsername)
    {
        if (!string.IsNullOrWhiteSpace(SenderEmail))
        {
            return SenderEmail;
        }

        if (!string.IsNullOrWhiteSpace(configuredSmtpUsername) &&
            configuredSmtpUsername.Contains('@', StringComparison.Ordinal))
        {
            return configuredSmtpUsername.Trim();
        }

        return EmailSettingsDefaults.FallbackSenderEmail;
    }

    private static string? NormalizeOptional(IReadOnlyDictionary<string, string?> values, string key)
    {
        if (!values.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return raw.Trim();
    }
}

public static class EmailPlatformSettingsExtensions
{
    public static Task<EmailPlatformSettings> GetEmailSettingsAsync(
        this IPlatformSettingsService settingsService,
        CancellationToken ct = default)
    {
        return settingsService.GetSectionModelAsync(
            PlatformSettingsSections.Email,
            static (map, version) => EmailPlatformSettings.FromMap(map, version),
            ct);
    }
}
