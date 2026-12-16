using System.Globalization;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Features.Settings.Services;

namespace Taboor_Application.Features.Settings.Maintenance;

public enum MaintenanceModeType
{
    None = 0,
    FullPublicService = 1,
    MobileOnly = 2,
    BusinessDashboardOnly = 3,
    ReadOnly = 4
}

public static class MaintenanceSettingKeys
{
    public const string Mode = "maintenance.mode";
    public const string ScheduledStartUtc = "maintenance.scheduledStartUtc";
    public const string ScheduledEndUtc = "maintenance.scheduledEndUtc";
    public const string MessageEn = "maintenance.messageEn";
    public const string MessageAr = "maintenance.messageAr";
    public const string Reason = "maintenance.reason";
    public const string NotifyBeforeMinutes = "maintenance.notifyBeforeMinutes";
}

public static class MaintenanceSettingsDefaults
{
    public const string Mode = nameof(MaintenanceModeType.None);
    public const string MessageEn = "Taboor is undergoing scheduled maintenance. Please check back shortly.";
    public const string MessageAr = "يخضع نظام طابور لصيانة مجدولة حالياً. يرجى المحاولة لاحقاً.";
    public const int NotifyBeforeMinutes = 0;
}

public sealed record EffectiveMaintenanceStatus(
    bool IsActive,
    MaintenanceModeType EffectiveMode,
    MaintenanceModeType ConfiguredMode,
    bool IsScheduledUpcoming,
    DateTime? ScheduledStartUtc,
    DateTime? ScheduledEndUtc,
    string MessageEn,
    string MessageAr,
    int? RetryAfterSeconds);

public sealed record MaintenancePlatformSettings(
    MaintenanceModeType Mode,
    DateTime? ScheduledStartUtc,
    DateTime? ScheduledEndUtc,
    string MessageEn,
    string MessageAr,
    string? Reason,
    int NotifyBeforeMinutes)
{
    public static MaintenancePlatformSettings FromMap(IReadOnlyDictionary<string, string?> values)
    {
        var modeRaw = values.GetValueOrDefault(MaintenanceSettingKeys.Mode);
        var mode = Enum.TryParse<MaintenanceModeType>(modeRaw, ignoreCase: true, out var parsedMode)
            ? parsedMode
            : MaintenanceModeType.None;

        var start = ParseUtc(values.GetValueOrDefault(MaintenanceSettingKeys.ScheduledStartUtc));
        var end = ParseUtc(values.GetValueOrDefault(MaintenanceSettingKeys.ScheduledEndUtc));

        var msgEn = values.GetValueOrDefault(MaintenanceSettingKeys.MessageEn);
        var msgAr = values.GetValueOrDefault(MaintenanceSettingKeys.MessageAr);
        var reason = values.GetValueOrDefault(MaintenanceSettingKeys.Reason);
        var notifyBefore = int.TryParse(values.GetValueOrDefault(MaintenanceSettingKeys.NotifyBeforeMinutes), out var n)
            ? Math.Clamp(n, 0, 1440)
            : 0;

        return new MaintenancePlatformSettings(
            mode,
            start,
            end,
            string.IsNullOrWhiteSpace(msgEn) ? MaintenanceSettingsDefaults.MessageEn : msgEn.Trim(),
            string.IsNullOrWhiteSpace(msgAr) ? MaintenanceSettingsDefaults.MessageAr : msgAr.Trim(),
            string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            notifyBefore);
    }

    public EffectiveMaintenanceStatus EvaluateEffectiveStatus(DateTime utcNow)
    {
        if (Mode == MaintenanceModeType.None)
        {
            return new EffectiveMaintenanceStatus(
                IsActive: false,
                EffectiveMode: MaintenanceModeType.None,
                ConfiguredMode: Mode,
                IsScheduledUpcoming: false,
                ScheduledStartUtc,
                ScheduledEndUtc,
                MessageEn,
                MessageAr,
                RetryAfterSeconds: null);
        }

        if (ScheduledEndUtc.HasValue && utcNow >= ScheduledEndUtc.Value)
        {
            return new EffectiveMaintenanceStatus(
                IsActive: false,
                EffectiveMode: MaintenanceModeType.None,
                ConfiguredMode: Mode,
                IsScheduledUpcoming: false,
                ScheduledStartUtc,
                ScheduledEndUtc,
                MessageEn,
                MessageAr,
                RetryAfterSeconds: null);
        }

        if (ScheduledStartUtc.HasValue && utcNow < ScheduledStartUtc.Value)
        {
            return new EffectiveMaintenanceStatus(
                IsActive: false,
                EffectiveMode: MaintenanceModeType.None,
                ConfiguredMode: Mode,
                IsScheduledUpcoming: true,
                ScheduledStartUtc,
                ScheduledEndUtc,
                MessageEn,
                MessageAr,
                RetryAfterSeconds: null);
        }

        int? retryAfter = null;
        if (ScheduledEndUtc.HasValue)
        {
            retryAfter = Math.Max(1, (int)Math.Ceiling((ScheduledEndUtc.Value - utcNow).TotalSeconds));
        }

        return new EffectiveMaintenanceStatus(
            IsActive: true,
            EffectiveMode: Mode,
            ConfiguredMode: Mode,
            IsScheduledUpcoming: false,
            ScheduledStartUtc,
            ScheduledEndUtc,
            MessageEn,
            MessageAr,
            retryAfter);
    }

    public static DateTime? ParseUtc(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return DateTime.TryParse(
            raw.Trim(),
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
            out var dt)
            ? dt.ToUniversalTime()
            : null;
    }
}

public interface IMaintenanceRuntimeService
{
    Task<EffectiveMaintenanceStatus> GetEffectiveStatusAsync(CancellationToken ct = default);
}

public sealed class MaintenanceRuntimeService(
    IPlatformSettingsService platformSettingsService) : IMaintenanceRuntimeService
{
    public async Task<EffectiveMaintenanceStatus> GetEffectiveStatusAsync(CancellationToken ct = default)
    {
        var settings = await platformSettingsService.GetSectionModelAsync(
            PlatformSettingsSections.Maintenance,
            MaintenancePlatformSettings.FromMap,
            ct);
        return settings.EvaluateEffectiveStatus(DateTime.UtcNow);
    }
}
