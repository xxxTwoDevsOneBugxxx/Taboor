using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.General;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Maintenance;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Features.Settings.Security;
using Taboor_Application.Features.Settings.Validation;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities.Settings;

namespace Taboor_Application.Features.Settings.Services;

public interface IPlatformSettingsService
{
    Task<T> GetValueAsync<T>(string settingKey, CancellationToken ct = default);
    Task<TSection> GetSectionModelAsync<TSection>(
        string sectionKey,
        Func<IReadOnlyDictionary<string, string?>, TSection> mapper,
        CancellationToken ct = default);
    Task<TSection> GetSectionModelAsync<TSection>(
        string sectionKey,
        Func<IReadOnlyDictionary<string, string?>, long, TSection> mapper,
        CancellationToken ct = default);
    Task<PublicPlatformConfigDto> GetPublicConfigAsync(CancellationToken ct = default);
    Task<PlatformSettingSectionDetailDto> GetSectionDetailAsync(
        string sectionKey,
        bool canManage,
        bool canRestoreDefaults,
        CancellationToken ct = default);
    Task<PlatformSettingSectionDetailDto> UpdateSectionAsync(
        string sectionKey,
        IReadOnlyDictionary<string, string?> values,
        string? expectedConcurrencyStamp,
        string? reason,
        string? actorUserId,
        string? actorDisplayName,
        bool canManage,
        bool canRestoreDefaults,
        CancellationToken ct = default);
    Task<PlatformSettingSectionDetailDto> ResetSectionAsync(
        string sectionKey,
        IReadOnlyList<string>? settingKeys,
        string? expectedConcurrencyStamp,
        string? reason,
        string? actorUserId,
        string? actorDisplayName,
        bool canManage,
        bool canRestoreDefaults,
        CancellationToken ct = default);
}

