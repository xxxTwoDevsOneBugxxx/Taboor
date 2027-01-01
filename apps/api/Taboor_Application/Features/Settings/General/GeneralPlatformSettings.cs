using Taboor_Application.Features.Settings.Services;

namespace Taboor_Application.Features.Settings.General;

/// <summary>
/// Stable registry keys for General Platform Settings.
/// </summary>
public static class GeneralSettingKeys
{
    public const string PlatformNameEn = "general.platformNameEn";
    public const string PlatformNameAr = "general.platformNameAr";
    public const string PlatformDescriptionEn = "general.platformDescriptionEn";
    public const string PlatformDescriptionAr = "general.platformDescriptionAr";

    public const string LightLogoAsset = "general.lightLogoAsset";
    public const string DarkLogoAsset = "general.darkLogoAsset";
    public const string FaviconAsset = "general.faviconAsset";

    public const string SupportEmail = "general.supportEmail";
    public const string BusinessEmail = "general.businessEmail";
    public const string ContactPhone = "general.contactPhone";
    public const string WhatsappNumber = "general.whatsappNumber";
    public const string OfficialWebsite = "general.officialWebsite";

    public const string FacebookUrl = "general.facebookUrl";
    public const string InstagramUrl = "general.instagramUrl";
    public const string LinkedinUrl = "general.linkedinUrl";
    public const string XUrl = "general.xUrl";
    public const string YoutubeUrl = "general.youtubeUrl";
    public const string TiktokUrl = "general.tiktokUrl";

    public const string CompanyAddressEn = "general.companyAddressEn";
    public const string CompanyAddressAr = "general.companyAddressAr";
    public const string CopyrightTextEn = "general.copyrightTextEn";
    public const string CopyrightTextAr = "general.copyrightTextAr";
}

/// <summary>
/// Safe code-defined defaults preserving Taboor's existing branding.
/// </summary>
public static class GeneralSettingsDefaults
{
    public const string PlatformNameEn = "Taboor";
    public const string PlatformNameAr = "طابور";
    public const string PlatformDescriptionEn = "Smart Queue & Appointment Management Platform";
    public const string PlatformDescriptionAr = "منصة ذكية لإدارة الطوابير والمواعيد";
    public const string CopyrightTextEn = "© 2026 Taboor. All rights reserved.";
    public const string CopyrightTextAr = "© 2026 طابور. جميع الحقوق محفوظة.";
}

/// <summary>
/// Strongly typed General Settings model for consuming services.
/// </summary>
public sealed record GeneralPlatformSettings(
    string PlatformNameEn,
    string PlatformNameAr,
    string? PlatformDescriptionEn,
    string? PlatformDescriptionAr,
    string? LightLogoAssetId,
    string? DarkLogoAssetId,
    string? FaviconAssetId,
    string? SupportEmail,
    string? BusinessEmail,
    string? ContactPhone,
    string? WhatsappNumber,
    string? OfficialWebsite,
    string? FacebookUrl,
    string? InstagramUrl,
    string? LinkedinUrl,
    string? XUrl,
    string? YoutubeUrl,
    string? TiktokUrl,
    string? CompanyAddressEn,
    string? CompanyAddressAr,
    string? CopyrightTextEn,
    string? CopyrightTextAr,
    long SectionVersion)
{
    public string GetPlatformName(string? language)
    {
        var isArabic = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase);
        return isArabic
            ? (string.IsNullOrWhiteSpace(PlatformNameAr) ? GeneralSettingsDefaults.PlatformNameAr : PlatformNameAr)
            : (string.IsNullOrWhiteSpace(PlatformNameEn) ? GeneralSettingsDefaults.PlatformNameEn : PlatformNameEn);
    }

    public string? GetPlatformDescription(string? language)
    {
        var isArabic = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase);
        return isArabic ? PlatformDescriptionAr : PlatformDescriptionEn;
    }

    public string? GetCompanyAddress(string? language)
    {
        var isArabic = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase);
        return isArabic ? CompanyAddressAr : CompanyAddressEn;
    }

    public string GetCopyrightText(string? language)
    {
        var isArabic = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase);
        return isArabic
            ? (string.IsNullOrWhiteSpace(CopyrightTextAr) ? GeneralSettingsDefaults.CopyrightTextAr : CopyrightTextAr)
            : (string.IsNullOrWhiteSpace(CopyrightTextEn) ? GeneralSettingsDefaults.CopyrightTextEn : CopyrightTextEn);
    }

    public string? LightLogoUrl => BuildPublicAssetUrl(LightLogoAssetId, SectionVersion);
    public string? DarkLogoUrl => BuildPublicAssetUrl(DarkLogoAssetId, SectionVersion);
    public string? FaviconUrl => BuildPublicAssetUrl(FaviconAssetId, SectionVersion);

    public static string? BuildPublicAssetUrl(string? assetId, long version)
        => string.IsNullOrWhiteSpace(assetId)
            ? null
            : $"/api/public/platform-branding/assets/{Uri.EscapeDataString(assetId)}?v={version}";
}

