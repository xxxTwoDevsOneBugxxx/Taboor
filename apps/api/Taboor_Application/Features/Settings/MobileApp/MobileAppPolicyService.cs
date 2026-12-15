using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities.Settings;

namespace Taboor_Application.Features.Settings.MobileApp;

public sealed record MobileAppReleasePolicyDto(
    Guid Id,
    MobilePlatform Platform,
    string LatestVersion,
    string MinimumSupportedVersion,
    int? BuildNumber,
    MobileUpdatePolicyType UpdatePolicy,
    string StoreUrl,
    string ReleaseNotesEn,
    string ReleaseNotesAr,
    string UpdateMessageEn,
    string UpdateMessageAr,
    MobileReleasePolicyStatus Status,
    DateTime? ScheduledAtUtc,
    DateTime? ActivatedAtUtc,
    DateTime? CanceledAtUtc,
    bool StoreAvailabilityConfirmed,
    string? StoreConfirmedByDisplayName,
    DateTime? StoreConfirmedAtUtc,
    string? CreatedByDisplayName,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    string ConcurrencyStamp);

public sealed record MobileAppPlatformOverviewDto(
    MobilePlatform Platform,
    MobileAppReleasePolicyDto? EffectiveActivePolicy,
    IReadOnlyList<MobileAppReleasePolicyDto> History,
    string SchedulingGuaranteeNotice,
    string StoreWorkflowNotice);

public sealed record PublicMobileAppConfigDto(
    MobilePlatform Platform,
    bool HasActivePolicy,
    string? LatestVersion,
    string? MinimumSupportedVersion,
    int? BuildNumber,
    MobileUpdatePolicyType? UpdatePolicy,
    string? StoreUrl,
    string? ReleaseNotesEn,
    string? ReleaseNotesAr,
    string? UpdateMessageEn,
    string? UpdateMessageAr,
    bool? UpdateAvailable,
    bool? UpdateRequired);

public sealed record CreateMobileReleasePolicyRequest(
    MobilePlatform Platform,
    string LatestVersion,
    string MinimumSupportedVersion,
    int? BuildNumber,
    MobileUpdatePolicyType UpdatePolicy,
    string StoreUrl,
    string? ReleaseNotesEn,
    string? ReleaseNotesAr,
    string? UpdateMessageEn,
    string? UpdateMessageAr,
    bool StoreAvailabilityConfirmed);

public sealed record MobilePolicyActionRequest(
    bool StoreAvailabilityConfirmed,
    string? ExpectedConcurrencyStamp);

public sealed record ScheduleMobilePolicyRequest(
    DateTime ScheduledAtUtc,
    bool StoreAvailabilityConfirmed,
    string? ExpectedConcurrencyStamp);

public interface IMobileAppPolicyService
{
    Task<MobileAppPlatformOverviewDto> GetPlatformOverviewAsync(MobilePlatform platform, CancellationToken ct = default);
    Task<MobileAppReleasePolicyDto> CreateDraftAsync(
        CreateMobileReleasePolicyRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);
    Task<MobileAppReleasePolicyDto> ActivateAsync(
        Guid id,
        MobilePolicyActionRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);
    Task<MobileAppReleasePolicyDto> ScheduleAsync(
        Guid id,
        ScheduleMobilePolicyRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);
    Task<MobileAppReleasePolicyDto> CancelAsync(
        Guid id,
        string? expectedConcurrencyStamp,
        string? actorUserId,
        CancellationToken ct = default);
    Task<PublicMobileAppConfigDto> GetPublicConfigAsync(
        MobilePlatform platform,
        string? currentVersion,
        CancellationToken ct = default);
    Task<int> ProcessScheduledPoliciesAsync(CancellationToken ct = default);
}

