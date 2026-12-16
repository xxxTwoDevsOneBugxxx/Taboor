namespace Taboor_Application.Features.Settings.DTOs;

public sealed record PlatformSettingsInfrastructureStatusDto(
    string PersistenceModel,
    string CacheStrategy,
    int CacheTtlSeconds,
    bool MultiInstanceImmediateConsistency,
    int RegisteredSectionsCount,
    int ActiveProductionSettingsCount,
    IReadOnlyList<string> PrecedenceOrder);

public sealed record PlatformSettingSectionSummaryDto(
    string SectionKey,
    string GroupKey,
    int Order,
    string Title,
    string Description,
    string IconName,
    bool IsImplemented,
    int PlannedStep,
    bool CanView,
    bool CanManage,
    long Version,
    string ConcurrencyStamp,
    int OverriddenCount,
    DateTime? UpdatedAtUtc,
    string? UpdatedByDisplayName);

public sealed record PlatformSettingsOverviewDto(
    PlatformSettingsInfrastructureStatusDto Infrastructure,
    IReadOnlyList<PlatformSettingSectionSummaryDto> Sections);

public sealed record PlatformSettingItemDto(
    string Key,
    string SectionKey,
    string ValueType,
    string? DefaultValue,
    string? EffectiveValue,
    bool IsOverridden,
    bool IsEditable,
    bool IsPublic,
    bool IsSensitive,
    string Title,
    string Description,
    string? RuntimeBehaviorKey,
    PlatformSettingConstraintsDto Constraints,
    DateTime? UpdatedAtUtc,
    string? UpdatedByDisplayName);

public sealed record PlatformSettingConstraintsDto(
    bool Required,
    int? MinLength,
    int? MaxLength,
    decimal? MinValue,
    decimal? MaxValue,
    IReadOnlyList<string>? AllowedValues,
    bool RequireHttpsUrl);

public sealed record PlatformSettingSectionDetailDto(
    string SectionKey,
    string GroupKey,
    string Title,
    string Description,
    string IconName,
    bool IsImplemented,
    int PlannedStep,
    bool CanManage,
    bool CanRestoreDefaults,
    long Version,
    string ConcurrencyStamp,
    DateTime? UpdatedAtUtc,
    string? UpdatedByDisplayName,
    IReadOnlyList<PlatformSettingItemDto> Settings);

public sealed record PublicPlatformSocialLinksDto(
    string? FacebookUrl,
    string? InstagramUrl,
    string? LinkedinUrl,
    string? XUrl,
    string? YoutubeUrl,
    string? TiktokUrl);

public sealed record PublicPlatformBrandingDto(
    string PlatformNameEn,
    string PlatformNameAr,
    string? PlatformDescriptionEn,
    string? PlatformDescriptionAr,
    string? LightLogoUrl,
    string? DarkLogoUrl,
    string? FaviconUrl,
    string? SupportEmail,
    string? BusinessEmail,
    string? ContactPhone,
    string? WhatsappNumber,
    string? OfficialWebsite,
    PublicPlatformSocialLinksDto SocialLinks,
    string? CompanyAddressEn,
    string? CompanyAddressAr,
    string CopyrightTextEn,
    string CopyrightTextAr);

public sealed record PublicPlatformLocalizationDto(
    string DefaultLanguage,
    IReadOnlyList<string> EnabledLanguages,
    string DefaultCountry,
    string DefaultTimeZone,
    string DefaultCurrency,
    string DateFormat,
    string TimeFormat,
    string FirstDayOfWeek,
    string NumeralSystem);

public sealed record PublicPlatformAuthenticationDto(
    bool CustomerRegistrationEnabled,
    bool BusinessRegistrationEnabled,
    bool EmailPasswordEnabled,
    bool GoogleEnabled,
    bool FacebookEnabled,
    bool AppleEnabled,
    bool EmailVerificationRequired,
    int OtpResendCooldownSeconds,
    bool BusinessRegistrationAvailable = false);

public sealed record PublicPlatformSecurityDto(
    int PasswordMinLength,
    int PasswordMaxLength,
    bool PasswordRequireUppercase,
    bool PasswordRequireLowercase,
    bool PasswordRequireDigit,
    bool PasswordRequireNonAlphanumeric);

public sealed record AuthenticationProviderStatusItemDto(
    string ProviderKey,
    bool IsSupported,
    bool IsWebConfigured,
    bool IsMobileConfigured,
    bool IsEnabled,
    string EffectiveStatus);

public sealed record AuthenticationAccessibilitySummaryDto(
    int TotalActiveUsers,
    int UsersWithPassword,
    int UsersWithGoogle,
    int UsersWithFacebook,
    int PasswordOnlyUsers,
    int GoogleOnlyUsers,
    int FacebookOnlyUsers,
    int ActiveAdminsCount,
    int ActiveAdminsWithPassword,
    int ActiveAdminsWithGoogle,
    int ActiveAdminsWithFacebook);

public sealed record AuthenticationSettingsStatusDto(
    IReadOnlyList<AuthenticationProviderStatusItemDto> Providers,
    bool PhoneVerificationSupported,
    AuthenticationAccessibilitySummaryDto Accessibility);

public sealed record PublicPlatformMaintenanceDto(
    bool IsActive,
    string Mode,
    bool IsScheduledUpcoming,
    DateTime? ScheduledStartUtc,
    DateTime? ScheduledEndUtc,
    string MessageEn,
    string MessageAr);

public sealed record PublicPlatformConfigDto(
    long ConfigVersion,
    DateTime GeneratedAtUtc,
    IReadOnlyDictionary<string, string?> Settings,
    PublicPlatformBrandingDto? Branding = null,
    PublicPlatformLocalizationDto? Localization = null,
    PublicPlatformAuthenticationDto? Authentication = null,
    PublicPlatformSecurityDto? Security = null,
    PublicPlatformMaintenanceDto? Maintenance = null);

public sealed record UpdatePlatformSettingSectionRequest(
    IReadOnlyDictionary<string, string?> Values,
    string? ExpectedConcurrencyStamp,
    string? Reason);

public sealed record ResetPlatformSettingSectionRequest(
    IReadOnlyList<string>? SettingKeys,
    string? ExpectedConcurrencyStamp,
    string? Reason);
