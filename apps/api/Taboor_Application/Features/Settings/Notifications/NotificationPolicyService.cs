using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Domain.Entities.Notifications;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Settings.Notifications;

public sealed record NotificationDispatchDecision(
    bool InAppAllowed,
    bool EmailAllowed,
    string InAppReasonCode,
    string EmailReasonCode,
    bool IsMandatory);

public sealed record NotificationChannelStatusDto(
    bool Supported,
    bool Enabled,
    bool EffectiveAvailable,
    string ReasonCode,
    string ReasonLabel);

public sealed record NotificationEventStatusDto(
    string EventType,
    string Category,
    string Title,
    string Description,
    string Producer,
    string Audience,
    bool IsMandatory,
    bool ConfiguredInAppEnabled,
    bool ConfiguredEmailEnabled,
    NotificationChannelStatusDto InApp,
    NotificationChannelStatusDto Email,
    NotificationChannelStatusDto Push);

public sealed record NotificationSettingsStatusDto(
    bool GlobalInAppEnabled,
    bool GlobalEmailEnabled,
    bool SmtpConfigured,
    bool PushAvailable,
    string PushStatusReason,
    IReadOnlyList<string> MandatoryOperationalFlows,
    IReadOnlyList<NotificationEventStatusDto> Events);

public interface INotificationPolicyService
{
    Task<NotificationDispatchDecision> EvaluateDispatchAsync(
        string eventType,
        bool requestedEmail,
        NotificationPreference? userPreference,
        SupportSettings? supportSettings,
        CancellationToken ct = default);

    Task<NotificationSettingsStatusDto> GetAdminStatusAsync(CancellationToken ct = default);
}