public sealed class MobileAppPolicyService(
    IApplicationDbContext context,
    IAuditLogService auditLogService,
    IStringLocalizer<SettingsResources> localizer) : IMobileAppPolicyService
{
    public async Task<MobileAppPlatformOverviewDto> GetPlatformOverviewAsync(
        MobilePlatform platform,
        CancellationToken ct = default)
    {
        var policies = await context.MobileAppReleasePolicies
            .AsNoTracking()
            .Where(p => p.Platform == platform)
            .OrderByDescending(p => p.CreatedAtUtc)
            .Take(30)
            .ToListAsync(ct);

        var utcNow = DateTime.UtcNow;
        var effective = ResolveEffectiveActive(policies, utcNow);

        return new MobileAppPlatformOverviewDto(
            platform,
            effective is null ? null : ToDto(effective),
            policies.Select(ToDto).ToList(),
            localizer["MobileApp.SchedulingNotice"].Value,
            localizer["MobileApp.StoreWorkflowNotice"].Value);
    }

    public async Task<MobileAppReleasePolicyDto> CreateDraftAsync(
        CreateMobileReleasePolicyRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        ValidateCreateRequest(request);

        var latestParsed = ParseSemVer(request.LatestVersion)!;
        var currentActive = await GetLatestActiveForPlatformAsync(request.Platform, ct);
        if (currentActive is not null)
        {
            var currentLatest = ParseSemVer(currentActive.LatestVersion);
            if (currentLatest is not null && latestParsed < currentLatest)
            {
                throw FieldValidation("latestVersion", localizer["MobileApp.Validation.CannotDowngrade"]);
            }
        }

        var entity = MobileAppReleasePolicy.Create(
            request.Platform,
            request.LatestVersion,
            request.MinimumSupportedVersion,
            request.BuildNumber,
            request.UpdatePolicy,
            request.StoreUrl,
            request.ReleaseNotesEn,
            request.ReleaseNotesAr,
            request.UpdateMessageEn,
            request.UpdateMessageAr,
            request.StoreAvailabilityConfirmed,
            actorUserId,
            actorDisplayName);

        context.MobileAppReleasePolicies.Add(entity);
        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "MobileApp.PolicyDraftCreated",
            EntityType: "MobileAppReleasePolicy",
            EntityId: entity.Id.ToString(),
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?>
            {
                ["platform"] = entity.Platform.ToString(),
                ["latestVersion"] = entity.LatestVersion,
                ["minimumSupportedVersion"] = entity.MinimumSupportedVersion,
                ["updatePolicy"] = entity.UpdatePolicy.ToString()
            },
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: $"{entity.Platform} {entity.LatestVersion}"),
            saveChanges: false,
            ct: ct);
        await context.SaveChangesAsync(ct);

        return ToDto(entity);
    }

    public async Task<MobileAppReleasePolicyDto> ActivateAsync(
        Guid id,
        MobilePolicyActionRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var entity = await context.MobileAppReleasePolicies.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw AppException.NotFound(localizer["MobileApp.NotFound"]);

        if (string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) ||
            !string.Equals(entity.ConcurrencyStamp, request.ExpectedConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
        }

        if (entity.Status is MobileReleasePolicyStatus.Canceled or MobileReleasePolicyStatus.Superseded)
        {
            throw FieldValidation("Status", localizer["MobileApp.Validation.InvalidStatusTransition"]);
        }

        if (!entity.StoreAvailabilityConfirmed && !request.StoreAvailabilityConfirmed)
        {
            throw FieldValidation("storeAvailabilityConfirmed", localizer["MobileApp.Validation.StoreConfirmationRequired"]);
        }

        var utcNow = DateTime.UtcNow;
        var currentActive = await context.MobileAppReleasePolicies
            .Where(p => p.Platform == entity.Platform && p.Status == MobileReleasePolicyStatus.Active && p.Id != entity.Id)
            .ToListAsync(ct);

        var newVer = ParseSemVer(entity.LatestVersion)!;
        foreach (var prev in currentActive)
        {
            var prevVer = ParseSemVer(prev.LatestVersion);
            if (prevVer is not null && newVer < prevVer)
            {
                throw FieldValidation("latestVersion", localizer["MobileApp.Validation.CannotDowngrade"]);
            }
            prev.Supersede(utcNow);
        }

        entity.Activate(utcNow, actorUserId, actorDisplayName);
        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "MobileApp.PolicyActivated",
            EntityType: "MobileAppReleasePolicy",
            EntityId: entity.Id.ToString(),
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?>
            {
                ["platform"] = entity.Platform.ToString(),
                ["latestVersion"] = entity.LatestVersion,
                ["storeConfirmedBy"] = actorDisplayName
            },
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: $"{entity.Platform} {entity.LatestVersion}"),
            saveChanges: false,
            ct: ct);
        await context.SaveChangesAsync(ct);

        return ToDto(entity);
    }

    public async Task<MobileAppReleasePolicyDto> ScheduleAsync(
        Guid id,
        ScheduleMobilePolicyRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var entity = await context.MobileAppReleasePolicies.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw AppException.NotFound(localizer["MobileApp.NotFound"]);

        if (string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) ||
            !string.Equals(entity.ConcurrencyStamp, request.ExpectedConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
        }

        if (entity.Status is not (MobileReleasePolicyStatus.Draft or MobileReleasePolicyStatus.Scheduled))
        {
            throw FieldValidation("Status", localizer["MobileApp.Validation.InvalidStatusTransition"]);
        }

        if (!entity.StoreAvailabilityConfirmed && !request.StoreAvailabilityConfirmed)
        {
            throw FieldValidation("storeAvailabilityConfirmed", localizer["MobileApp.Validation.StoreConfirmationRequired"]);
        }

        if (request.ScheduledAtUtc <= DateTime.UtcNow.AddMinutes(-1))
        {
            throw FieldValidation("scheduledAtUtc", localizer["MobileApp.Validation.ScheduleMustBeFuture"]);
        }

        entity.Schedule(request.ScheduledAtUtc, actorUserId, actorDisplayName);
        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "MobileApp.PolicyScheduled",
            EntityType: "MobileAppReleasePolicy",
            EntityId: entity.Id.ToString(),
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?>
            {
                ["platform"] = entity.Platform.ToString(),
                ["scheduledAtUtc"] = request.ScheduledAtUtc
            },
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: $"{entity.Platform} {entity.LatestVersion}"),
            saveChanges: false,
            ct: ct);
        await context.SaveChangesAsync(ct);

        return ToDto(entity);
    }

    public async Task<MobileAppReleasePolicyDto> CancelAsync(
        Guid id,
        string? expectedConcurrencyStamp,
        string? actorUserId,
        CancellationToken ct = default)
    {
        var entity = await context.MobileAppReleasePolicies.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw AppException.NotFound(localizer["MobileApp.NotFound"]);

        if (string.IsNullOrWhiteSpace(expectedConcurrencyStamp) ||
            !string.Equals(entity.ConcurrencyStamp, expectedConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
        }

        entity.Cancel(DateTime.UtcNow);
        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "MobileApp.PolicyCanceled",
            EntityType: "MobileAppReleasePolicy",
            EntityId: entity.Id.ToString(),
            ActorUserIdOverride: actorUserId,
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: $"{entity.Platform} {entity.LatestVersion}"),
            saveChanges: false,
            ct: ct);
        await context.SaveChangesAsync(ct);

        return ToDto(entity);
    }

    public async Task<PublicMobileAppConfigDto> GetPublicConfigAsync(
        MobilePlatform platform,
        string? currentVersion,
        CancellationToken ct = default)
    {
        var candidates = await context.MobileAppReleasePolicies
            .AsNoTracking()
            .Where(p => p.Platform == platform &&
                        (p.Status == MobileReleasePolicyStatus.Active || p.Status == MobileReleasePolicyStatus.Scheduled))
            .OrderByDescending(p => p.CreatedAtUtc)
            .ToListAsync(ct);

        var effective = ResolveEffectiveActive(candidates, DateTime.UtcNow);
        if (effective is null)
        {
            return new PublicMobileAppConfigDto(
                platform, HasActivePolicy: false, null, null, null, null, null, null, null, null, null, null, null);
        }

        bool? updateAvailable = null;
        bool? updateRequired = null;
        var clientVer = ParseSemVer(currentVersion);
        var latestVer = ParseSemVer(effective.LatestVersion);
        var minVer = ParseSemVer(effective.MinimumSupportedVersion);

        if (clientVer is not null && latestVer is not null && minVer is not null)
        {
            updateAvailable = clientVer < latestVer;
            updateRequired = clientVer < minVer ||
                             (effective.UpdatePolicy == MobileUpdatePolicyType.Mandatory && clientVer < latestVer);
        }

        return new PublicMobileAppConfigDto(
            platform,
            HasActivePolicy: true,
            effective.LatestVersion,
            effective.MinimumSupportedVersion,
            effective.BuildNumber,
            effective.UpdatePolicy,
            effective.StoreUrl,
            effective.ReleaseNotesEn,
            effective.ReleaseNotesAr,
            effective.UpdateMessageEn,
            effective.UpdateMessageAr,
            updateAvailable,
            updateRequired);
    }

    public async Task<int> ProcessScheduledPoliciesAsync(CancellationToken ct = default)
    {
        var utcNow = DateTime.UtcNow;
        var due = await context.MobileAppReleasePolicies
            .Where(p => p.Status == MobileReleasePolicyStatus.Scheduled &&
                        p.ScheduledAtUtc.HasValue &&
                        p.ScheduledAtUtc.Value <= utcNow &&
                        p.StoreAvailabilityConfirmed)
            .OrderBy(p => p.ScheduledAtUtc)
            .Take(10)
            .ToListAsync(ct);

        var count = 0;
        foreach (var policy in due)
        {
            var currentActive = await context.MobileAppReleasePolicies
                .Where(p => p.Platform == policy.Platform && p.Status == MobileReleasePolicyStatus.Active && p.Id != policy.Id)
                .ToListAsync(ct);
            foreach (var prev in currentActive)
            {
                prev.Supersede(utcNow);
            }
            policy.Activate(utcNow, policy.StoreConfirmedByUserId, policy.StoreConfirmedByDisplayName);
            count++;
        }

        if (count > 0)
        {
            await context.SaveChangesAsync(ct);
        }

        return count;
    }

    private async Task<MobileAppReleasePolicy?> GetLatestActiveForPlatformAsync(MobilePlatform platform, CancellationToken ct)
    {
        var candidates = await context.MobileAppReleasePolicies
            .AsNoTracking()
            .Where(p => p.Platform == platform &&
                        (p.Status == MobileReleasePolicyStatus.Active || p.Status == MobileReleasePolicyStatus.Scheduled))
            .ToListAsync(ct);
        return ResolveEffectiveActive(candidates, DateTime.UtcNow);
    }

    private static MobileAppReleasePolicy? ResolveEffectiveActive(
        IReadOnlyList<MobileAppReleasePolicy> candidates,
        DateTime utcNow)
    {
        // Request-time evaluation: a confirmed Scheduled policy whose ScheduledAtUtc <= utcNow takes precedence
        var dueScheduled = candidates
            .Where(p => p.Status == MobileReleasePolicyStatus.Scheduled &&
                        p.StoreAvailabilityConfirmed &&
                        p.ScheduledAtUtc.HasValue &&
                        p.ScheduledAtUtc.Value <= utcNow)
            .OrderByDescending(p => p.ScheduledAtUtc)
            .FirstOrDefault();

        if (dueScheduled is not null)
        {
            return dueScheduled;
        }

        return candidates
            .Where(p => p.Status == MobileReleasePolicyStatus.Active)
            .OrderByDescending(p => p.ActivatedAtUtc)
            .FirstOrDefault();
    }

    private void ValidateCreateRequest(CreateMobileReleasePolicyRequest request)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        var latest = ParseSemVer(request.LatestVersion);
        var min = ParseSemVer(request.MinimumSupportedVersion);

        if (latest is null)
            errors["latestVersion"] = [localizer["MobileApp.Validation.InvalidVersion"].Value];
        if (min is null)
            errors["minimumSupportedVersion"] = [localizer["MobileApp.Validation.InvalidVersion"].Value];
        if (latest is not null && min is not null && min > latest)
            errors["minimumSupportedVersion"] = [localizer["MobileApp.Validation.MinGreaterThanLatest"].Value];

        if (request.BuildNumber.HasValue && request.BuildNumber.Value <= 0)
            errors["buildNumber"] = [localizer["MobileApp.Validation.InvalidBuildNumber"].Value];

        if (!Uri.TryCreate(request.StoreUrl?.Trim(), UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            errors["storeUrl"] = [localizer["MobileApp.Validation.InvalidStoreUrl"].Value];
        }

        if (errors.Count > 0)
        {
            throw new AppException(errors, "MOBILE_POLICY_VALIDATION_FAILED");
        }
    }

    public static Version? ParseSemVer(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var clean = raw.Trim().Split('-')[0];
        var parts = clean.Split('.');
        if (parts.Length < 2 || parts.Length > 3) return null;
        if (!int.TryParse(parts[0], out var major) || major < 0) return null;
        if (!int.TryParse(parts[1], out var minor) || minor < 0) return null;
        var patch = 0;
        if (parts.Length == 3 && (!int.TryParse(parts[2], out patch) || patch < 0)) return null;
        return new Version(major, minor, patch);
    }

    private static MobileAppReleasePolicyDto ToDto(MobileAppReleasePolicy p) =>
        new(
            p.Id,
            p.Platform,
            p.LatestVersion,
            p.MinimumSupportedVersion,
            p.BuildNumber,
            p.UpdatePolicy,
            p.StoreUrl,
            p.ReleaseNotesEn,
            p.ReleaseNotesAr,
            p.UpdateMessageEn,
            p.UpdateMessageAr,
            p.Status,
            p.ScheduledAtUtc,
            p.ActivatedAtUtc,
            p.CanceledAtUtc,
            p.StoreAvailabilityConfirmed,
            p.StoreConfirmedByDisplayName,
            p.StoreConfirmedAtUtc,
            p.CreatedByDisplayName,
            p.CreatedAtUtc,
            p.UpdatedAtUtc,
            p.ConcurrencyStamp);

    private static AppException FieldValidation(string field, string message)
        => new(new Dictionary<string, string[]> { [field] = [message] }, "MOBILE_APP_VALIDATION_FAILED");
}
