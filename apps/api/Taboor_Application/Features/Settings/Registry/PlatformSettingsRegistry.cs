using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.RegularExpressions;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.Email;
using Taboor_Application.Features.Settings.General;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Maintenance;
using Taboor_Application.Features.Settings.Notifications;
using Taboor_Application.Features.Settings.Security;
using Taboor_Domain.Enums;

namespace Taboor_Application.Features.Settings.Registry;

/// <summary>
/// Canonical section keys for Platform Settings.
/// </summary>
public static class PlatformSettingsSections
{
    public const string General = "general";
    public const string Localization = "localization";
    public const string Authentication = "authentication";
    public const string Security = "security";
    public const string Email = "email";
    public const string Notifications = "notifications";
    public const string Announcements = "announcements";
    public const string Maintenance = "maintenance";
    public const string Legal = "legal";
    public const string SystemHealth = "systemHealth";
    public const string MobileApp = "mobileApp";
}

/// <summary>
/// Canonical navigation group keys for the Platform Settings workspace.
/// </summary>
public static class PlatformSettingsGroups
{
    public const string Core = "core";
    public const string AccessSecurity = "accessSecurity";
    public const string Communications = "communications";
    public const string Operations = "operations";
}

/// <summary>
/// Declarative validation constraints for an individual registered setting.
/// </summary>
public sealed record PlatformSettingValidationRules(
    bool Required = false,
    int? MinLength = null,
    int? MaxLength = null,
    decimal? MinValue = null,
    decimal? MaxValue = null,
    IReadOnlyList<string>? AllowedValues = null,
    bool RequireHttpsUrl = false,
    Func<string?, string?>? CustomValidator = null);

/// <summary>
/// Authoritative code-defined metadata for a single platform setting.
/// </summary>
public sealed record PlatformSettingDefinition(
    string Key,
    string SectionKey,
    PlatformSettingValueType ValueType,
    string? DefaultValue,
    PlatformSettingValidationRules ValidationRules,
    string TitleKey,
    string DescriptionKey,
    string RequiredViewPermission = Permissions.Settings.View,
    string RequiredManagePermission = Permissions.Settings.Manage,
    bool IsPublic = false,
    bool IsEditable = true,
    bool IsSensitive = false,
    string? RuntimeBehaviorKey = null);

/// <summary>
/// Authoritative code-defined metadata for a Platform Settings section.
/// </summary>
public sealed record PlatformSettingSectionDefinition(
    string Key,
    string GroupKey,
    int Order,
    string TitleKey,
    string DescriptionKey,
    string IconName,
    bool IsImplemented,
    int PlannedStep,
    string RequiredViewPermission = Permissions.Settings.View,
    string RequiredManagePermission = Permissions.Settings.Manage,
    string RequiredRestorePermission = Permissions.Settings.RestoreDefaults,
    Func<IReadOnlyDictionary<string, string?>, IReadOnlyDictionary<string, string>>? SectionValidator = null);

public interface IPlatformSettingsRegistry
{
    IReadOnlyList<PlatformSettingSectionDefinition> Sections { get; }
    IReadOnlyList<PlatformSettingDefinition> Settings { get; }
    PlatformSettingSectionDefinition? FindSection(string? sectionKey);
    PlatformSettingDefinition? FindSetting(string? settingKey);
    IReadOnlyList<PlatformSettingDefinition> GetSettingsForSection(string sectionKey);
    IReadOnlyList<PlatformSettingDefinition> GetPublicAllowlistedSettings();
}

/// <summary>
/// Code-defined authoritative registry for Platform Settings sections and definitions.
/// Adding a new setting in future steps requires only registering its definition here
/// without altering the persistence schema.
/// </summary>
public sealed class PlatformSettingsRegistry : IPlatformSettingsRegistry
{
    private static readonly JsonSerializerOptions WebJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IReadOnlyList<PlatformSettingSectionDefinition> _sections;
    private readonly IReadOnlyList<PlatformSettingDefinition> _settings;
    private readonly IReadOnlyDictionary<string, PlatformSettingSectionDefinition> _sectionsByKey;
    private readonly IReadOnlyDictionary<string, PlatformSettingDefinition> _settingsByKey;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<PlatformSettingDefinition>> _settingsBySection;

    public static PlatformSettingsRegistry Default { get; } = Create(
        BuildDefaultSections(),
        BuildDefaultSettings());

    public IReadOnlyList<PlatformSettingSectionDefinition> Sections => _sections;
    public IReadOnlyList<PlatformSettingDefinition> Settings => _settings;

    private PlatformSettingsRegistry(
        IEnumerable<PlatformSettingSectionDefinition> sections,
        IEnumerable<PlatformSettingDefinition> settings)
    {
        var sectionList = sections.OrderBy(s => s.Order).ToList();
        var sectionMap = new Dictionary<string, PlatformSettingSectionDefinition>(StringComparer.OrdinalIgnoreCase);

        foreach (var section in sectionList)
        {
            if (string.IsNullOrWhiteSpace(section.Key))
            {
                throw new InvalidOperationException("PlatformSettingSectionDefinition.Key cannot be empty.");
            }

            if (!sectionMap.TryAdd(section.Key.Trim(), section))
            {
                throw new InvalidOperationException($"Duplicate PlatformSettings section key detected: '{section.Key}'.");
            }
        }

        var settingList = settings.ToList();
        var settingMap = new Dictionary<string, PlatformSettingDefinition>(StringComparer.OrdinalIgnoreCase);
        var bySection = new Dictionary<string, List<PlatformSettingDefinition>>(StringComparer.OrdinalIgnoreCase);

        foreach (var key in sectionMap.Keys)
        {
            bySection[key] = [];
        }

        foreach (var setting in settingList)
        {
            if (string.IsNullOrWhiteSpace(setting.Key))
            {
                throw new InvalidOperationException("PlatformSettingDefinition.Key cannot be empty.");
            }

            if (!sectionMap.ContainsKey(setting.SectionKey))
            {
                throw new InvalidOperationException(
                    $"PlatformSettingDefinition '{setting.Key}' references unknown section '{setting.SectionKey}'.");
            }

            if (setting.IsPublic && setting.IsSensitive)
            {
                throw new InvalidOperationException(
                    $"PlatformSettingDefinition '{setting.Key}' cannot be both IsPublic and IsSensitive.");
            }

            if (!settingMap.TryAdd(setting.Key.Trim(), setting))
            {
                throw new InvalidOperationException($"Duplicate PlatformSettingDefinition key detected: '{setting.Key}'.");
            }

            bySection[setting.SectionKey].Add(setting);
        }

        _sections = new ReadOnlyCollection<PlatformSettingSectionDefinition>(sectionList);
        _settings = new ReadOnlyCollection<PlatformSettingDefinition>(settingList);
        _sectionsByKey = new ReadOnlyDictionary<string, PlatformSettingSectionDefinition>(sectionMap);
        _settingsByKey = new ReadOnlyDictionary<string, PlatformSettingDefinition>(settingMap);
        _settingsBySection = bySection.ToDictionary(
            kvp => kvp.Key,
            kvp => (IReadOnlyList<PlatformSettingDefinition>)new ReadOnlyCollection<PlatformSettingDefinition>(kvp.Value),
            StringComparer.OrdinalIgnoreCase);
    }

