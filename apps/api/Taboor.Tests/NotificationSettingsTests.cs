using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.Notifications;
using Taboor_Application.Features.Support.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Notifications;
using Taboor_Domain.Entities.Support;
using Xunit;

namespace Taboor.Tests;

public class NotificationSettingsTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed class CapturingEmailSender : IEmailSender
    {
        public ConcurrentBag<(string Email, string Subject)> Sent { get; } = [];

        public Task SendEmailAsync(string email, string subject, string htmlMessage, string? plainTextMessage = null)
        {
            Sent.Add((email, subject));
            return Task.CompletedTask;
        }
    }

    private readonly TaboorApiFactory _factory;

    public NotificationSettingsTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    private (WebApplicationFactory<Program> Factory, CapturingEmailSender EmailCapture) CreateNotificationFactory()
    {
        var capture = new CapturingEmailSender();
        var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["GoogleSMTP:Host"] = "smtp.test.local",
                    ["GoogleSMTP:Port"] = "587",
                    ["GoogleSMTP:Username"] = "mailer@taboor.local",
                    ["GoogleSMTP:Password"] = "test-password"
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(capture);
            });
        });
        return (factory, capture);
    }

    private static async Task<string> EnsureUserWithPermissionsAsync(
        WebApplicationFactory<Program> factory,
        string email,
        params string[] permissions)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var roleName = $"NotifRole_{Guid.NewGuid():N}";
        var role = ApplicationRole.CreateCustom(roleName, "Notification settings test role");
        await roleManager.CreateAsync(role);
        foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
        }

        var existing = await userManager.FindByEmailAsync(email);
        if (existing is null)
        {
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Notif User",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            await userManager.CreateAsync(user, "Test@1234");
            await userManager.AddToRoleAsync(user, roleName);
            return user.Id;
        }

        await userManager.AddToRoleAsync(existing, roleName);
        return existing.Id;
    }

    private async Task<HttpClient> CreateClientAsync(WebApplicationFactory<Program> factory, string email)
    {
        var client = factory.CreateClient();
        var jwt = await _factory.GenerateJwtForEmailAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    [Fact]
    public async Task Notification_Settings_Authorization_Validation_Mandatory_Protection_And_Retry_Suppression_Work()
    {
        var (factory, capture) = CreateNotificationFactory();
        var viewerEmail = $"notif-viewer-{Guid.NewGuid():N}@taboor.local";
        var adminEmail = $"notif-admin-{Guid.NewGuid():N}@taboor.local";
        var recipientEmail = $"notif-rec-{Guid.NewGuid():N}@taboor.local";

        await EnsureUserWithPermissionsAsync(
            factory,
            viewerEmail,
            Permissions.Settings.View,
            Permissions.Settings.Notifications.View);

        await EnsureUserWithPermissionsAsync(
            factory,
            adminEmail,
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.RestoreDefaults,
            Permissions.Settings.Notifications.View,
            Permissions.Settings.Notifications.Manage,
            Permissions.Settings.Notifications.RestoreDefaults);

        var recipientUserId = await EnsureUserWithPermissionsAsync(factory, recipientEmail);

        var viewerClient = await CreateClientAsync(factory, viewerEmail);
        var adminClient = await CreateClientAsync(factory, adminEmail);

        // 1. Viewer can read status & section, but cannot update (403)
        var statusRes = await viewerClient.GetAsync("/api/platform/settings/notifications/status");
        Assert.Equal(HttpStatusCode.OK, statusRes.StatusCode);
        var status = (await statusRes.Content.ReadFromJsonAsync<ApiResponse<NotificationSettingsStatusDto>>(JsonOptions))!.Data!;
        Assert.False(status.PushAvailable);
        Assert.Contains(status.Events, e => e.EventType == NotificationEventTypes.SecurityNewSession && e.IsMandatory);
        Assert.Contains(status.Events, e => e.EventType == NotificationEventTypes.SupportTicketCreated && !e.IsMandatory);

        var viewerPut = await viewerClient.PutAsJsonAsync(
            "/api/platform/settings/sections/notifications",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?> { [NotificationSettingKeys.EmailEnabled] = "false" },
                "initial",
                "Try mutate"));
        Assert.Equal(HttpStatusCode.Forbidden, viewerPut.StatusCode);

        // 2. Reject disabling mandatory security event or unknown event type (400)
        var detail = (await (await adminClient.GetAsync("/api/platform/settings/sections/notifications"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

        var invalidMandatory = await adminClient.PutAsJsonAsync(
            "/api/platform/settings/sections/notifications",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    [NotificationSettingKeys.EventPoliciesJson] = JsonSerializer.Serialize(new Dictionary<string, object>
                    {
                        [NotificationEventTypes.SecurityPasswordChanged] = new { inAppEnabled = false, emailEnabled = false }
                    })
                },
                detail.ConcurrencyStamp,
                "Try disable mandatory"));
        Assert.Equal(HttpStatusCode.BadRequest, invalidMandatory.StatusCode);

        var invalidUnknown = await adminClient.PutAsJsonAsync(
            "/api/platform/settings/sections/notifications",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    [NotificationSettingKeys.EventPoliciesJson] = JsonSerializer.Serialize(new Dictionary<string, object>
                    {
                        ["fictional.event"] = new { inAppEnabled = false, emailEnabled = false }
                    })
                },
                detail.ConcurrencyStamp,
                "Try unknown"));
        Assert.Equal(HttpStatusCode.BadRequest, invalidUnknown.StatusCode);

        // 3. Queue a pending retry email for an optional support event, then disable global email before retry -> Suppressed (not Failed, no second send)
        Guid pendingNotifId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var notif = PlatformNotification.Create(
                recipientUserId,
                NotificationEventTypes.SupportTicketCreated,
                "Ticket #1",
                "تذكرة #1",
                "Body",
                "النص",
                "Support");
            db.PlatformNotifications.Add(notif);
            var log = NotificationDeliveryLog.CreatePending(notif.Id, NotificationChannel.Email);
            log.MarkFailed("Transient SMTP error", DateTime.UtcNow.AddMinutes(-10), TimeSpan.FromMinutes(1));
            db.NotificationDeliveryLogs.Add(log);
            await db.SaveChangesAsync();
            pendingNotifId = notif.Id;
        }

        // Disable optional email globally
        var disableEmailRes = await adminClient.PutAsJsonAsync(
            "/api/platform/settings/sections/notifications",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    [NotificationSettingKeys.InAppEnabled] = "true",
                    [NotificationSettingKeys.EmailEnabled] = "false",
                    [NotificationSettingKeys.EventPoliciesJson] = "{}"
                },
                detail.ConcurrencyStamp,
                "Disable optional email"));
        Assert.Equal(HttpStatusCode.OK, disableEmailRes.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var notifService = scope.ServiceProvider.GetRequiredService<INotificationService>();
            await notifService.ProcessPendingDeliveriesAsync();

            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var updatedLog = await db.NotificationDeliveryLogs.AsNoTracking()
                .SingleAsync(l => l.NotificationId == pendingNotifId && l.Channel == NotificationChannel.Email);
            Assert.Equal(NotificationDeliveryStatus.Suppressed, updatedLog.Status);
            Assert.Equal(1, updatedLog.AttemptCount);
            Assert.Contains("PolicySuppressed", updatedLog.LastError);

            // Mandatory security alert MUST still send both InApp & Email even when global optional InApp & Email are disabled
            var secSentBefore = capture.Sent.Count;
            var secNotif = await notifService.NotifyAsync(new NotificationDispatchRequest(
                recipientUserId,
                NotificationEventTypes.SecurityPasswordChanged,
                "Password Updated",
                "تم تحديث كلمة المرور",
                "Your password changed.",
                "تم تغيير كلمة المرور.",
                "Security",
                SendEmail: true));
            Assert.NotNull(secNotif);
            Assert.True(capture.Sent.Count > secSentBefore);
        }

        // 4. Restore defaults
        var updatedDetail = (await (await adminClient.GetAsync("/api/platform/settings/sections/notifications"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        var resetRes = await adminClient.PostAsJsonAsync(
            "/api/platform/settings/sections/notifications/reset",
            new ResetPlatformSettingSectionRequest(null, updatedDetail.ConcurrencyStamp, "Restore notification defaults"));
        Assert.Equal(HttpStatusCode.OK, resetRes.StatusCode);

        // 5. Invalid JSON in EventPoliciesJson -> 400; valid event override + user opt-out precedence
        var afterReset = (await resetRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        var badJsonRes = await adminClient.PutAsJsonAsync(
            "/api/platform/settings/sections/notifications",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    [NotificationSettingKeys.EventPoliciesJson] = "{not-valid-json"
                },
                afterReset.ConcurrencyStamp,
                "Invalid JSON"));
        Assert.Equal(HttpStatusCode.BadRequest, badJsonRes.StatusCode);

        var disableSupportRes = await adminClient.PutAsJsonAsync(
            "/api/platform/settings/sections/notifications",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    [NotificationSettingKeys.InAppEnabled] = "true",
                    [NotificationSettingKeys.EmailEnabled] = "true",
                    [NotificationSettingKeys.EventPoliciesJson] = JsonSerializer.Serialize(new Dictionary<string, object>
                    {
                        [NotificationEventTypes.SupportTicketCreated] = new { inAppEnabled = false, emailEnabled = false }
                    })
                },
                afterReset.ConcurrencyStamp,
                "Disable optional support event"));
        Assert.Equal(HttpStatusCode.OK, disableSupportRes.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var policySvc = scope.ServiceProvider.GetRequiredService<INotificationPolicyService>();
            var evalSup = await policySvc.EvaluateDispatchAsync(NotificationEventTypes.SupportTicketCreated, true, null, null);
            Assert.False(evalSup.InAppAllowed);
            Assert.False(evalSup.EmailAllowed);

            var evalUnknown = await policySvc.EvaluateDispatchAsync("unknown.event", true, null, null);
            Assert.False(evalUnknown.IsMandatory);
        }
    }
}