public sealed class PlatformSettingsService(
    IApplicationDbContext context,
    IPlatformSettingsRegistry registry,
    IPlatformSettingsCache cache,
    IPlatformSettingValidator validator,
    IAuditLogService auditLogService,
    IStringLocalizer<SettingsResources> localizer,
    IPlatformBrandingAssetStorage? brandingAssetStorage = null,
    IAuthenticationPolicyService? authenticationPolicyService = null) : IPlatformSettingsService
{
    public const string InitialConcurrencyStamp = "initial";

    public async Task<T> GetValueAsync<T>(string settingKey, CancellationToken ct = default)
    {
        var def = registry.FindSetting(settingKey)
            ?? throw AppException.Validation(settingKey, localizer["Validation.UnknownSettingKey", settingKey]);

        var snapshot = await GetOrLoadSectionSnapshotAsync(def.SectionKey, ct);
        var raw = snapshot.Overrides.TryGetValue(def.Key, out var ov)
            ? ov.SerializedValue
            : def.DefaultValue;

        return PlatformSettingValueConverter.ConvertTo<T>(def, raw);
    }

    public Task<TSection> GetSectionModelAsync<TSection>(
        string sectionKey,
        Func<IReadOnlyDictionary<string, string?>, TSection> mapper,
        CancellationToken ct = default)
        => GetSectionModelAsync(sectionKey, (dict, _) => mapper(dict), ct);

    public async Task<TSection> GetSectionModelAsync<TSection>(
        string sectionKey,
        Func<IReadOnlyDictionary<string, string?>, long, TSection> mapper,
        CancellationToken ct = default)
    {
        var section = registry.FindSection(sectionKey)
            ?? throw AppException.NotFound(localizer["Errors.SectionNotFound", sectionKey]);

        var snapshot = await GetOrLoadSectionSnapshotAsync(section.Key, ct);
        var defs = registry.GetSettingsForSection(section.Key);
        var effectiveMap = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        foreach (var def in defs)
        {
            effectiveMap[def.Key] = snapshot.Overrides.TryGetValue(def.Key, out var ov)
                ? ov.SerializedValue
                : def.DefaultValue;
        }

        return mapper(effectiveMap, snapshot.Version);
    }

    public async Task<PublicPlatformConfigDto> GetPublicConfigAsync(CancellationToken ct = default)
    {
        var publicDefs = registry.GetPublicAllowlistedSettings();
        var sectionKeys = publicDefs
            .Select(d => d.SectionKey)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        long maxVersion = 1;
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        foreach (var sectionKey in sectionKeys)
        {
            var snapshot = await GetOrLoadSectionSnapshotAsync(sectionKey, ct);
            if (snapshot.Version > maxVersion)
            {
                maxVersion = snapshot.Version;
            }

            foreach (var def in publicDefs.Where(d => string.Equals(d.SectionKey, sectionKey, StringComparison.OrdinalIgnoreCase)))
            {
                if (def.IsSensitive)
                {
                    continue;
                }

                result[def.Key] = snapshot.Overrides.TryGetValue(def.Key, out var ov)
                    ? ov.SerializedValue
                    : def.DefaultValue;
            }
        }

        PublicPlatformBrandingDto? branding = null;
        if (string.Equals(PlatformSettingsSections.General, PlatformSettingsSections.General, StringComparison.Ordinal) &&
            registry.FindSection(PlatformSettingsSections.General)?.IsImplemented == true)
        {
            var general = await this.GetGeneralSettingsAsync(ct);
            branding = new PublicPlatformBrandingDto(
                PlatformNameEn: general.PlatformNameEn,
                PlatformNameAr: general.PlatformNameAr,
                PlatformDescriptionEn: general.PlatformDescriptionEn,
                PlatformDescriptionAr: general.PlatformDescriptionAr,
                LightLogoUrl: general.LightLogoUrl,
                DarkLogoUrl: general.DarkLogoUrl,
                FaviconUrl: general.FaviconUrl,
                SupportEmail: general.SupportEmail,
                BusinessEmail: general.BusinessEmail,
                ContactPhone: general.ContactPhone,
                WhatsappNumber: general.WhatsappNumber,
                OfficialWebsite: general.OfficialWebsite,
                SocialLinks: new PublicPlatformSocialLinksDto(
                    FacebookUrl: general.FacebookUrl,
                    InstagramUrl: general.InstagramUrl,
                    LinkedinUrl: general.LinkedinUrl,
                    XUrl: general.XUrl,
                    YoutubeUrl: general.YoutubeUrl,
                    TiktokUrl: general.TiktokUrl),
                CompanyAddressEn: general.CompanyAddressEn,
                CompanyAddressAr: general.CompanyAddressAr,
                CopyrightTextEn: general.GetCopyrightText("en"),
                CopyrightTextAr: general.GetCopyrightText("ar"));
        }

        PublicPlatformLocalizationDto? localization = null;
        if (registry.FindSection(PlatformSettingsSections.Localization)?.IsImplemented == true)
        {
            var loc = await this.GetLocalizationSettingsAsync(ct);
            localization = new PublicPlatformLocalizationDto(
                DefaultLanguage: loc.DefaultLanguage,
                EnabledLanguages: loc.EnabledLanguages,
                DefaultCountry: loc.DefaultCountry,
                DefaultTimeZone: loc.DefaultTimeZone,
                DefaultCurrency: loc.DefaultCurrency,
                DateFormat: loc.DateFormat,
                TimeFormat: loc.TimeFormat,
                FirstDayOfWeek: loc.FirstDayOfWeek,
                NumeralSystem: loc.NumeralSystem);
        }

        PublicPlatformAuthenticationDto? authentication = null;
        if (registry.FindSection(PlatformSettingsSections.Authentication)?.IsImplemented == true)
        {
            var auth = await this.GetAuthenticationSettingsAsync(ct);
            var providerStatus = authenticationPolicyService?.GetProviderStatus();
            var googleEffective = auth.GoogleEnabled && (providerStatus?.GoogleAnyConfigured ?? false);
            var facebookEffective = auth.FacebookEnabled && (providerStatus?.FacebookAnyConfigured ?? false);

            authentication = new PublicPlatformAuthenticationDto(
                CustomerRegistrationEnabled: auth.CustomerRegistrationEnabled,
                BusinessRegistrationEnabled: auth.BusinessRegistrationEnabled,
                EmailPasswordEnabled: auth.EmailPasswordEnabled,
                GoogleEnabled: googleEffective,
                FacebookEnabled: facebookEffective,
                AppleEnabled: false,
                EmailVerificationRequired: auth.EmailVerificationRequired,
                OtpResendCooldownSeconds: auth.OtpResendCooldownSeconds,
                BusinessRegistrationAvailable: false);
        }

        PublicPlatformSecurityDto? security = null;
        if (registry.FindSection(PlatformSettingsSections.Security)?.IsImplemented == true)
        {
            var sec = await this.GetSecuritySettingsAsync(ct);
            security = new PublicPlatformSecurityDto(
                PasswordMinLength: sec.PasswordMinLength,
                PasswordMaxLength: sec.PasswordMaxLength,
                PasswordRequireUppercase: sec.PasswordRequireUppercase,
                PasswordRequireLowercase: sec.PasswordRequireLowercase,
                PasswordRequireDigit: sec.PasswordRequireDigit,
                PasswordRequireNonAlphanumeric: sec.PasswordRequireNonAlphanumeric);
        }

        PublicPlatformMaintenanceDto? maintenance = null;
        if (registry.FindSection(PlatformSettingsSections.Maintenance)?.IsImplemented == true)
        {
            var maint = await GetSectionModelAsync(
                PlatformSettingsSections.Maintenance,
                MaintenancePlatformSettings.FromMap,
                ct);
            var eff = maint.EvaluateEffectiveStatus(DateTime.UtcNow);
            maintenance = new PublicPlatformMaintenanceDto(
                eff.IsActive,
                eff.EffectiveMode.ToString(),
                eff.IsScheduledUpcoming,
                eff.ScheduledStartUtc,
                eff.ScheduledEndUtc,
                eff.MessageEn,
                eff.MessageAr);
        }

        return new PublicPlatformConfigDto(maxVersion, DateTime.UtcNow, result, branding, localization, authentication, security, maintenance);
    }

    public async Task<PlatformSettingSectionDetailDto> GetSectionDetailAsync(
        string sectionKey,
        bool canManage,
        bool canRestoreDefaults,
        CancellationToken ct = default)
    {
        var section = registry.FindSection(sectionKey)
            ?? throw AppException.NotFound(localizer["Errors.SectionNotFound", sectionKey]);

        var snapshot = await GetOrLoadSectionSnapshotAsync(section.Key, ct);
        return BuildSectionDetailDto(section, snapshot, canManage, canRestoreDefaults);
    }

    public async Task<PlatformSettingSectionDetailDto> UpdateSectionAsync(
        string sectionKey,
        IReadOnlyDictionary<string, string?> values,
        string? expectedConcurrencyStamp,
        string? reason,
        string? actorUserId,
        string? actorDisplayName,
        bool canManage,
        bool canRestoreDefaults,
        CancellationToken ct = default)
    {
        var section = registry.FindSection(sectionKey)
            ?? throw AppException.NotFound(localizer["Errors.SectionNotFound", sectionKey]);

        var sectionDefs = registry.GetSettingsForSection(section.Key);
        var currentSnapshot = await LoadSectionSnapshotFromDatabaseAsync(section.Key, ct);

        var currentEffective = sectionDefs.ToDictionary(
            d => d.Key,
            d => currentSnapshot.Overrides.TryGetValue(d.Key, out var ov) ? ov.SerializedValue : d.DefaultValue,
            StringComparer.OrdinalIgnoreCase);

        var validationErrors = validator.ValidateSectionUpdate(
            section,
            sectionDefs,
            values,
            currentEffective,
            out var normalizedUpdates);

        if (validationErrors.Count > 0)
        {
            throw AppException.Validation(validationErrors, localizer["Errors.ValidationFailed"]);
        }

        ValidateConcurrencyStamp(currentSnapshot.ConcurrencyStamp, expectedConcurrencyStamp);

        var now = DateTime.UtcNow;
        var defsByKey = sectionDefs.ToDictionary(d => d.Key, StringComparer.OrdinalIgnoreCase);

        var changedKeys = new List<string>();
        var previousValues = new Dictionary<string, object?>();
        var newValues = new Dictionary<string, object?>();

        var existingEntries = await context.PlatformSettingEntries
            .Where(e => e.SectionKey == section.Key)
            .ToDictionaryAsync(e => e.SettingKey, StringComparer.OrdinalIgnoreCase, ct);

        foreach (var (key, targetNormalized) in normalizedUpdates)
        {
            var def = defsByKey[key];
            var hadOverride = existingEntries.TryGetValue(def.Key, out var existingEntry);
            var currentVal = hadOverride ? existingEntry!.SerializedValue : def.DefaultValue;

            if (string.Equals(currentVal, targetNormalized, StringComparison.Ordinal))
            {
                continue;
            }

            changedKeys.Add(def.Key);
            previousValues[def.Key] = def.IsSensitive ? "[REDACTED]" : currentVal;
            newValues[def.Key] = def.IsSensitive ? "[REDACTED]" : targetNormalized;
        }

        if (changedKeys.Count == 0)
        {
            // No-op update: do not bump version or write an audit entry.
            return BuildSectionDetailDto(section, currentSnapshot, canManage, canRestoreDefaults);
        }

        if (authenticationPolicyService is not null &&
            string.Equals(section.Key, PlatformSettingsSections.Authentication, StringComparison.OrdinalIgnoreCase))
        {
            var proposedMap = new Dictionary<string, string?>(currentEffective, StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in normalizedUpdates)
            {
                proposedMap[k] = v;
            }

            await authenticationPolicyService.ValidateProposedSettingsAsync(
                AuthenticationPlatformSettings.FromMap(proposedMap, currentSnapshot.Version),
                ct);
        }

        if (string.Equals(section.Key, PlatformSettingsSections.Security, StringComparison.OrdinalIgnoreCase))
        {
            var proposedMap = new Dictionary<string, string?>(currentEffective, StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in normalizedUpdates)
            {
                proposedMap[k] = v;
            }

            var currentSec = SecurityPlatformSettings.FromMap(currentEffective, currentSnapshot.Version);
            var proposedSec = SecurityPlatformSettings.FromMap(proposedMap, currentSnapshot.Version);
            var isHighImpactSecurity =
                (!proposedSec.AccountLockoutEnabled && currentSec.AccountLockoutEnabled) ||
                proposedSec.PasswordMinLength < currentSec.PasswordMinLength ||
                (!proposedSec.PasswordRequireUppercase && currentSec.PasswordRequireUppercase) ||
                (!proposedSec.PasswordRequireDigit && currentSec.PasswordRequireDigit) ||
                proposedSec.AccessTokenExpiryMinutes > Math.Max(60, currentSec.AccessTokenExpiryMinutes) ||
                proposedSec.RefreshTokenExpiryDays > Math.Max(30, currentSec.RefreshTokenExpiryDays);

            if (isHighImpactSecurity && string.IsNullOrWhiteSpace(reason))
            {
                throw AppException.Validation("Reason", localizer["Security.Validation.ReasonRequiredForHighImpact"]);
            }
        }

        var resolvedActorDisplayName = await ResolveActorDisplayNameAsync(actorUserId, actorDisplayName, ct);
        var newlyPromotedAssets = new List<string>();
        var supersededActiveAssets = new List<string>();

        if (brandingAssetStorage is not null &&
            string.Equals(section.Key, PlatformSettingsSections.General, StringComparison.OrdinalIgnoreCase))
        {
            foreach (var key in changedKeys.ToList())
            {
                if (!TryGetBrandingAssetKind(key, out var kind))
                {
                    continue;
                }

                var targetNormalized = normalizedUpdates[key];
                if (brandingAssetStorage.IsStagingReference(targetNormalized))
                {
                    var activeAssetId = await brandingAssetStorage.PromoteStagedAssetAsync(targetNormalized!, kind, ct);
                    normalizedUpdates[key] = activeAssetId;
                    newValues[key] = activeAssetId;
                    newlyPromotedAssets.Add(activeAssetId);
                }

                if (existingEntries.TryGetValue(key, out var oldEntry) &&
                    !string.IsNullOrWhiteSpace(oldEntry.SerializedValue) &&
                    !string.Equals(oldEntry.SerializedValue, normalizedUpdates[key], StringComparison.Ordinal))
                {
                    supersededActiveAssets.Add(oldEntry.SerializedValue);
                }
            }
        }

        var dbSection = await context.PlatformSettingSections
            .FirstOrDefaultAsync(s => s.SectionKey == section.Key, ct);

        if (dbSection is null)
        {
            dbSection = PlatformSettingSection.Create(section.Key, actorUserId, resolvedActorDisplayName, now);
            context.PlatformSettingSections.Add(dbSection);
        }
        else
        {
            if (!string.Equals(dbSection.ConcurrencyStamp, expectedConcurrencyStamp, StringComparison.Ordinal))
            {
                await CleanupPromotedAssetsOnFailureAsync(newlyPromotedAssets, ct);
                throw AppException.Conflict(localizer["Errors.ConcurrencyConflict"]);
            }

            dbSection.MarkUpdated(actorUserId, resolvedActorDisplayName, now);
        }

        foreach (var key in changedKeys)
        {
            var def = defsByKey[key];
            var targetNormalized = normalizedUpdates[key];
            var isBackToDefault = string.Equals(targetNormalized, def.DefaultValue, StringComparison.Ordinal);

            if (existingEntries.TryGetValue(def.Key, out var existingEntry))
            {
                if (isBackToDefault)
                {
                    context.PlatformSettingEntries.Remove(existingEntry);
                }
                else
                {
                    existingEntry.UpdateValue(
                        targetNormalized ?? string.Empty,
                        def.ValueType,
                        dbSection.Version,
                        actorUserId,
                        resolvedActorDisplayName,
                        now);
                }
            }
            else if (!isBackToDefault && targetNormalized is not null)
            {
                context.PlatformSettingEntries.Add(PlatformSettingEntry.Create(
                    def.Key,
                    section.Key,
                    def.ValueType,
                    targetNormalized,
                    dbSection.Version,
                    actorUserId,
                    resolvedActorDisplayName,
                    now));
            }
        }

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.PlatformSettingsUpdated,
                EntityType: "PlatformSettingSection",
                EntityId: section.Key,
                PreviousValues: previousValues,
                NewValues: newValues,
                Metadata: new Dictionary<string, object?>
                {
                    ["SectionKey"] = section.Key,
                    ["SectionVersion"] = dbSection.Version,
                    ["ChangedKeys"] = changedKeys
                },
                ActorUserIdOverride: actorUserId,
                EventKey: HistoryEventKeys.PlatformSettingsUpdated,
                ResourceNameSnapshot: ResolveLocalized(section.TitleKey),
                Scope: Taboor_Domain.Entities.HistoryScope.Platform,
                Reason: string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()),
            saveChanges: false,
            ct: ct);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            await CleanupPromotedAssetsOnFailureAsync(newlyPromotedAssets, ct);
            throw AppException.Conflict(localizer["Errors.ConcurrencyConflict"]);
        }
        catch (DbUpdateException)
        {
            await CleanupPromotedAssetsOnFailureAsync(newlyPromotedAssets, ct);
            throw AppException.Conflict(localizer["Errors.ConcurrencyConflict"]);
        }

        // Delete superseded active assets ONLY after database commit succeeds.
        if (brandingAssetStorage is not null)
        {
            foreach (var oldAssetId in supersededActiveAssets)
            {
                await brandingAssetStorage.DeleteActiveAssetIfExistsAsync(oldAssetId, ct);
            }
        }

        // Invalidate cache ONLY after DB commit + audit persistence succeed.
        cache.InvalidateSection(section.Key);
        var updatedSnapshot = await GetOrLoadSectionSnapshotAsync(section.Key, ct);
        return BuildSectionDetailDto(section, updatedSnapshot, canManage, canRestoreDefaults);
    }

    public async Task<PlatformSettingSectionDetailDto> ResetSectionAsync(
        string sectionKey,
        IReadOnlyList<string>? settingKeys,
        string? expectedConcurrencyStamp,
        string? reason,
        string? actorUserId,
        string? actorDisplayName,
        bool canManage,
        bool canRestoreDefaults,
        CancellationToken ct = default)
    {
        var section = registry.FindSection(sectionKey)
            ?? throw AppException.NotFound(localizer["Errors.SectionNotFound", sectionKey]);

        var sectionDefs = registry.GetSettingsForSection(section.Key);
        var defsByKey = sectionDefs.ToDictionary(d => d.Key, StringComparer.OrdinalIgnoreCase);

        if (settingKeys is { Count: > 0 })
        {
            var unknownKeys = settingKeys.Where(k => !defsByKey.ContainsKey(k)).ToList();
            if (unknownKeys.Count > 0)
            {
                throw AppException.Validation(unknownKeys[0], localizer["Validation.UnknownSettingKey", unknownKeys[0]]);
            }
        }

        var currentSnapshot = await LoadSectionSnapshotFromDatabaseAsync(section.Key, ct);
        ValidateConcurrencyStamp(currentSnapshot.ConcurrencyStamp, expectedConcurrencyStamp);

        var entriesQuery = context.PlatformSettingEntries.Where(e => e.SectionKey == section.Key);
        if (settingKeys is { Count: > 0 })
        {
            var normalizedKeys = settingKeys.Select(k => k.Trim()).ToList();
            entriesQuery = entriesQuery.Where(e => normalizedKeys.Contains(e.SettingKey));
        }

        var toRemove = await entriesQuery.ToListAsync(ct);
        if (toRemove.Count == 0)
        {
            // No overrides to reset -> no-op.
            return BuildSectionDetailDto(section, currentSnapshot, canManage, canRestoreDefaults);
        }

        if (authenticationPolicyService is not null &&
            string.Equals(section.Key, PlatformSettingsSections.Authentication, StringComparison.OrdinalIgnoreCase))
        {
            var removedKeys = toRemove.Select(e => e.SettingKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var proposedMap = sectionDefs.ToDictionary(
                d => d.Key,
                d => !removedKeys.Contains(d.Key) && currentSnapshot.Overrides.TryGetValue(d.Key, out var ov)
                    ? ov.SerializedValue
                    : d.DefaultValue,
                StringComparer.OrdinalIgnoreCase);

            await authenticationPolicyService.ValidateProposedSettingsAsync(
                AuthenticationPlatformSettings.FromMap(proposedMap, currentSnapshot.Version),
                ct);
        }

        var resolvedActorDisplayName = await ResolveActorDisplayNameAsync(actorUserId, actorDisplayName, ct);
        var now = DateTime.UtcNow;

        var dbSection = await context.PlatformSettingSections
            .FirstOrDefaultAsync(s => s.SectionKey == section.Key, ct);

        if (dbSection is null)
        {
            dbSection = PlatformSettingSection.Create(section.Key, actorUserId, resolvedActorDisplayName, now);
            context.PlatformSettingSections.Add(dbSection);
        }
        else
        {
            if (!string.Equals(dbSection.ConcurrencyStamp, expectedConcurrencyStamp, StringComparison.Ordinal))
            {
                throw AppException.Conflict(localizer["Errors.ConcurrencyConflict"]);
            }

            dbSection.MarkUpdated(actorUserId, resolvedActorDisplayName, now);
        }

        var oldValues = new Dictionary<string, object?>();
        var newValues = new Dictionary<string, object?>();
        var resetKeys = new List<string>();

        foreach (var entry in toRemove)
        {
            var def = defsByKey.GetValueOrDefault(entry.SettingKey);
            var isSensitive = def?.IsSensitive == true;
            oldValues[entry.SettingKey] = isSensitive ? "[REDACTED]" : entry.SerializedValue;
            newValues[entry.SettingKey] = isSensitive ? "[REDACTED]" : def?.DefaultValue;
            resetKeys.Add(entry.SettingKey);
        }

        var resetActiveAssets = toRemove
            .Where(e => TryGetBrandingAssetKind(e.SettingKey, out _) && !string.IsNullOrWhiteSpace(e.SerializedValue))
            .Select(e => e.SerializedValue)
            .ToList();

        context.PlatformSettingEntries.RemoveRange(toRemove);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.PlatformSettingsReset,
                EntityType: "PlatformSettingSection",
                EntityId: section.Key,
                PreviousValues: oldValues,
                NewValues: newValues,
                Metadata: new Dictionary<string, object?>
                {
                    ["SectionKey"] = section.Key,
                    ["SectionVersion"] = dbSection.Version,
                    ["ResetKeys"] = resetKeys
                },
                ActorUserIdOverride: actorUserId,
                EventKey: HistoryEventKeys.PlatformSettingsReset,
                ResourceNameSnapshot: ResolveLocalized(section.TitleKey),
                Scope: Taboor_Domain.Entities.HistoryScope.Platform,
                Reason: string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()),
            saveChanges: false,
            ct: ct);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict(localizer["Errors.ConcurrencyConflict"]);
        }

        if (brandingAssetStorage is not null)
        {
            foreach (var oldAssetId in resetActiveAssets)
            {
                await brandingAssetStorage.DeleteActiveAssetIfExistsAsync(oldAssetId, ct);
            }
        }

        cache.InvalidateSection(section.Key);
        var updatedSnapshot = await GetOrLoadSectionSnapshotAsync(section.Key, ct);
        return BuildSectionDetailDto(section, updatedSnapshot, canManage, canRestoreDefaults);
    }

    private static bool IsSecurityCriticalSection(string sectionKey) =>
        string.Equals(sectionKey, PlatformSettingsSections.Authentication, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(sectionKey, PlatformSettingsSections.Security, StringComparison.OrdinalIgnoreCase);

    private async Task<CachedSectionSnapshot> GetOrLoadSectionSnapshotAsync(string sectionKey, CancellationToken ct)
    {
        if (cache.TryGetSection(sectionKey, out var cached) && cached is not null)
        {
            if (IsSecurityCriticalSection(sectionKey))
            {
                var authoritativeVersion = await context.PlatformSettingSections
                    .AsNoTracking()
                    .Where(s => s.SectionKey == sectionKey)
                    .Select(s => (long?)s.Version)
                    .FirstOrDefaultAsync(ct) ?? 0L;

                if (authoritativeVersion == cached.Version)
                {
                    return cached;
                }

                cache.InvalidateSection(sectionKey);
            }
            else
            {
                return cached;
            }
        }

        var loaded = await LoadSectionSnapshotFromDatabaseAsync(sectionKey, ct);
        cache.SetSection(sectionKey, loaded);
        return loaded;
    }

    private async Task<CachedSectionSnapshot> LoadSectionSnapshotFromDatabaseAsync(string sectionKey, CancellationToken ct)
    {
        var sectionRow = await context.PlatformSettingSections
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.SectionKey == sectionKey, ct);

        var entryRows = await context.PlatformSettingEntries
            .AsNoTracking()
            .Where(e => e.SectionKey == sectionKey)
            .ToListAsync(ct);

        var overrides = entryRows.ToDictionary(
            e => e.SettingKey,
            e => new CachedSettingOverride(e.SettingKey, e.SerializedValue, e.UpdatedAtUtc, e.UpdatedByDisplayName),
            StringComparer.OrdinalIgnoreCase);

        return new CachedSectionSnapshot(
            SectionKey: sectionKey,
            Version: sectionRow?.Version ?? 0L,
            ConcurrencyStamp: sectionRow?.ConcurrencyStamp ?? InitialConcurrencyStamp,
            UpdatedAtUtc: sectionRow?.UpdatedAtUtc,
            UpdatedByDisplayName: sectionRow?.UpdatedByDisplayName,
            Overrides: overrides);
    }

    private void ValidateConcurrencyStamp(string currentStamp, string? expectedStamp)
    {
        if (string.IsNullOrWhiteSpace(expectedStamp))
        {
            throw AppException.Validation("ExpectedConcurrencyStamp", localizer["Validation.ConcurrencyStampRequired"]);
        }

        if (!string.Equals(currentStamp, expectedStamp.Trim(), StringComparison.Ordinal))
        {
            throw AppException.Conflict(localizer["Errors.ConcurrencyConflict"]);
        }
    }

    private PlatformSettingSectionDetailDto BuildSectionDetailDto(
        PlatformSettingSectionDefinition section,
        CachedSectionSnapshot snapshot,
        bool canManage,
        bool canRestoreDefaults)
    {
        var defs = registry.GetSettingsForSection(section.Key);
        var items = defs.Select(def =>
        {
            var hasOverride = snapshot.Overrides.TryGetValue(def.Key, out var ov);
            var rawDefault = def.IsSensitive ? null : def.DefaultValue;
            var rawEffective = def.IsSensitive
                ? (hasOverride ? "[REDACTED]" : null)
                : (hasOverride ? ov!.SerializedValue : def.DefaultValue);

            return new PlatformSettingItemDto(
                Key: def.Key,
                SectionKey: def.SectionKey,
                ValueType: def.ValueType.ToString(),
                DefaultValue: rawDefault,
                EffectiveValue: rawEffective,
                IsOverridden: hasOverride,
                IsEditable: def.IsEditable && canManage,
                IsPublic: def.IsPublic,
                IsSensitive: def.IsSensitive,
                Title: ResolveLocalized(def.TitleKey),
                Description: ResolveLocalized(def.DescriptionKey),
                RuntimeBehaviorKey: def.RuntimeBehaviorKey,
                Constraints: new PlatformSettingConstraintsDto(
                    def.ValidationRules.Required,
                    def.ValidationRules.MinLength,
                    def.ValidationRules.MaxLength,
                    def.ValidationRules.MinValue,
                    def.ValidationRules.MaxValue,
                    def.ValidationRules.AllowedValues,
                    def.ValidationRules.RequireHttpsUrl),
                UpdatedAtUtc: ov?.UpdatedAtUtc,
                UpdatedByDisplayName: ov?.UpdatedByDisplayName);
        }).ToList();

        return new PlatformSettingSectionDetailDto(
            SectionKey: section.Key,
            GroupKey: section.GroupKey,
            Title: ResolveLocalized(section.TitleKey),
            Description: ResolveLocalized(section.DescriptionKey),
            IconName: section.IconName,
            IsImplemented: section.IsImplemented,
            PlannedStep: section.PlannedStep,
            CanManage: canManage,
            CanRestoreDefaults: canRestoreDefaults,
            Version: snapshot.Version,
            ConcurrencyStamp: snapshot.ConcurrencyStamp,
            UpdatedAtUtc: snapshot.UpdatedAtUtc,
            UpdatedByDisplayName: snapshot.UpdatedByDisplayName,
            Settings: items);
    }

    private async Task<string?> ResolveActorDisplayNameAsync(string? actorUserId, string? explicitDisplayName, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(explicitDisplayName))
        {
            return explicitDisplayName.Trim();
        }

        if (string.IsNullOrWhiteSpace(actorUserId))
        {
            return null;
        }

        return await context.ApplicationUsers
            .AsNoTracking()
            .Where(u => u.Id == actorUserId)
            .Select(u => u.FullName ?? u.Email)
            .FirstOrDefaultAsync(ct);
    }

    private async Task CleanupPromotedAssetsOnFailureAsync(IEnumerable<string> promotedAssets, CancellationToken ct)
    {
        if (brandingAssetStorage is null)
        {
            return;
        }

        foreach (var assetId in promotedAssets)
        {
            await brandingAssetStorage.DeleteActiveAssetIfExistsAsync(assetId, ct);
        }
    }

    private static bool TryGetBrandingAssetKind(string settingKey, out BrandingAssetKind kind)
    {
        if (string.Equals(settingKey, GeneralSettingKeys.LightLogoAsset, StringComparison.OrdinalIgnoreCase))
        {
            kind = BrandingAssetKind.LightLogo;
            return true;
        }

        if (string.Equals(settingKey, GeneralSettingKeys.DarkLogoAsset, StringComparison.OrdinalIgnoreCase))
        {
            kind = BrandingAssetKind.DarkLogo;
            return true;
        }

        if (string.Equals(settingKey, GeneralSettingKeys.FaviconAsset, StringComparison.OrdinalIgnoreCase))
        {
            kind = BrandingAssetKind.Favicon;
            return true;
        }

        kind = default;
        return false;
    }

    private string ResolveLocalized(string key)
    {
        var value = localizer[key];
        return value.ResourceNotFound ? key : value.Value;
    }
}