    public static PlatformSettingsRegistry Create(
        IEnumerable<PlatformSettingSectionDefinition> sections,
        IEnumerable<PlatformSettingDefinition> settings)
        => new(sections, settings);

    public PlatformSettingSectionDefinition? FindSection(string? sectionKey)
        => !string.IsNullOrWhiteSpace(sectionKey) && _sectionsByKey.TryGetValue(sectionKey.Trim(), out var section)
            ? section
            : null;

    public PlatformSettingDefinition? FindSetting(string? settingKey)
        => !string.IsNullOrWhiteSpace(settingKey) && _settingsByKey.TryGetValue(settingKey.Trim(), out var setting)
            ? setting
            : null;

    public IReadOnlyList<PlatformSettingDefinition> GetSettingsForSection(string sectionKey)
        => !string.IsNullOrWhiteSpace(sectionKey) && _settingsBySection.TryGetValue(sectionKey.Trim(), out var list)
            ? list
            : [];

    public IReadOnlyList<PlatformSettingDefinition> GetPublicAllowlistedSettings()
        => _settings.Where(s => s.IsPublic && !s.IsSensitive).ToList().AsReadOnly();

    private static IReadOnlyList<PlatformSettingSectionDefinition> BuildDefaultSections() =>
    [
        new(PlatformSettingsSections.General, PlatformSettingsGroups.Core, 1,
            "Sections.General.Title", "Sections.General.Description", "Building2", true, 2,
            RequiredViewPermission: Permissions.Settings.General.View,
            RequiredManagePermission: Permissions.Settings.General.Manage,
            RequiredRestorePermission: Permissions.Settings.General.RestoreDefaults),
        new(PlatformSettingsSections.Localization, PlatformSettingsGroups.Core, 2,
            "Sections.Localization.Title", "Sections.Localization.Description", "Languages", true, 3,
            RequiredViewPermission: Permissions.Settings.Localization.View,
            RequiredManagePermission: Permissions.Settings.Localization.Manage,
            RequiredRestorePermission: Permissions.Settings.Localization.RestoreDefaults,
            SectionValidator: ValidateLocalizationSection),
        new(PlatformSettingsSections.Authentication, PlatformSettingsGroups.AccessSecurity, 3,
            "Sections.Authentication.Title", "Sections.Authentication.Description", "KeyRound", true, 4,
            RequiredViewPermission: Permissions.Settings.Authentication.View,
            RequiredManagePermission: Permissions.Settings.Authentication.Manage,
            RequiredRestorePermission: Permissions.Settings.Authentication.RestoreDefaults),
        new(PlatformSettingsSections.Security, PlatformSettingsGroups.AccessSecurity, 4,
            "Sections.Security.Title", "Sections.Security.Description", "ShieldCheck", true, 5,
            RequiredViewPermission: Permissions.Settings.Security.View,
            RequiredManagePermission: Permissions.Settings.Security.Manage,
            RequiredRestorePermission: Permissions.Settings.Security.RestoreDefaults,
            SectionValidator: ValidateSecuritySection),
        new(PlatformSettingsSections.Email, PlatformSettingsGroups.Communications, 5,
            "Sections.Email.Title", "Sections.Email.Description", "Mail", true, 6,
            RequiredViewPermission: Permissions.Settings.Email.View,
            RequiredManagePermission: Permissions.Settings.Email.Manage,
            RequiredRestorePermission: Permissions.Settings.Email.RestoreDefaults),
        new(PlatformSettingsSections.Notifications, PlatformSettingsGroups.Communications, 6,
            "Sections.Notifications.Title", "Sections.Notifications.Description", "BellRing", true, 7,
            RequiredViewPermission: Permissions.Settings.Notifications.View,
            RequiredManagePermission: Permissions.Settings.Notifications.Manage,
            RequiredRestorePermission: Permissions.Settings.Notifications.RestoreDefaults),
        new(PlatformSettingsSections.Announcements, PlatformSettingsGroups.Communications, 7,
            "Sections.Announcements.Title", "Sections.Announcements.Description", "Megaphone", true, 8,
            RequiredViewPermission: Permissions.Settings.Announcements.View,
            RequiredManagePermission: Permissions.Settings.Announcements.Manage,
            RequiredRestorePermission: Permissions.Settings.Announcements.Schedule),
        new(PlatformSettingsSections.Maintenance, PlatformSettingsGroups.Operations, 8,
            "Sections.Maintenance.Title", "Sections.Maintenance.Description", "Wrench", true, 9,
            RequiredViewPermission: Permissions.Settings.Maintenance.View,
            RequiredManagePermission: Permissions.Settings.Maintenance.Manage,
            RequiredRestorePermission: Permissions.Settings.Maintenance.RestoreDefaults,
            SectionValidator: ValidateMaintenanceSection),
        new(PlatformSettingsSections.Legal, PlatformSettingsGroups.Operations, 9,
            "Sections.Legal.Title", "Sections.Legal.Description", "FileText", true, 10,
            RequiredViewPermission: Permissions.Settings.Legal.View,
            RequiredManagePermission: Permissions.Settings.Legal.Manage,
            RequiredRestorePermission: Permissions.Settings.Legal.RestoreVersion),
        new(PlatformSettingsSections.SystemHealth, PlatformSettingsGroups.Operations, 10,
            "Sections.SystemHealth.Title", "Sections.SystemHealth.Description", "Activity", true, 11,
            RequiredViewPermission: Permissions.Settings.SystemHealth.View,
            RequiredManagePermission: Permissions.Settings.SystemHealth.RunDiagnostics,
            RequiredRestorePermission: Permissions.Settings.SystemHealth.View),
        new(PlatformSettingsSections.MobileApp, PlatformSettingsGroups.Operations, 11,
            "Sections.MobileApp.Title", "Sections.MobileApp.Description", "Smartphone", true, 12,
            RequiredViewPermission: Permissions.Settings.MobileApp.View,
            RequiredManagePermission: Permissions.Settings.MobileApp.Manage,
            RequiredRestorePermission: Permissions.Settings.MobileApp.Schedule),
    ];