public sealed class NotificationPolicyService(
    IPlatformSettingsService platformSettingsService,
    IConfiguration configuration,
    IStringLocalizer<SettingsResources> localizer) : INotificationPolicyService
{
    public async Task<NotificationDispatchDecision> EvaluateDispatchAsync(
        string eventType,
        bool requestedEmail,
        NotificationPreference? userPreference,
        SupportSettings? supportSettings,
        CancellationToken ct = default)
    {
        var def = NotificationEventRegistry.Find(eventType);
        var settings = await platformSettingsService.GetSectionModelAsync(
            PlatformSettingsSections.Notifications,
            NotificationPlatformSettings.FromMap,
            ct);

        if (def?.IsMandatory == true)
        {
            var smtpConfigured = IsSmtpConfigured();
            return new NotificationDispatchDecision(
                InAppAllowed: true,
                EmailAllowed: requestedEmail && smtpConfigured,
                InAppReasonCode: "Mandatory",
                EmailReasonCode: !requestedEmail
                    ? "NotRequested"
                    : smtpConfigured ? "Mandatory" : "SmtpNotConfigured",
                IsMandatory: true);
        }

        var isSupportEvent = eventType.StartsWith("support.", StringComparison.OrdinalIgnoreCase);
        NotificationEventPolicyOverride? eventOverride = null;
        var hasOverride = def is not null && settings.EventPolicies.TryGetValue(def.EventType, out eventOverride);
        var eventInApp = !hasOverride || eventOverride!.InAppEnabled;
        var eventEmail = !hasOverride || eventOverride!.EmailEnabled;

        var inAppAllowed = settings.InAppEnabled &&
                           eventInApp &&
                           (!isSupportEvent || (supportSettings?.InAppNotificationsEnabled ?? true)) &&
                           (userPreference?.InAppEnabled ?? true);

        var inAppReason = !settings.InAppEnabled
            ? "GlobalChannelDisabled"
            : !eventInApp
                ? "EventChannelDisabled"
                : isSupportEvent && supportSettings is { InAppNotificationsEnabled: false }
                    ? "SupportSettingsDisabled"
                    : userPreference is { InAppEnabled: false }
                        ? "UserPreferenceDisabled"
                        : "Enabled";

        var smtpOk = IsSmtpConfigured();
        var emailAllowed = requestedEmail &&
                           smtpOk &&
                           settings.EmailEnabled &&
                           eventEmail &&
                           (!isSupportEvent || (supportSettings?.EmailNotificationsEnabled ?? true)) &&
                           (userPreference?.EmailEnabled ?? true);

        var emailReason = !requestedEmail
            ? "NotRequested"
            : !smtpOk
                ? "SmtpNotConfigured"
                : !settings.EmailEnabled
                    ? "GlobalChannelDisabled"
                    : !eventEmail
                        ? "EventChannelDisabled"
                        : isSupportEvent && supportSettings is { EmailNotificationsEnabled: false }
                            ? "SupportSettingsDisabled"
                            : userPreference is { EmailEnabled: false }
                                ? "UserPreferenceDisabled"
                                : "Enabled";

        return new NotificationDispatchDecision(
            inAppAllowed,
            emailAllowed,
            inAppReason,
            emailReason,
            IsMandatory: false);
    }

    public async Task<NotificationSettingsStatusDto> GetAdminStatusAsync(CancellationToken ct = default)
    {
        var settings = await platformSettingsService.GetSectionModelAsync(
            PlatformSettingsSections.Notifications,
            NotificationPlatformSettings.FromMap,
            ct);
        var smtpConfigured = IsSmtpConfigured();

        var events = new List<NotificationEventStatusDto>(NotificationEventRegistry.All.Count);
        foreach (var def in NotificationEventRegistry.All)
        {
            var hasOverride = settings.EventPolicies.TryGetValue(def.EventType, out var ov);
            var cfgInApp = def.IsMandatory || !hasOverride || ov!.InAppEnabled;
            var cfgEmail = def.IsMandatory || !hasOverride || ov!.EmailEnabled;

            NotificationChannelStatusDto inAppStatus;
            NotificationChannelStatusDto emailStatus;

            if (def.IsMandatory)
            {
                inAppStatus = new(true, true, true, "Mandatory", localizer["Notifications.Reason.Mandatory"].Value);
                emailStatus = smtpConfigured
                    ? new(true, true, true, "Mandatory", localizer["Notifications.Reason.Mandatory"].Value)
                    : new(true, true, false, "SmtpNotConfigured", localizer["Notifications.Reason.SmtpNotConfigured"].Value);
            }
            else
            {
                var effInApp = settings.InAppEnabled && cfgInApp;
                var inAppCode = !settings.InAppEnabled
                    ? "GlobalChannelDisabled"
                    : !cfgInApp
                        ? "EventChannelDisabled"
                        : "Enabled";
                inAppStatus = new(
                    def.SupportsInApp,
                    cfgInApp,
                    effInApp,
                    inAppCode,
                    localizer[$"Notifications.Reason.{inAppCode}"].Value);

                var effEmail = smtpConfigured && settings.EmailEnabled && cfgEmail;
                var emailCode = !smtpConfigured
                    ? "SmtpNotConfigured"
                    : !settings.EmailEnabled
                        ? "GlobalChannelDisabled"
                        : !cfgEmail
                            ? "EventChannelDisabled"
                            : "Enabled";
                emailStatus = new(
                    def.SupportsEmail,
                    cfgEmail,
                    effEmail,
                    emailCode,
                    localizer[$"Notifications.Reason.{emailCode}"].Value);
            }

            var pushStatus = new NotificationChannelStatusDto(
                Supported: false,
                Enabled: false,
                EffectiveAvailable: false,
                ReasonCode: "PushDeferred",
                ReasonLabel: localizer["Notifications.Reason.PushDeferred"].Value);

            events.Add(new NotificationEventStatusDto(
                def.EventType,
                def.Category,
                localizer[def.TitleKey].Value,
                localizer[def.DescriptionKey].Value,
                localizer[def.ProducerKey].Value,
                localizer[def.AudienceKey].Value,
                def.IsMandatory,
                cfgInApp,
                cfgEmail,
                inAppStatus,
                emailStatus,
                pushStatus));
        }

        return new NotificationSettingsStatusDto(
            settings.InAppEnabled,
            settings.EmailEnabled,
            smtpConfigured,
            PushAvailable: false,
            PushStatusReason: localizer["Notifications.Reason.PushDeferred"].Value,
            MandatoryOperationalFlows:
            [
                localizer["Notifications.MandatoryFlow.Otp"].Value,
                localizer["Notifications.MandatoryFlow.PasswordRecovery"].Value,
                localizer["Notifications.MandatoryFlow.InvitationsAndEmailChange"].Value,
                localizer["Notifications.MandatoryFlow.SecurityAlerts"].Value,
            ],
            Events: events);
    }

    private bool IsSmtpConfigured()
    {
        var host = configuration["GoogleSMTP:Host"];
        var port = configuration.GetValue<int>("GoogleSMTP:Port", 587);
        var username = configuration["GoogleSMTP:Username"];
        var password = configuration["GoogleSMTP:Password"];
        return (!string.IsNullOrWhiteSpace(host) || !string.IsNullOrWhiteSpace(username)) &&
               port > 0 &&
               !string.IsNullOrWhiteSpace(username) &&
               !string.IsNullOrWhiteSpace(password);
    }
}
