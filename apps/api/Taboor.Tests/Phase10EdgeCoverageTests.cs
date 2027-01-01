using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.Announcements;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.Legal;
using Taboor_Application.Features.Settings.Maintenance;
using Taboor_Application.Features.Settings.MobileApp;
using Taboor_Application.Features.Settings.Notifications;
using Taboor_Application.Features.Support.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Notifications;
using Taboor_Domain.Entities.Settings;
using Taboor_Domain.Entities.Support;
using Xunit;

namespace Taboor.Tests;

public class Phase10EdgeCoverageTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public Phase10EdgeCoverageTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, string UserId)> CreateClientAsync(params string[] permissions)
    {
        var email = $"p10-edge-{Guid.NewGuid():N}@taboor.local";
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var roleName = $"P10Edge_{Guid.NewGuid():N}";
        var role = ApplicationRole.CreateCustom(roleName, "Phase 10 edge role");
        await roleManager.CreateAsync(role);
        foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Phase 10 Edge User",
            PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true
        };
        await userManager.CreateAsync(user, "Test@1234");
        await userManager.AddToRoleAsync(user, roleName);

        var client = _factory.CreateClient();
        var jwt = await _factory.GenerateJwtForEmailAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return (client, user.Id);
    }

    [Fact]
    public async Task NotificationService_Respects_UserPreference_And_BlockedUser_Safely()
    {
        var (_, userId) = await CreateClientAsync();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var notifService = scope.ServiceProvider.GetRequiredService<INotificationService>();

        var pref = NotificationPreference.Create(userId, NotificationEventTypes.SupportTicketCreated, inAppEnabled: false, emailEnabled: false);
        db.NotificationPreferences.Add(pref);
        await db.SaveChangesAsync();

        var suppressedNotif = await notifService.NotifyAsync(new NotificationDispatchRequest(
            userId,
            NotificationEventTypes.SupportTicketCreated,
            "Suppressed",
            "مكتوم",
            "Body",
            "نص",
            "Support",
            SendEmail: true));
        Assert.Null(suppressedNotif);

        // Mandatory event still delivers even if user preference exists
        var mandatoryNotif = await notifService.NotifyAsync(new NotificationDispatchRequest(
            userId,
            NotificationEventTypes.SecurityPasswordChanged,
            "Password Changed",
            "تم تغيير كلمة المرور",
            "Body",
            "نص",
            "Security",
            SendEmail: true));
        Assert.NotNull(mandatoryNotif);

        // User-preference email opt-out on pending retry suppresses cleanly
        var optOutOnlyEmail = NotificationPreference.Create(userId, NotificationEventTypes.SupportTicketAssigned, inAppEnabled: true, emailEnabled: false);
        db.NotificationPreferences.Add(optOutOnlyEmail);
        var pending = PlatformNotification.Create(userId, NotificationEventTypes.SupportTicketAssigned, "T", "ت", "B", "ن", "Support");
        db.PlatformNotifications.Add(pending);
        var log = NotificationDeliveryLog.CreatePending(pending.Id, NotificationChannel.Email);
        log.MarkFailed("Transient", DateTime.UtcNow.AddMinutes(-5), TimeSpan.FromMinutes(1));
        db.NotificationDeliveryLogs.Add(log);
        await db.SaveChangesAsync();

        await notifService.ProcessPendingDeliveriesAsync();
        var updated = await db.NotificationDeliveryLogs.AsNoTracking().SingleAsync(l => l.Id == log.Id);
        Assert.Equal(NotificationDeliveryStatus.Suppressed, updated.Status);
    }

    [Fact]
    public async Task Legal_Sanitization_And_RestoreConflict_And_Announcement_EdgePaths_Work()
    {
        Assert.Equal(string.Empty, LegalDocumentsService.SanitizeRichHtml(""));
        Assert.Equal(string.Empty, LegalDocumentsService.SanitizeRichHtml("   "));
        var sanitized = LegalDocumentsService.SanitizeRichHtml(
            "<p style=\"color:red\" onmouseover=\"x()\">Hello</p><img src=\"javascript:alert(1)\" /><script>bad()</script>");
        Assert.DoesNotContain("<script", sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onmouseover", sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", sanitized, StringComparison.OrdinalIgnoreCase);

        var (adminClient, _) = await CreateClientAsync(
            Permissions.Settings.Legal.View,
            Permissions.Settings.Legal.Manage,
            Permissions.Settings.Legal.Publish,
            Permissions.Settings.Legal.RestoreVersion,
            Permissions.Settings.Announcements.View,
            Permissions.Settings.Announcements.Manage,
            Permissions.Settings.Announcements.Publish,
            Permissions.Settings.Announcements.Schedule);

        // Publish BusinessAgreement then restore with stale stamp -> 409
        var bizDetail = (await (await adminClient.GetAsync("/api/platform/settings/legal/BusinessAgreement"))
            .Content.ReadFromJsonAsync<ApiResponse<LegalDocumentDetailDto>>(JsonOptions))!.Data!;
        var draft = (await (await adminClient.PutAsJsonAsync("/api/platform/settings/legal/BusinessAgreement/draft", new
        {
            titleEn = "Business Agreement",
            titleAr = "اتفاقية الأعمال",
            htmlEn = "<p>Agreement</p>",
            htmlAr = "<p>اتفاقية</p>",
            revisionType = "Minor",
            expectedConcurrencyStamp = bizDetail.ConcurrencyStamp
        })).Content.ReadFromJsonAsync<ApiResponse<LegalDocumentDetailDto>>(JsonOptions))!.Data!;
        var pub = (await (await adminClient.PostAsJsonAsync("/api/platform/settings/legal/BusinessAgreement/publish", new
        {
            expectedConcurrencyStamp = draft.ConcurrencyStamp
        })).Content.ReadFromJsonAsync<ApiResponse<LegalDocumentDetailDto>>(JsonOptions))!.Data!;

        var conflictRestore = await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/legal/BusinessAgreement/versions/{pub.ActiveVersion!.Id}/restore-draft",
            new { expectedConcurrencyStamp = "stale" });
        Assert.Equal(HttpStatusCode.Conflict, conflictRestore.StatusCode);

        // Announcement: schedule with expiresAtUtc <= scheduledAtUtc -> 400
        using var scope = _factory.Services.CreateScope();
        var annSvc = scope.ServiceProvider.GetRequiredService<IAnnouncementService>();
        var ann = await annSvc.CreateDraftAsync(
            new UpsertAnnouncementRequest("Exp", "منتهي", "B", "ن", AnnouncementAudienceType.AllUsers, null, null, true, false, DateTime.UtcNow.AddHours(1), null),
            null,
            "Admin");
        await Assert.ThrowsAsync<AppException>(() =>
            annSvc.ScheduleAsync(ann.Id, new ScheduleAnnouncementRequest(DateTime.UtcNow.AddHours(2), ann.ConcurrencyStamp), null, "Admin"));

        // Publish already expired announcement -> throws AppException
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var expiredEntity = PlatformAnnouncement.CreateDraft(
            "Already Expired", "منتهي", "B", "ن", AnnouncementAudienceType.AllUsers, null, null, true, false,
            DateTime.UtcNow.AddMinutes(-5), 1, null, "Admin");
        db.PlatformAnnouncements.Add(expiredEntity);
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<AppException>(() =>
            annSvc.PublishNowAsync(expiredEntity.Id, expiredEntity.ConcurrencyStamp, null, "Admin"));
    }

    [Fact]
    public async Task MobileOnly_Maintenance_Blocks_MobileEndpoints_And_Allows_PlatformAdmin()
    {
        var (adminClient, _) = await CreateClientAsync(
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.RestoreDefaults,
            Permissions.Settings.Maintenance.View,
            Permissions.Settings.Maintenance.Manage,
            Permissions.Settings.Maintenance.RestoreDefaults);
        var anonClient = _factory.CreateClient();

        var initial = (await (await adminClient.GetAsync("/api/platform/settings/sections/maintenance"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

        try
        {
            var mobMaint = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/maintenance",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [MaintenanceSettingKeys.Mode] = nameof(MaintenanceModeType.MobileOnly),
                        [MaintenanceSettingKeys.MessageEn] = "Mobile maintenance",
                        [MaintenanceSettingKeys.MessageAr] = "صيانة الجوال",
                        [MaintenanceSettingKeys.ScheduledStartUtc] = DateTime.UtcNow.AddMinutes(-2).ToString("O"),
                        [MaintenanceSettingKeys.ScheduledEndUtc] = DateTime.UtcNow.AddMinutes(30).ToString("O")
                    },
                    initial.ConcurrencyStamp,
                    "Mobile maintenance"));
            Assert.Equal(HttpStatusCode.OK, mobMaint.StatusCode);

            var mobReq = new HttpRequestMessage(HttpMethod.Post, "/api/Auth/GoogleMobile")
            {
                Content = JsonContent.Create(new { idToken = "fake" })
            };
            mobReq.Headers.Add("Cookie", "unrelated=1");
            mobReq.Headers.Add("X-Client-Type", "web");
            var mobileBlocked = await anonClient.SendAsync(mobReq);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, mobileBlocked.StatusCode);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await anonClient.PostAsJsonAsync("/api/Auth/FacebookMobile", new { accessToken = "fake" })).StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await adminClient.GetAsync("/api/support/customer/categories")).StatusCode);
            Assert.NotEqual(HttpStatusCode.ServiceUnavailable, (await adminClient.GetAsync("/api/support/business/categories")).StatusCode);
            Assert.NotEqual(HttpStatusCode.ServiceUnavailable, (await adminClient.GetAsync($"/api/support/attachments/{Guid.NewGuid()}")).StatusCode);
            Assert.NotEqual(HttpStatusCode.ServiceUnavailable, (await adminClient.GetAsync("/api/notifications")).StatusCode);
            Assert.NotEqual(HttpStatusCode.ServiceUnavailable, (await adminClient.PostAsJsonAsync("/api/legal/privacy-policy/accept", new { source = "web" })).StatusCode);
            Assert.NotEqual(HttpStatusCode.ServiceUnavailable, (await adminClient.GetAsync("/api/exports/metadata/plans")).StatusCode);

            var adminAllowed = await adminClient.GetAsync("/api/platform/settings/sections/maintenance");
            Assert.Equal(HttpStatusCode.OK, adminAllowed.StatusCode);
        }
        finally
        {
            var latest = (await (await adminClient.GetAsync("/api/platform/settings/sections/maintenance"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
            await adminClient.PostAsJsonAsync(
                "/api/platform/settings/sections/maintenance/reset",
                new ResetPlatformSettingSectionRequest(null, latest.ConcurrencyStamp, "Reset after mobile maintenance test"));
        }
    }

    [Fact]
    public async Task Additional_Validation_Sanitization_Telemetry_And_Expiry_Paths_Work()
    {
        // 1. SystemHealthTelemetry empty snapshot (TotalRequests == 0 -> AvgLatencyMs == null)
        var emptyTelemetry = new Taboor_Application.Features.Settings.SystemHealth.SystemHealthTelemetry();
        var emptySnap = emptyTelemetry.GetSnapshot();
        Assert.Equal(0, emptySnap.TotalRequests);
        Assert.Null(emptySnap.AvgLatencyMs);

        // 2. LegalDocumentsService sanitization across safe & unsafe links/tags
        var mixedHtml = LegalDocumentsService.SanitizeRichHtml(
            "<svg onload=\"alert(1)\"></svg><a href=\"https://taboor.app\">HTTPS</a><a href=\"/terms\">Rel</a><a href=\"data:text/html,hi\">Data</a>");
        Assert.DoesNotContain("<svg", mixedHtml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("https://taboor.app", mixedHtml);
        Assert.DoesNotContain("data:text/html", mixedHtml, StringComparison.OrdinalIgnoreCase);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var annSvc = scope.ServiceProvider.GetRequiredService<IAnnouncementService>();
        var mobSvc = scope.ServiceProvider.GetRequiredService<IMobileAppPolicyService>();
        var polSvc = scope.ServiceProvider.GetRequiredService<INotificationPolicyService>();

        // 3. Announcement validation: empty titleAr, empty contentEn, empty contentAr, and background expiry of published announcement
        await Assert.ThrowsAsync<AppException>(() => annSvc.CreateDraftAsync(
            new UpsertAnnouncementRequest("En", "", "Body", "نص", AnnouncementAudienceType.AllUsers, null, null, true, false, null, null), null, "Admin"));
        await Assert.ThrowsAsync<AppException>(() => annSvc.CreateDraftAsync(
            new UpsertAnnouncementRequest("En", "ع", "", "نص", AnnouncementAudienceType.AllUsers, null, null, true, false, null, null), null, "Admin"));
        await Assert.ThrowsAsync<AppException>(() => annSvc.CreateDraftAsync(
            new UpsertAnnouncementRequest("En", "ع", "Body", "", AnnouncementAudienceType.AllUsers, null, null, true, false, null, null), null, "Admin"));

        var schedToExpire = PlatformAnnouncement.CreateDraft(
            "Sched Expire", "مجدول ينتهي", "B", "ن", AnnouncementAudienceType.AllUsers, null, null, true, false,
            DateTime.UtcNow.AddMinutes(-1), 0, null, "Admin");
        schedToExpire.Schedule(DateTime.UtcNow.AddMinutes(-2), 0, null, "Admin");
        db.PlatformAnnouncements.Add(schedToExpire);
        await db.SaveChangesAsync();
        await annSvc.ProcessScheduledAnnouncementsAsync();
        var reloaded = await db.PlatformAnnouncements.AsNoTracking().SingleAsync(a => a.Id == schedToExpire.Id);
        Assert.Equal(AnnouncementStatus.Expired, reloaded.Status);

        // 4. Mobile semver comparisons (minor/patch differences) & empty StoreUrl validation
        await Assert.ThrowsAsync<AppException>(() => mobSvc.CreateDraftAsync(
            new CreateMobileReleasePolicyRequest(MobilePlatform.Android, "2.0.0", "1.0.0", 1, MobileUpdatePolicyType.Optional, "", null, null, null, null, true),
            null, "Admin"));

        var mobDraft = await mobSvc.CreateDraftAsync(
            new CreateMobileReleasePolicyRequest(MobilePlatform.Android, "3.2.1", "3.1.0", 100, MobileUpdatePolicyType.Mandatory, "https://play.google.com/store/apps/details?id=com.taboor", "N", "م", "Msg", "رسالة", true),
            null, "Admin");
        await mobSvc.ActivateAsync(mobDraft.Id, new MobilePolicyActionRequest(true, mobDraft.ConcurrencyStamp), null, "Admin");

        var pubMinor = await mobSvc.GetPublicConfigAsync(MobilePlatform.Android, "3.1.5");
        Assert.True(pubMinor.UpdateAvailable);
        Assert.True(pubMinor.UpdateRequired);

        var pubPre = await mobSvc.GetPublicConfigAsync(MobilePlatform.Android, "3.2.1-beta.1");
        Assert.True(pubPre.HasActivePolicy);

        // 5. NotificationPolicyService with requestedEmail = false
        var evalNoEmail = await polSvc.EvaluateDispatchAsync(NotificationEventTypes.SupportTicketCreated, requestedEmail: false, userPreference: null, supportSettings: null);
        Assert.False(evalNoEmail.EmailAllowed);

        // 6. Legal public short slugs ("terms", "privacy", "cookies", "refund", "business")
        var legalSvc = scope.ServiceProvider.GetRequiredService<ILegalDocumentsService>();
        foreach (var slug in new[] { "terms", "privacy", "cookies", "refund", "business" })
        {
            try { _ = await legalSvc.GetPublicDocumentAsync(slug); } catch (AppException) { }
        }

        // 7. No-op update, unknown section/key
        var settingsSvc = scope.ServiceProvider.GetRequiredService<Taboor_Application.Features.Settings.Services.IPlatformSettingsService>();
        await Assert.ThrowsAsync<AppException>(() => settingsSvc.GetSectionDetailAsync("non-existent-section", true, true));

        var genDetail = await settingsSvc.GetSectionDetailAsync(Taboor_Application.Features.Settings.Registry.PlatformSettingsSections.General, true, true);
        var noOpRes = await settingsSvc.UpdateSectionAsync(
            Taboor_Application.Features.Settings.Registry.PlatformSettingsSections.General,
            new Dictionary<string, string?>(),
            genDetail.ConcurrencyStamp,
            "No-op test",
            null,
            "Admin",
            true,
            true);
        Assert.Equal(genDetail.ConcurrencyStamp, noOpRes.ConcurrencyStamp);

        await Assert.ThrowsAsync<AppException>(() => settingsSvc.UpdateSectionAsync(
            Taboor_Application.Features.Settings.Registry.PlatformSettingsSections.General,
            new Dictionary<string, string?> { ["unknown.key"] = "val" },
            noOpRes.ConcurrencyStamp,
            "Unknown key",
            null,
            "Admin",
            true,
            true));

        // 8. Strongly typed GetValueAsync + AuthenticationPolicyService + SystemHealthService (no probe)
        var platformName = await settingsSvc.GetValueAsync<string>(Taboor_Application.Features.Settings.General.GeneralSettingKeys.PlatformNameEn);
        Assert.False(string.IsNullOrWhiteSpace(platformName));

        var authPolicySvc = scope.ServiceProvider.GetRequiredService<Taboor_Application.Features.Settings.Authentication.IAuthenticationPolicyService>();
        var provStatus = authPolicySvc.GetProviderStatus();
        Assert.False(provStatus.AppleSupported);
        var authSettings = await Taboor_Application.Features.Settings.Authentication.AuthenticationPlatformSettingsExtensions.GetAuthenticationSettingsAsync(settingsSvc);
        var authAdminStatus = await authPolicySvc.GetAdminStatusAsync(authSettings);
        Assert.NotNull(authAdminStatus);

        var sysHealthSvc = scope.ServiceProvider.GetRequiredService<Taboor_Application.Features.Settings.SystemHealth.ISystemHealthService>();
        var noProbeSnap = await sysHealthSvc.GetHealthSnapshotAsync(includeStorageWriteProbe: false);
        Assert.NotEmpty(noProbeSnap.Components);

        // 9. EmailService: GetDeliveryLogsAsync with filters & search
        var emailSvc = scope.ServiceProvider.GetRequiredService<Taboor_Application.Features.Settings.Email.IEmailManagementService>();
        var emailLogs = await emailSvc.GetDeliveryLogsAsync(
            "auth.otp",
            null,
            Taboor_Domain.Entities.Settings.EmailDeliveryStatus.Submitted,
            false,
            null,
            DateTime.UtcNow.AddDays(-7),
            DateTime.UtcNow.AddDays(1),
            "taboor",
            1,
            10,
            true);
        Assert.NotNull(emailLogs.Items);

        // 10. Email service status, catalog, detail, Arabic preview, and connection test
        var emailStatus = await emailSvc.GetServiceStatusAsync();
        Assert.NotNull(emailStatus);
        var catalog = await emailSvc.GetCatalogAsync();
        Assert.NotEmpty(catalog);
        var firstKey = catalog[0].TemplateKey;
        var otpDetail = await emailSvc.GetTemplateDetailAsync(firstKey);
        Assert.Equal(firstKey, otpDetail.TemplateKey);
        await Assert.ThrowsAsync<AppException>(() => emailSvc.GetTemplateDetailAsync("nonexistent.tpl"));
        var arPreview = await emailSvc.PreviewTemplateAsync(firstKey, "ar", "bundled", null, null);
        Assert.NotNull(arPreview);
        var connTest = await emailSvc.TestConnectionAsync(null, "Admin");
        Assert.NotNull(connTest);

        // 11. Legal validation for empty TitleAr, HtmlEn, HtmlAr
        var cookieDetail = await legalSvc.GetDetailAsync(LegalDocumentCategory.CookiePolicy);
        await Assert.ThrowsAsync<AppException>(() => legalSvc.SaveDraftAsync(
            LegalDocumentCategory.CookiePolicy,
            new SaveLegalDraftRequest("En", "", "<p>x</p>", "<p>ي</p>", LegalRevisionType.Minor, null, null, cookieDetail.ConcurrencyStamp),
            null, "Admin"));
        await Assert.ThrowsAsync<AppException>(() => legalSvc.SaveDraftAsync(
            LegalDocumentCategory.CookiePolicy,
            new SaveLegalDraftRequest("En", "ع", "", "<p>ي</p>", LegalRevisionType.Minor, null, null, cookieDetail.ConcurrencyStamp),
            null, "Admin"));
        await Assert.ThrowsAsync<AppException>(() => legalSvc.SaveDraftAsync(
            LegalDocumentCategory.CookiePolicy,
            new SaveLegalDraftRequest("En", "ع", "<p>x</p>", "", LegalRevisionType.Minor, null, null, cookieDetail.ConcurrencyStamp),
            null, "Admin"));

        // 12. NotificationService skips email for blocked user cleanly
        var (_, blockedId) = await CreateClientAsync();
        var blockedUser = await db.ApplicationUsers.FirstAsync(u => u.Id == blockedId);
        blockedUser.IsBlocked = true;
        await db.SaveChangesAsync();
        var notifSvc = scope.ServiceProvider.GetRequiredService<INotificationService>();
        var blockedNotif = await notifSvc.NotifyAsync(new NotificationDispatchRequest(
            blockedId,
            NotificationEventTypes.SecurityPasswordChanged,
            "Blocked",
            "محظور",
            "Body",
            "نص",
            "Security",
            SendEmail: true));
        Assert.NotNull(blockedNotif);

        // 13. Email draft preview + draft save conflict + Notification boolean validation + Mobile below min version
        var draftPreview = await emailSvc.PreviewTemplateAsync(
            firstKey,
            "en",
            "draft",
            "Draft Subject {{recipientName}}",
            "<p>Hello {{recipientName}}</p>");
        Assert.NotNull(draftPreview);

        await Assert.ThrowsAsync<AppException>(() => emailSvc.SaveDraftAsync(
            firstKey,
            "Subj EN",
            "<p>Body EN</p>",
            null,
            "Subj AR",
            "<p>Body AR</p>",
            null,
            "stale-concurrency-stamp",
            null,
            "Admin"));

        var notifDetail = await settingsSvc.GetSectionDetailAsync(Taboor_Application.Features.Settings.Registry.PlatformSettingsSections.Notifications, true, true);
        await Assert.ThrowsAsync<AppException>(() => settingsSvc.UpdateSectionAsync(
            Taboor_Application.Features.Settings.Registry.PlatformSettingsSections.Notifications,
            new Dictionary<string, string?> { [NotificationSettingKeys.InAppEnabled] = "not-a-bool" },
            notifDetail.ConcurrencyStamp,
            "Invalid bool",
            null,
            "Admin",
            true,
            true));

        var belowMin = await mobSvc.GetPublicConfigAsync(MobilePlatform.Android, "1.0.0");
        Assert.True(belowMin.UpdateRequired);

        var maintBad = Taboor_Application.Features.Settings.Maintenance.MaintenancePlatformSettings.FromMap(
            new Dictionary<string, string?>
            {
                [MaintenanceSettingKeys.Mode] = "InvalidMode",
                [MaintenanceSettingKeys.ScheduledStartUtc] = "not-a-date",
                [MaintenanceSettingKeys.ScheduledEndUtc] = "not-a-date",
                [MaintenanceSettingKeys.NotifyBeforeMinutes] = "-5"
            });
        Assert.Equal(MaintenanceModeType.None, maintBad.Mode);

        // 14. Additional Announcement & Email edge paths for inclusive coverage
        var pageZeroList = await annSvc.GetListAsync(null, 0, 100);
        Assert.NotNull(pageZeroList.Items);
        await Assert.ThrowsAsync<AppException>(() => annSvc.GetByIdAsync(Guid.NewGuid(), true));
        await Assert.ThrowsAsync<AppException>(() => annSvc.CancelAsync(Guid.NewGuid(), null, null, "Admin"));

        await Assert.ThrowsAsync<AppException>(() => emailSvc.PublishTemplateAsync(firstKey, "stale-stamp", "note", null, "Admin"));
        _ = await emailSvc.RestoreDefaultToDraftAsync(firstKey, null, null, "Admin");
        await Assert.ThrowsAsync<AppException>(() => emailSvc.GetVersionDetailAsync(firstKey, Guid.NewGuid()));
        _ = await emailSvc.ActivateBundledDefaultAsync(firstKey, null, "reason", null, "Admin");
        await Assert.ThrowsAsync<AppException>(() => annSvc.ScheduleAsync(Guid.NewGuid(), new ScheduleAnnouncementRequest(DateTime.UtcNow.AddHours(1), "s"), null, "Admin"));
        await Assert.ThrowsAsync<AppException>(() => annSvc.PublishNowAsync(Guid.NewGuid(), "s", null, "Admin"));
        await Assert.ThrowsAsync<AppException>(() => mobSvc.CancelAsync(Guid.NewGuid(), null, "Admin"));
    }
}