public static class GeneralPlatformSettingsExtensions
{
    public static Task<GeneralPlatformSettings> GetGeneralSettingsAsync(
        this IPlatformSettingsService settingsService,
        CancellationToken ct = default)
        => settingsService.GetSectionModelAsync(
            Registry.PlatformSettingsSections.General,
            (dict, version) => new GeneralPlatformSettings(
                PlatformNameEn: dict.GetValueOrDefault(GeneralSettingKeys.PlatformNameEn) ?? GeneralSettingsDefaults.PlatformNameEn,
                PlatformNameAr: dict.GetValueOrDefault(GeneralSettingKeys.PlatformNameAr) ?? GeneralSettingsDefaults.PlatformNameAr,
                PlatformDescriptionEn: dict.GetValueOrDefault(GeneralSettingKeys.PlatformDescriptionEn),
                PlatformDescriptionAr: dict.GetValueOrDefault(GeneralSettingKeys.PlatformDescriptionAr),
                LightLogoAssetId: dict.GetValueOrDefault(GeneralSettingKeys.LightLogoAsset),
                DarkLogoAssetId: dict.GetValueOrDefault(GeneralSettingKeys.DarkLogoAsset),
                FaviconAssetId: dict.GetValueOrDefault(GeneralSettingKeys.FaviconAsset),
                SupportEmail: dict.GetValueOrDefault(GeneralSettingKeys.SupportEmail),
                BusinessEmail: dict.GetValueOrDefault(GeneralSettingKeys.BusinessEmail),
                ContactPhone: dict.GetValueOrDefault(GeneralSettingKeys.ContactPhone),
                WhatsappNumber: dict.GetValueOrDefault(GeneralSettingKeys.WhatsappNumber),
                OfficialWebsite: dict.GetValueOrDefault(GeneralSettingKeys.OfficialWebsite),
                FacebookUrl: dict.GetValueOrDefault(GeneralSettingKeys.FacebookUrl),
                InstagramUrl: dict.GetValueOrDefault(GeneralSettingKeys.InstagramUrl),
                LinkedinUrl: dict.GetValueOrDefault(GeneralSettingKeys.LinkedinUrl),
                XUrl: dict.GetValueOrDefault(GeneralSettingKeys.XUrl),
                YoutubeUrl: dict.GetValueOrDefault(GeneralSettingKeys.YoutubeUrl),
                TiktokUrl: dict.GetValueOrDefault(GeneralSettingKeys.TiktokUrl),
                CompanyAddressEn: dict.GetValueOrDefault(GeneralSettingKeys.CompanyAddressEn),
                CompanyAddressAr: dict.GetValueOrDefault(GeneralSettingKeys.CompanyAddressAr),
                CopyrightTextEn: dict.GetValueOrDefault(GeneralSettingKeys.CopyrightTextEn),
                CopyrightTextAr: dict.GetValueOrDefault(GeneralSettingKeys.CopyrightTextAr),
                SectionVersion: version),
            ct);
}