    private static IReadOnlyList<PlatformSettingDefinition> BuildDefaultSettings() =>
    [
        // A. Platform Identity
        new(GeneralSettingKeys.PlatformNameEn, PlatformSettingsSections.General, PlatformSettingValueType.String,
            GeneralSettingsDefaults.PlatformNameEn,
            new PlatformSettingValidationRules(Required: true, MinLength: 2, MaxLength: 100, CustomValidator: ValidatePlainText),
            "General.PlatformNameEn.Title", "General.PlatformNameEn.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Branding.PlatformNameEn"),
        new(GeneralSettingKeys.PlatformNameAr, PlatformSettingsSections.General, PlatformSettingValueType.String,
            GeneralSettingsDefaults.PlatformNameAr,
            new PlatformSettingValidationRules(Required: true, MinLength: 2, MaxLength: 100, CustomValidator: ValidatePlainText),
            "General.PlatformNameAr.Title", "General.PlatformNameAr.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Branding.PlatformNameAr"),
        new(GeneralSettingKeys.PlatformDescriptionEn, PlatformSettingsSections.General, PlatformSettingValueType.String,
            GeneralSettingsDefaults.PlatformDescriptionEn,
            new PlatformSettingValidationRules(MaxLength: 300, CustomValidator: ValidatePlainText),
            "General.PlatformDescriptionEn.Title", "General.PlatformDescriptionEn.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Branding.PlatformDescriptionEn"),
        new(GeneralSettingKeys.PlatformDescriptionAr, PlatformSettingsSections.General, PlatformSettingValueType.String,
            GeneralSettingsDefaults.PlatformDescriptionAr,
            new PlatformSettingValidationRules(MaxLength: 300, CustomValidator: ValidatePlainText),
            "General.PlatformDescriptionAr.Title", "General.PlatformDescriptionAr.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Branding.PlatformDescriptionAr"),

        // B. Brand Assets
        new(GeneralSettingKeys.LightLogoAsset, PlatformSettingsSections.General, PlatformSettingValueType.String,
            null,
            new PlatformSettingValidationRules(MaxLength: 150, CustomValidator: ValidateAssetIdentifier),
            "General.LightLogoAsset.Title", "General.LightLogoAsset.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Branding.LightLogo"),
        new(GeneralSettingKeys.DarkLogoAsset, PlatformSettingsSections.General, PlatformSettingValueType.String,
            null,
            new PlatformSettingValidationRules(MaxLength: 150, CustomValidator: ValidateAssetIdentifier),
            "General.DarkLogoAsset.Title", "General.DarkLogoAsset.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Branding.DarkLogo"),
        new(GeneralSettingKeys.FaviconAsset, PlatformSettingsSections.General, PlatformSettingValueType.String,
            null,
            new PlatformSettingValidationRules(MaxLength: 150, CustomValidator: ValidateAssetIdentifier),
            "General.FaviconAsset.Title", "General.FaviconAsset.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Branding.Favicon"),

        // C. Contact Information
        new(GeneralSettingKeys.SupportEmail, PlatformSettingsSections.General, PlatformSettingValueType.Email,
            null,
            new PlatformSettingValidationRules(MaxLength: 254),
            "General.SupportEmail.Title", "General.SupportEmail.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Contact.SupportEmail"),
        new(GeneralSettingKeys.BusinessEmail, PlatformSettingsSections.General, PlatformSettingValueType.Email,
            null,
            new PlatformSettingValidationRules(MaxLength: 254),
            "General.BusinessEmail.Title", "General.BusinessEmail.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Contact.BusinessEmail"),
        new(GeneralSettingKeys.ContactPhone, PlatformSettingsSections.General, PlatformSettingValueType.String,
            null,
            new PlatformSettingValidationRules(MaxLength: 30, CustomValidator: ValidatePhoneNumber),
            "General.ContactPhone.Title", "General.ContactPhone.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Contact.Phone"),
        new(GeneralSettingKeys.WhatsappNumber, PlatformSettingsSections.General, PlatformSettingValueType.String,
            null,
            new PlatformSettingValidationRules(MaxLength: 30, CustomValidator: ValidatePhoneNumber),
            "General.WhatsappNumber.Title", "General.WhatsappNumber.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Contact.WhatsApp"),
        new(GeneralSettingKeys.OfficialWebsite, PlatformSettingsSections.General, PlatformSettingValueType.Url,
            null,
            new PlatformSettingValidationRules(MaxLength: 300),
            "General.OfficialWebsite.Title", "General.OfficialWebsite.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Contact.Website"),

        // D. Social Media
        new(GeneralSettingKeys.FacebookUrl, PlatformSettingsSections.General, PlatformSettingValueType.Url,
            null,
            new PlatformSettingValidationRules(MaxLength: 300),
            "General.FacebookUrl.Title", "General.FacebookUrl.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true),
        new(GeneralSettingKeys.InstagramUrl, PlatformSettingsSections.General, PlatformSettingValueType.Url,
            null,
            new PlatformSettingValidationRules(MaxLength: 300),
            "General.InstagramUrl.Title", "General.InstagramUrl.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true),
        new(GeneralSettingKeys.LinkedinUrl, PlatformSettingsSections.General, PlatformSettingValueType.Url,
            null,
            new PlatformSettingValidationRules(MaxLength: 300),
            "General.LinkedinUrl.Title", "General.LinkedinUrl.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true),
        new(GeneralSettingKeys.XUrl, PlatformSettingsSections.General, PlatformSettingValueType.Url,
            null,
            new PlatformSettingValidationRules(MaxLength: 300),
            "General.XUrl.Title", "General.XUrl.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true),
        new(GeneralSettingKeys.YoutubeUrl, PlatformSettingsSections.General, PlatformSettingValueType.Url,
            null,
            new PlatformSettingValidationRules(MaxLength: 300),
            "General.YoutubeUrl.Title", "General.YoutubeUrl.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true),
        new(GeneralSettingKeys.TiktokUrl, PlatformSettingsSections.General, PlatformSettingValueType.Url,
            null,
            new PlatformSettingValidationRules(MaxLength: 300),
            "General.TiktokUrl.Title", "General.TiktokUrl.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true),

        // E. Company Information
        new(GeneralSettingKeys.CompanyAddressEn, PlatformSettingsSections.General, PlatformSettingValueType.String,
            null,
            new PlatformSettingValidationRules(MaxLength: 300, CustomValidator: ValidatePlainText),
            "General.CompanyAddressEn.Title", "General.CompanyAddressEn.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true),
        new(GeneralSettingKeys.CompanyAddressAr, PlatformSettingsSections.General, PlatformSettingValueType.String,
            null,
            new PlatformSettingValidationRules(MaxLength: 300, CustomValidator: ValidatePlainText),
            "General.CompanyAddressAr.Title", "General.CompanyAddressAr.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true),
        new(GeneralSettingKeys.CopyrightTextEn, PlatformSettingsSections.General, PlatformSettingValueType.String,
            GeneralSettingsDefaults.CopyrightTextEn,
            new PlatformSettingValidationRules(MaxLength: 200, CustomValidator: ValidatePlainText),
            "General.CopyrightTextEn.Title", "General.CopyrightTextEn.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Branding.CopyrightEn"),
        new(GeneralSettingKeys.CopyrightTextAr, PlatformSettingsSections.General, PlatformSettingValueType.String,
            GeneralSettingsDefaults.CopyrightTextAr,
            new PlatformSettingValidationRules(MaxLength: 200, CustomValidator: ValidatePlainText),
            "General.CopyrightTextAr.Title", "General.CopyrightTextAr.Description",
            Permissions.Settings.General.View, Permissions.Settings.General.Manage, IsPublic: true, RuntimeBehaviorKey: "Branding.CopyrightAr"),

        // ── Localization & Regional Settings (Step 3) ─────────────────────────
        new(LocalizationSettingKeys.DefaultLanguage, PlatformSettingsSections.Localization, PlatformSettingValueType.Enum,
            LocalizationSettingsDefaults.DefaultLanguage,
            new PlatformSettingValidationRules(Required: true, AllowedValues: LocalizationSettingsDefaults.SupportedLanguages),
            "Localization.DefaultLanguage.Title", "Localization.DefaultLanguage.Description",
            Permissions.Settings.Localization.View, Permissions.Settings.Localization.Manage, IsPublic: true, RuntimeBehaviorKey: "Localization.DefaultLanguage"),
        new(LocalizationSettingKeys.EnabledLanguages, PlatformSettingsSections.Localization, PlatformSettingValueType.StringList,
            LocalizationSettingsDefaults.EnabledLanguagesJson,
            new PlatformSettingValidationRules(Required: true, CustomValidator: ValidateEnabledLanguages),
            "Localization.EnabledLanguages.Title", "Localization.EnabledLanguages.Description",
            Permissions.Settings.Localization.View, Permissions.Settings.Localization.Manage, IsPublic: true, RuntimeBehaviorKey: "Localization.EnabledLanguages"),
        new(LocalizationSettingKeys.DefaultCountry, PlatformSettingsSections.Localization, PlatformSettingValueType.String,
            LocalizationSettingsDefaults.DefaultCountry,
            new PlatformSettingValidationRules(Required: true, MinLength: 2, MaxLength: 2, CustomValidator: ValidateCountryCode),
            "Localization.DefaultCountry.Title", "Localization.DefaultCountry.Description",
            Permissions.Settings.Localization.View, Permissions.Settings.Localization.Manage, IsPublic: true, RuntimeBehaviorKey: "Localization.DefaultCountry"),
        new(LocalizationSettingKeys.DefaultTimeZone, PlatformSettingsSections.Localization, PlatformSettingValueType.String,
            LocalizationSettingsDefaults.DefaultTimeZone,
            new PlatformSettingValidationRules(Required: true, MaxLength: 100, CustomValidator: ValidateTimeZoneId),
            "Localization.DefaultTimeZone.Title", "Localization.DefaultTimeZone.Description",
            Permissions.Settings.Localization.View, Permissions.Settings.Localization.Manage, IsPublic: true, RuntimeBehaviorKey: "Localization.DefaultTimeZone"),
        new(LocalizationSettingKeys.DefaultCurrency, PlatformSettingsSections.Localization, PlatformSettingValueType.Enum,
            LocalizationSettingsDefaults.DefaultCurrency,
            new PlatformSettingValidationRules(Required: true, AllowedValues: LocalizationSettingsDefaults.SupportedCurrencies),
            "Localization.DefaultCurrency.Title", "Localization.DefaultCurrency.Description",
            Permissions.Settings.Localization.View, Permissions.Settings.Localization.Manage, IsPublic: true, RuntimeBehaviorKey: "Localization.DefaultCurrency"),
        new(LocalizationSettingKeys.DateFormat, PlatformSettingsSections.Localization, PlatformSettingValueType.Enum,
            LocalizationSettingsDefaults.DateFormat,
            new PlatformSettingValidationRules(Required: true, AllowedValues: LocalizationSettingsDefaults.SupportedDateFormats),
            "Localization.DateFormat.Title", "Localization.DateFormat.Description",
            Permissions.Settings.Localization.View, Permissions.Settings.Localization.Manage, IsPublic: true, RuntimeBehaviorKey: "Localization.DateFormat"),
        new(LocalizationSettingKeys.TimeFormat, PlatformSettingsSections.Localization, PlatformSettingValueType.Enum,
            LocalizationSettingsDefaults.TimeFormat,
            new PlatformSettingValidationRules(Required: true, AllowedValues: LocalizationSettingsDefaults.SupportedTimeFormats),
            "Localization.TimeFormat.Title", "Localization.TimeFormat.Description",
            Permissions.Settings.Localization.View, Permissions.Settings.Localization.Manage, IsPublic: true, RuntimeBehaviorKey: "Localization.TimeFormat"),
        new(LocalizationSettingKeys.FirstDayOfWeek, PlatformSettingsSections.Localization, PlatformSettingValueType.Enum,
            LocalizationSettingsDefaults.FirstDayOfWeek,
            new PlatformSettingValidationRules(Required: true, AllowedValues: LocalizationSettingsDefaults.SupportedWeekDays),
            "Localization.FirstDayOfWeek.Title", "Localization.FirstDayOfWeek.Description",
            Permissions.Settings.Localization.View, Permissions.Settings.Localization.Manage, IsPublic: true, RuntimeBehaviorKey: "Localization.FirstDayOfWeek"),
        new(LocalizationSettingKeys.NumeralSystem, PlatformSettingsSections.Localization, PlatformSettingValueType.Enum,
            LocalizationSettingsDefaults.NumeralSystem,
            new PlatformSettingValidationRules(Required: true, AllowedValues: LocalizationSettingsDefaults.SupportedNumeralSystems),
            "Localization.NumeralSystem.Title", "Localization.NumeralSystem.Description",
            Permissions.Settings.Localization.View, Permissions.Settings.Localization.Manage, IsPublic: true, RuntimeBehaviorKey: "Localization.NumeralSystem"),

        // Step 4: Authentication Settings
        // A. Registration
        new(AuthenticationSettingKeys.CustomerRegistrationEnabled, PlatformSettingsSections.Authentication, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Authentication.CustomerRegistrationEnabled.Title", "Authentication.CustomerRegistrationEnabled.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: true, RuntimeBehaviorKey: "Authentication.CustomerRegistrationEnabled"),
        new(AuthenticationSettingKeys.BusinessRegistrationEnabled, PlatformSettingsSections.Authentication, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Authentication.BusinessRegistrationEnabled.Title", "Authentication.BusinessRegistrationEnabled.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: true, RuntimeBehaviorKey: "Authentication.BusinessRegistrationEnabled"),
        new(AuthenticationSettingKeys.InvitationRegistrationEnabled, PlatformSettingsSections.Authentication, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Authentication.InvitationRegistrationEnabled.Title", "Authentication.InvitationRegistrationEnabled.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: false, RuntimeBehaviorKey: "Authentication.InvitationRegistrationEnabled"),

        // B. Authentication Methods
        new(AuthenticationSettingKeys.EmailPasswordEnabled, PlatformSettingsSections.Authentication, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Authentication.EmailPasswordEnabled.Title", "Authentication.EmailPasswordEnabled.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: true, RuntimeBehaviorKey: "Authentication.EmailPasswordEnabled"),
        new(AuthenticationSettingKeys.GoogleEnabled, PlatformSettingsSections.Authentication, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Authentication.GoogleEnabled.Title", "Authentication.GoogleEnabled.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: true, RuntimeBehaviorKey: "Authentication.GoogleEnabled"),
        new(AuthenticationSettingKeys.FacebookEnabled, PlatformSettingsSections.Authentication, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Authentication.FacebookEnabled.Title", "Authentication.FacebookEnabled.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: true, RuntimeBehaviorKey: "Authentication.FacebookEnabled"),

        // C. Account Verification
        new(AuthenticationSettingKeys.EmailVerificationRequired, PlatformSettingsSections.Authentication, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Authentication.EmailVerificationRequired.Title", "Authentication.EmailVerificationRequired.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: true, RuntimeBehaviorKey: "Authentication.EmailVerificationRequired"),

        // D. OTP Configuration
        new(AuthenticationSettingKeys.OtpExpiryMinutes, PlatformSettingsSections.Authentication, PlatformSettingValueType.Integer,
            "10",
            new PlatformSettingValidationRules(Required: true, MinValue: 1, MaxValue: 30),
            "Authentication.OtpExpiryMinutes.Title", "Authentication.OtpExpiryMinutes.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: false, RuntimeBehaviorKey: "Authentication.OtpExpiryMinutes"),
        new(AuthenticationSettingKeys.OtpResendCooldownSeconds, PlatformSettingsSections.Authentication, PlatformSettingValueType.Integer,
            "0",
            new PlatformSettingValidationRules(Required: true, MinValue: 0, MaxValue: 600),
            "Authentication.OtpResendCooldownSeconds.Title", "Authentication.OtpResendCooldownSeconds.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: true, RuntimeBehaviorKey: "Authentication.OtpResendCooldownSeconds"),
        new(AuthenticationSettingKeys.OtpMaxVerificationAttempts, PlatformSettingsSections.Authentication, PlatformSettingValueType.Integer,
            "0",
            new PlatformSettingValidationRules(Required: true, MinValue: 0, MaxValue: 20),
            "Authentication.OtpMaxVerificationAttempts.Title", "Authentication.OtpMaxVerificationAttempts.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: false, RuntimeBehaviorKey: "Authentication.OtpMaxVerificationAttempts"),
        new(AuthenticationSettingKeys.OtpVerifiedWindowMinutes, PlatformSettingsSections.Authentication, PlatformSettingValueType.Integer,
            "30",
            new PlatformSettingValidationRules(Required: true, MinValue: 5, MaxValue: 120),
            "Authentication.OtpVerifiedWindowMinutes.Title", "Authentication.OtpVerifiedWindowMinutes.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: false, RuntimeBehaviorKey: "Authentication.OtpVerifiedWindowMinutes"),

        // E. Invitations & Recovery
        new(AuthenticationSettingKeys.InvitationExpiryHours, PlatformSettingsSections.Authentication, PlatformSettingValueType.Integer,
            "48",
            new PlatformSettingValidationRules(Required: true, MinValue: 1, MaxValue: 720),
            "Authentication.InvitationExpiryHours.Title", "Authentication.InvitationExpiryHours.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: false, RuntimeBehaviorKey: "Authentication.InvitationExpiryHours"),
        new(AuthenticationSettingKeys.PasswordResetExpiryMinutes, PlatformSettingsSections.Authentication, PlatformSettingValueType.Integer,
            "60",
            new PlatformSettingValidationRules(Required: true, MinValue: 5, MaxValue: 1440),
            "Authentication.PasswordResetExpiryMinutes.Title", "Authentication.PasswordResetExpiryMinutes.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: false, RuntimeBehaviorKey: "Authentication.PasswordResetExpiryMinutes"),
        new(AuthenticationSettingKeys.EmailChangeExpiryHours, PlatformSettingsSections.Authentication, PlatformSettingValueType.Integer,
            "24",
            new PlatformSettingValidationRules(Required: true, MinValue: 1, MaxValue: 168),
            "Authentication.EmailChangeExpiryHours.Title", "Authentication.EmailChangeExpiryHours.Description",
            Permissions.Settings.Authentication.View, Permissions.Settings.Authentication.Manage, IsPublic: false, RuntimeBehaviorKey: "Authentication.EmailChangeExpiryHours"),

        // Step 5: Security & Session Management Settings
        // A. Password Policy
        new(SecuritySettingKeys.PasswordMinLength, PlatformSettingsSections.Security, PlatformSettingValueType.Integer,
            "8",
            new PlatformSettingValidationRules(Required: true, MinValue: 6, MaxValue: 64),
            "Security.PasswordMinLength.Title", "Security.PasswordMinLength.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: true, RuntimeBehaviorKey: "Security.PasswordMinLength"),
        new(SecuritySettingKeys.PasswordMaxLength, PlatformSettingsSections.Security, PlatformSettingValueType.Integer,
            "128",
            new PlatformSettingValidationRules(Required: true, MinValue: 32, MaxValue: 256),
            "Security.PasswordMaxLength.Title", "Security.PasswordMaxLength.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: true, RuntimeBehaviorKey: "Security.PasswordMaxLength"),
        new(SecuritySettingKeys.PasswordRequireUppercase, PlatformSettingsSections.Security, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Security.PasswordRequireUppercase.Title", "Security.PasswordRequireUppercase.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: true, RuntimeBehaviorKey: "Security.PasswordRequireUppercase"),
        new(SecuritySettingKeys.PasswordRequireLowercase, PlatformSettingsSections.Security, PlatformSettingValueType.Boolean,
            "false",
            new PlatformSettingValidationRules(Required: true),
            "Security.PasswordRequireLowercase.Title", "Security.PasswordRequireLowercase.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: true, RuntimeBehaviorKey: "Security.PasswordRequireLowercase"),
        new(SecuritySettingKeys.PasswordRequireDigit, PlatformSettingsSections.Security, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Security.PasswordRequireDigit.Title", "Security.PasswordRequireDigit.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: true, RuntimeBehaviorKey: "Security.PasswordRequireDigit"),
        new(SecuritySettingKeys.PasswordRequireNonAlphanumeric, PlatformSettingsSections.Security, PlatformSettingValueType.Boolean,
            "false",
            new PlatformSettingValidationRules(Required: true),
            "Security.PasswordRequireNonAlphanumeric.Title", "Security.PasswordRequireNonAlphanumeric.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: true, RuntimeBehaviorKey: "Security.PasswordRequireNonAlphanumeric"),
        new(SecuritySettingKeys.PasswordRejectCommonPasswords, PlatformSettingsSections.Security, PlatformSettingValueType.Boolean,
            "false",
            new PlatformSettingValidationRules(Required: true),
            "Security.PasswordRejectCommonPasswords.Title", "Security.PasswordRejectCommonPasswords.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: false, RuntimeBehaviorKey: "Security.PasswordRejectCommonPasswords"),
        new(SecuritySettingKeys.PasswordHistoryCount, PlatformSettingsSections.Security, PlatformSettingValueType.Integer,
            "0",
            new PlatformSettingValidationRules(Required: true, MinValue: 0, MaxValue: 20),
            "Security.PasswordHistoryCount.Title", "Security.PasswordHistoryCount.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: false, RuntimeBehaviorKey: "Security.PasswordHistoryCount"),

        // B. Account Lockout
        new(SecuritySettingKeys.AccountLockoutEnabled, PlatformSettingsSections.Security, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Security.AccountLockoutEnabled.Title", "Security.AccountLockoutEnabled.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: false, RuntimeBehaviorKey: "Security.AccountLockoutEnabled"),
        new(SecuritySettingKeys.MaxFailedLoginAttempts, PlatformSettingsSections.Security, PlatformSettingValueType.Integer,
            "10",
            new PlatformSettingValidationRules(Required: true, MinValue: 3, MaxValue: 30),
            "Security.MaxFailedLoginAttempts.Title", "Security.MaxFailedLoginAttempts.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: false, RuntimeBehaviorKey: "Security.MaxFailedLoginAttempts"),
        new(SecuritySettingKeys.AccountLockoutMinutes, PlatformSettingsSections.Security, PlatformSettingValueType.Integer,
            "120",
            new PlatformSettingValidationRules(Required: true, MinValue: 5, MaxValue: 1440),
            "Security.AccountLockoutMinutes.Title", "Security.AccountLockoutMinutes.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: false, RuntimeBehaviorKey: "Security.AccountLockoutMinutes"),

        // C. Token Configuration
        new(SecuritySettingKeys.AccessTokenExpiryMinutes, PlatformSettingsSections.Security, PlatformSettingValueType.Integer,
            "15",
            new PlatformSettingValidationRules(Required: true, MinValue: 5, MaxValue: 120),
            "Security.AccessTokenExpiryMinutes.Title", "Security.AccessTokenExpiryMinutes.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: false, RuntimeBehaviorKey: "Security.AccessTokenExpiryMinutes"),
        new(SecuritySettingKeys.RefreshTokenExpiryDays, PlatformSettingsSections.Security, PlatformSettingValueType.Integer,
            "7",
            new PlatformSettingValidationRules(Required: true, MinValue: 1, MaxValue: 90),
            "Security.RefreshTokenExpiryDays.Title", "Security.RefreshTokenExpiryDays.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: false, RuntimeBehaviorKey: "Security.RefreshTokenExpiryDays"),
        new(SecuritySettingKeys.RememberMeExpiryDays, PlatformSettingsSections.Security, PlatformSettingValueType.Integer,
            "30",
            new PlatformSettingValidationRules(Required: true, MinValue: 1, MaxValue: 365),
            "Security.RememberMeExpiryDays.Title", "Security.RememberMeExpiryDays.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: false, RuntimeBehaviorKey: "Security.RememberMeExpiryDays"),

        // D. Session Management
        new(SecuritySettingKeys.MaxConcurrentSessions, PlatformSettingsSections.Security, PlatformSettingValueType.Integer,
            null,
            new PlatformSettingValidationRules(Required: false, MinValue: 1, MaxValue: 50),
            "Security.MaxConcurrentSessions.Title", "Security.MaxConcurrentSessions.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: false, RuntimeBehaviorKey: "Security.MaxConcurrentSessions"),

        // E. Security Notifications
        new(SecuritySettingKeys.NotifyNewSession, PlatformSettingsSections.Security, PlatformSettingValueType.Boolean,
            "false",
            new PlatformSettingValidationRules(Required: true),
            "Security.NotifyNewSession.Title", "Security.NotifyNewSession.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: false, RuntimeBehaviorKey: "Security.NotifyNewSession"),
        new(SecuritySettingKeys.NotifyPasswordChanged, PlatformSettingsSections.Security, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Security.NotifyPasswordChanged.Title", "Security.NotifyPasswordChanged.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: false, RuntimeBehaviorKey: "Security.NotifyPasswordChanged"),
        new(SecuritySettingKeys.NotifyAccountLockout, PlatformSettingsSections.Security, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Security.NotifyAccountLockout.Title", "Security.NotifyAccountLockout.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: false, RuntimeBehaviorKey: "Security.NotifyAccountLockout"),
        new(SecuritySettingKeys.NotifySessionRevoked, PlatformSettingsSections.Security, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Security.NotifySessionRevoked.Title", "Security.NotifySessionRevoked.Description",
            Permissions.Settings.Security.View, Permissions.Settings.Security.Manage, IsPublic: false, RuntimeBehaviorKey: "Security.NotifySessionRevoked"),
        new(EmailSettingKeys.SenderNameEn, PlatformSettingsSections.Email, PlatformSettingValueType.String,
            null,
            new PlatformSettingValidationRules(Required: false, MaxLength: 100, CustomValidator: ValidateNoCrlfPlainText),
            "Email.SenderNameEn.Title", "Email.SenderNameEn.Description",
            Permissions.Settings.Email.View, Permissions.Settings.Email.Manage, IsPublic: false, RuntimeBehaviorKey: "Email.SenderNameEn"),
        new(EmailSettingKeys.SenderNameAr, PlatformSettingsSections.Email, PlatformSettingValueType.String,
            null,
            new PlatformSettingValidationRules(Required: false, MaxLength: 100, CustomValidator: ValidateNoCrlfPlainText),
            "Email.SenderNameAr.Title", "Email.SenderNameAr.Description",
            Permissions.Settings.Email.View, Permissions.Settings.Email.Manage, IsPublic: false, RuntimeBehaviorKey: "Email.SenderNameAr"),
        new(EmailSettingKeys.SenderEmail, PlatformSettingsSections.Email, PlatformSettingValueType.Email,
            null,
            new PlatformSettingValidationRules(Required: false, MaxLength: 256, CustomValidator: ValidateNoCrlf),
            "Email.SenderEmail.Title", "Email.SenderEmail.Description",
            Permissions.Settings.Email.View, Permissions.Settings.Email.Manage, IsPublic: false, RuntimeBehaviorKey: "Email.SenderEmail"),
        new(EmailSettingKeys.ReplyToEmail, PlatformSettingsSections.Email, PlatformSettingValueType.Email,
            null,
            new PlatformSettingValidationRules(Required: false, MaxLength: 256, CustomValidator: ValidateNoCrlf),
            "Email.ReplyToEmail.Title", "Email.ReplyToEmail.Description",
            Permissions.Settings.Email.View, Permissions.Settings.Email.Manage, IsPublic: false, RuntimeBehaviorKey: "Email.ReplyToEmail"),

        // Step 7 — Notification Settings
        new(NotificationSettingKeys.InAppEnabled, PlatformSettingsSections.Notifications, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Notifications.InAppEnabled.Title", "Notifications.InAppEnabled.Description",
            Permissions.Settings.Notifications.View, Permissions.Settings.Notifications.Manage, IsPublic: false, RuntimeBehaviorKey: "Notifications.InAppEnabled"),
        new(NotificationSettingKeys.EmailEnabled, PlatformSettingsSections.Notifications, PlatformSettingValueType.Boolean,
            "true",
            new PlatformSettingValidationRules(Required: true),
            "Notifications.EmailEnabled.Title", "Notifications.EmailEnabled.Description",
            Permissions.Settings.Notifications.View, Permissions.Settings.Notifications.Manage, IsPublic: false, RuntimeBehaviorKey: "Notifications.EmailEnabled"),
        new(NotificationSettingKeys.EventPoliciesJson, PlatformSettingsSections.Notifications, PlatformSettingValueType.String,
            NotificationSettingsDefaults.EventPoliciesJson,
            new PlatformSettingValidationRules(Required: true, MaxLength: 16000, CustomValidator: ValidateNotificationEventPolicies),
            "Notifications.EventPoliciesJson.Title", "Notifications.EventPoliciesJson.Description",
            Permissions.Settings.Notifications.View, Permissions.Settings.Notifications.Manage, IsPublic: false, RuntimeBehaviorKey: "Notifications.EventPoliciesJson"),

        // Step 9 — Maintenance Mode
        new(MaintenanceSettingKeys.Mode, PlatformSettingsSections.Maintenance, PlatformSettingValueType.Enum,
            MaintenanceSettingsDefaults.Mode,
            new PlatformSettingValidationRules(
                Required: true,
                AllowedValues:
                [
                    nameof(MaintenanceModeType.None),
                    nameof(MaintenanceModeType.FullPublicService),
                    nameof(MaintenanceModeType.MobileOnly),
                    nameof(MaintenanceModeType.BusinessDashboardOnly),
                    nameof(MaintenanceModeType.ReadOnly)
                ]),
            "Maintenance.Mode.Title", "Maintenance.Mode.Description",
            Permissions.Settings.Maintenance.View, Permissions.Settings.Maintenance.Manage, IsPublic: true, RuntimeBehaviorKey: "Maintenance.Mode"),
        new(MaintenanceSettingKeys.ScheduledStartUtc, PlatformSettingsSections.Maintenance, PlatformSettingValueType.String,
            null,
            new PlatformSettingValidationRules(Required: false, MaxLength: 64, CustomValidator: ValidateOptionalUtcIso),
            "Maintenance.ScheduledStartUtc.Title", "Maintenance.ScheduledStartUtc.Description",
            Permissions.Settings.Maintenance.View, Permissions.Settings.Maintenance.Manage, IsPublic: true, RuntimeBehaviorKey: "Maintenance.ScheduledStartUtc"),
        new(MaintenanceSettingKeys.ScheduledEndUtc, PlatformSettingsSections.Maintenance, PlatformSettingValueType.String,
            null,
            new PlatformSettingValidationRules(Required: false, MaxLength: 64, CustomValidator: ValidateOptionalUtcIso),
            "Maintenance.ScheduledEndUtc.Title", "Maintenance.ScheduledEndUtc.Description",
            Permissions.Settings.Maintenance.View, Permissions.Settings.Maintenance.Manage, IsPublic: true, RuntimeBehaviorKey: "Maintenance.ScheduledEndUtc"),
        new(MaintenanceSettingKeys.MessageEn, PlatformSettingsSections.Maintenance, PlatformSettingValueType.String,
            MaintenanceSettingsDefaults.MessageEn,
            new PlatformSettingValidationRules(Required: true, MaxLength: 1000, CustomValidator: ValidatePlainText),
            "Maintenance.MessageEn.Title", "Maintenance.MessageEn.Description",
            Permissions.Settings.Maintenance.View, Permissions.Settings.Maintenance.Manage, IsPublic: true, RuntimeBehaviorKey: "Maintenance.MessageEn"),
        new(MaintenanceSettingKeys.MessageAr, PlatformSettingsSections.Maintenance, PlatformSettingValueType.String,
            MaintenanceSettingsDefaults.MessageAr,
            new PlatformSettingValidationRules(Required: true, MaxLength: 1000, CustomValidator: ValidatePlainText),
            "Maintenance.MessageAr.Title", "Maintenance.MessageAr.Description",
            Permissions.Settings.Maintenance.View, Permissions.Settings.Maintenance.Manage, IsPublic: true, RuntimeBehaviorKey: "Maintenance.MessageAr"),
        new(MaintenanceSettingKeys.Reason, PlatformSettingsSections.Maintenance, PlatformSettingValueType.String,
            null,
            new PlatformSettingValidationRules(Required: false, MaxLength: 500, CustomValidator: ValidatePlainText),
            "Maintenance.Reason.Title", "Maintenance.Reason.Description",
            Permissions.Settings.Maintenance.View, Permissions.Settings.Maintenance.Manage, IsPublic: false, RuntimeBehaviorKey: "Maintenance.Reason"),
        new(MaintenanceSettingKeys.NotifyBeforeMinutes, PlatformSettingsSections.Maintenance, PlatformSettingValueType.Integer,
            "0",
            new PlatformSettingValidationRules(Required: true, MinValue: 0, MaxValue: 1440),
            "Maintenance.NotifyBeforeMinutes.Title", "Maintenance.NotifyBeforeMinutes.Description",
            Permissions.Settings.Maintenance.View, Permissions.Settings.Maintenance.Manage, IsPublic: false, RuntimeBehaviorKey: "Maintenance.NotifyBeforeMinutes"),
    ];

    private static string? ValidateNoCrlf(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (value.Contains('\r') || value.Contains('\n'))
        {
            return "Validation.CrlfNotAllowed";
        }

        return null;
    }

    private static string? ValidateNoCrlfPlainText(string? value)
    {
        return ValidateNoCrlf(value) ?? ValidatePlainText(value);
    }

    private static string? ValidatePlainText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (value.Contains('<') || value.Contains('>') ||
            value.Contains("javascript:", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("data:", StringComparison.OrdinalIgnoreCase))
        {
            return "Validation.HtmlNotAllowed";
        }

        return null;
    }

    private static string? ValidatePhoneNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        var digitsCount = trimmed.Count(char.IsDigit);
        if (digitsCount < 7 || digitsCount > 15 || !Regex.IsMatch(trimmed, @"^\+?[0-9\s\-().]{7,30}$"))
        {
            return "Validation.InvalidPhoneNumber";
        }

        return null;
    }

    private static string? ValidateAssetIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.StartsWith("staging:", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed["staging:".Length..];
        }

        if (trimmed.Contains("..") || trimmed.Contains('/') || trimmed.Contains('\\') ||
            !Regex.IsMatch(trimmed, @"^[a-zA-Z0-9._-]+$"))
        {
            return "Assets.InvalidAssetReference";
        }

        return null;
    }

    private static string? ValidateEnabledLanguages(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "Localization.Validation.AtLeastOneLanguage";
        }

        try
        {
            var langs = JsonSerializer.Deserialize<List<string>>(value);
            if (langs is null || langs.Count == 0)
            {
                return "Localization.Validation.AtLeastOneLanguage";
            }

            foreach (var lang in langs)
            {
                if (!LocalizationSettingsDefaults.SupportedLanguages.Contains(lang, StringComparer.OrdinalIgnoreCase))
                {
                    return "Localization.Validation.UnsupportedLanguage";
                }
            }
        }
        catch (JsonException)
        {
            return "Localization.Validation.UnsupportedLanguage";
        }

        return null;
    }

    private static string? ValidateCountryCode(string? value)
        => LocalizationMetadataCatalog.IsValidCountryCode(value)
            ? null
            : "Localization.Validation.InvalidCountryCode";

    private static string? ValidateTimeZoneId(string? value)
        => LocalizationMetadataCatalog.IsValidTimeZone(value)
            ? null
            : "Localization.Validation.InvalidTimeZone";

    private static IReadOnlyDictionary<string, string> ValidateLocalizationSection(IReadOnlyDictionary<string, string?> effective)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var enabledRaw = effective.GetValueOrDefault(LocalizationSettingKeys.EnabledLanguages);
        var defaultLang = effective.GetValueOrDefault(LocalizationSettingKeys.DefaultLanguage);

        List<string>? enabled = null;
        if (!string.IsNullOrWhiteSpace(enabledRaw))
        {
            try
            {
                enabled = JsonSerializer.Deserialize<List<string>>(enabledRaw);
            }
            catch (JsonException)
            {
                enabled = null;
            }
        }

        if (enabled is null || enabled.Count == 0)
        {
            errors[LocalizationSettingKeys.EnabledLanguages] = "Localization.Validation.AtLeastOneLanguage";
            return errors;
        }

        if (string.IsNullOrWhiteSpace(defaultLang) ||
            !enabled.Contains(defaultLang.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            errors[LocalizationSettingKeys.DefaultLanguage] = "Localization.Validation.DefaultMustBeEnabled";
        }

        return errors;
    }

    private static IReadOnlyDictionary<string, string> ValidateSecuritySection(IReadOnlyDictionary<string, string?> effective)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (int.TryParse(effective.GetValueOrDefault(SecuritySettingKeys.PasswordMinLength), out var minLen) &&
            int.TryParse(effective.GetValueOrDefault(SecuritySettingKeys.PasswordMaxLength), out var maxLen) &&
            minLen > maxLen)
        {
            errors[SecuritySettingKeys.PasswordMinLength] = "Security.Validation.MinGreaterThanMax";
        }

        if (int.TryParse(effective.GetValueOrDefault(SecuritySettingKeys.RefreshTokenExpiryDays), out var refreshDays) &&
            int.TryParse(effective.GetValueOrDefault(SecuritySettingKeys.RememberMeExpiryDays), out var rememberDays) &&
            rememberDays < refreshDays)
        {
            errors[SecuritySettingKeys.RememberMeExpiryDays] = "Security.Validation.RememberMeShorterThanRefresh";
        }

        return errors;
    }

    private static string? ValidateNotificationEventPolicies(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "Notifications.Validation.InvalidEventPolicies";
        }

        try
        {
            var dict = JsonSerializer.Deserialize<Dictionary<string, NotificationEventPolicyOverride>>(
                value,
                WebJsonOptions);
            if (dict is null)
            {
                return "Notifications.Validation.InvalidEventPolicies";
            }

            foreach (var (eventType, policy) in dict)
            {
                var def = NotificationEventRegistry.Find(eventType);
                if (def is null)
                {
                    return "Notifications.Validation.UnknownEventType";
                }

                if (def.IsMandatory && (!policy.InAppEnabled || !policy.EmailEnabled))
                {
                    return "Notifications.Validation.CannotDisableMandatoryEvent";
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return "Notifications.Validation.InvalidEventPolicies";
        }
    }

    private static string? ValidateOptionalUtcIso(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return MaintenancePlatformSettings.ParseUtc(value).HasValue
            ? null
            : "Maintenance.Validation.InvalidUtcTimestamp";
    }

    private static IReadOnlyDictionary<string, string> ValidateMaintenanceSection(
        IReadOnlyDictionary<string, string?> effective)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var start = MaintenancePlatformSettings.ParseUtc(effective.GetValueOrDefault(MaintenanceSettingKeys.ScheduledStartUtc));
        var end = MaintenancePlatformSettings.ParseUtc(effective.GetValueOrDefault(MaintenanceSettingKeys.ScheduledEndUtc));
        if (start.HasValue && end.HasValue && end.Value <= start.Value)
        {
            errors[MaintenanceSettingKeys.ScheduledEndUtc] = "Maintenance.Validation.EndBeforeStart";
        }

        return errors;
    }
}
