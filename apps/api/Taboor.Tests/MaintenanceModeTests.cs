using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.Maintenance;
using Taboor_Domain.Entities;
using Xunit;

namespace Taboor.Tests;

public class MaintenanceModeTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public MaintenanceModeTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<HttpClient> CreateAdminClientAsync()
    {
        var email = $"maint-admin-{Guid.NewGuid():N}@taboor.local";
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var roleName = $"MaintRole_{Guid.NewGuid():N}";
        var role = ApplicationRole.CreateCustom(roleName, "Maintenance test role");
        await roleManager.CreateAsync(role);
        foreach (var perm in new[]
        {
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.RestoreDefaults,
            Permissions.Settings.Maintenance.View,
            Permissions.Settings.Maintenance.Manage,
            Permissions.Settings.Maintenance.RestoreDefaults
        })
        {
            await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Maint Admin",
            PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true
        };
        await userManager.CreateAsync(user, "Test@1234");
        await userManager.AddToRoleAsync(user, roleName);

        var client = _factory.CreateClient();
        var jwt = await _factory.GenerateJwtForEmailAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    [Fact]
    public async Task Maintenance_Modes_HeaderSpoofingResistance_Expiry_And_AdminRecovery_Work()
    {
        var adminClient = await CreateAdminClientAsync();
        var anonClient = _factory.CreateClient();

        try
        {
            var detail = (await (await adminClient.GetAsync("/api/platform/settings/sections/maintenance"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

            // 1. Validation: end time before start time -> 400
            var invalidWindow = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/maintenance",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [MaintenanceSettingKeys.Mode] = nameof(MaintenanceModeType.FullPublicService),
                        [MaintenanceSettingKeys.ScheduledStartUtc] = DateTime.UtcNow.AddHours(2).ToString("O"),
                        [MaintenanceSettingKeys.ScheduledEndUtc] = DateTime.UtcNow.AddHours(1).ToString("O"),
                        [MaintenanceSettingKeys.MessageEn] = "Scheduled maintenance",
                        [MaintenanceSettingKeys.MessageAr] = "صيانة مجدولة"
                    },
                    detail.ConcurrencyStamp,
                    "Invalid window"));
            Assert.Equal(HttpStatusCode.BadRequest, invalidWindow.StatusCode);

            // 2. MobileOnly mode blocks mobile endpoints even if spoofed X-Client-Type header is sent, while allowing /api/public/platform-config and admin settings
            var mobileRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/maintenance",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [MaintenanceSettingKeys.Mode] = nameof(MaintenanceModeType.MobileOnly),
                        [MaintenanceSettingKeys.MessageEn] = "Mobile update in progress",
                        [MaintenanceSettingKeys.MessageAr] = "تحديث تطبيق الجوال جارٍ",
                        [MaintenanceSettingKeys.Reason] = "Internal secret reason"
                    },
                    detail.ConcurrencyStamp,
                    "Enable mobile maintenance"));
            Assert.Equal(HttpStatusCode.OK, mobileRes.StatusCode);
            var mobileDetail = (await mobileRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

            var spoofedReq = new HttpRequestMessage(HttpMethod.Post, "/api/Auth/GoogleMobile")
            {
                Content = JsonContent.Create(new { idToken = "fake" })
            };
            spoofedReq.Headers.Add("X-Client-Type", "web");
            spoofedReq.Headers.Add("Cookie", "unrelated=1; _ga=test");
            var mobileBlocked = await anonClient.SendAsync(spoofedReq);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, mobileBlocked.StatusCode);

            // Public config exposes maintenance status without internal reason
            var pubBody = await (await anonClient.GetAsync("/api/public/platform-config")).Content.ReadAsStringAsync();
            Assert.DoesNotContain("Internal secret reason", pubBody);
            var pubCfg = JsonSerializer.Deserialize<ApiResponse<PublicPlatformConfigDto>>(pubBody, JsonOptions)!.Data!;
            Assert.True(pubCfg.Maintenance?.IsActive);
            Assert.Equal("MobileOnly", pubCfg.Maintenance?.Mode);

            // 3. ReadOnly mode blocks non-admin mutations while preserving admin recovery and login
            var roRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/maintenance",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [MaintenanceSettingKeys.Mode] = nameof(MaintenanceModeType.ReadOnly),
                        [MaintenanceSettingKeys.ScheduledStartUtc] = null,
                        [MaintenanceSettingKeys.ScheduledEndUtc] = DateTime.UtcNow.AddMinutes(30).ToString("O")
                    },
                    mobileDetail.ConcurrencyStamp,
                    "Switch to read-only"));
            Assert.Equal(HttpStatusCode.OK, roRes.StatusCode);
            var roDetail = (await roRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

            var blockedMutation = await anonClient.PostAsJsonAsync("/api/Auth/send-code", new { email = "ro@taboor.local" });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, blockedMutation.StatusCode);
            Assert.True(blockedMutation.Headers.TryGetValues("Retry-After", out _));

            // 4. Expired window stops enforcing immediately at request time without background worker
            var expiredRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/maintenance",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [MaintenanceSettingKeys.Mode] = nameof(MaintenanceModeType.FullPublicService),
                        [MaintenanceSettingKeys.ScheduledStartUtc] = DateTime.UtcNow.AddHours(-2).ToString("O"),
                        [MaintenanceSettingKeys.ScheduledEndUtc] = DateTime.UtcNow.AddMinutes(-1).ToString("O")
                    },
                    roDetail.ConcurrencyStamp,
                    "Already expired window"));
            Assert.Equal(HttpStatusCode.OK, expiredRes.StatusCode);

            var pubAfterExpiry = (await (await anonClient.GetAsync("/api/public/platform-config"))
                .Content.ReadFromJsonAsync<ApiResponse<PublicPlatformConfigDto>>(JsonOptions))!.Data!;
            Assert.False(pubAfterExpiry.Maintenance?.IsActive);
        }
        finally
        {
            var latest = (await (await adminClient.GetAsync("/api/platform/settings/sections/maintenance"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
            await adminClient.PostAsJsonAsync(
                "/api/platform/settings/sections/maintenance/reset",
                new ResetPlatformSettingSectionRequest(null, latest.ConcurrencyStamp, "Reset maintenance after test"));
        }
    }

    [Fact]
    public async Task Maintenance_Validation_And_FullPublicService_Mode_Work()
    {
        var adminClient = await CreateAdminClientAsync();
        var anonClient = _factory.CreateClient();

        var initial = (await (await adminClient.GetAsync("/api/platform/settings/sections/maintenance"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

        // 1. Validation: end <= start -> 400
        var invalidWindow = await adminClient.PutAsJsonAsync(
            "/api/platform/settings/sections/maintenance",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    [MaintenanceSettingKeys.Mode] = nameof(MaintenanceModeType.FullPublicService),
                    [MaintenanceSettingKeys.ScheduledStartUtc] = DateTime.UtcNow.AddHours(2).ToString("O"),
                    [MaintenanceSettingKeys.ScheduledEndUtc] = DateTime.UtcNow.AddHours(1).ToString("O")
                },
                initial.ConcurrencyStamp,
                "Invalid window"));
        Assert.Equal(HttpStatusCode.BadRequest, invalidWindow.StatusCode);

        // 2. Activate FullPublicService -> blocks public auth login (503) while /api/public/platform-config remains 200
        try
        {
            var fullRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/maintenance",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [MaintenanceSettingKeys.Mode] = nameof(MaintenanceModeType.FullPublicService),
                        [MaintenanceSettingKeys.MessageEn] = "System upgrading",
                        [MaintenanceSettingKeys.MessageAr] = "جاري التحديث",
                        [MaintenanceSettingKeys.ScheduledStartUtc] = DateTime.UtcNow.AddMinutes(-2).ToString("O"),
                        [MaintenanceSettingKeys.ScheduledEndUtc] = DateTime.UtcNow.AddMinutes(30).ToString("O")
                    },
                    initial.ConcurrencyStamp,
                    "Full maintenance"));
            Assert.Equal(HttpStatusCode.OK, fullRes.StatusCode);

            var blockedSendCode = await anonClient.PostAsJsonAsync("/api/Auth/send-code", new { email = "x@taboor.local" });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, blockedSendCode.StatusCode);

            var pubConfig = await anonClient.GetAsync("/api/public/platform-config");
            Assert.Equal(HttpStatusCode.OK, pubConfig.StatusCode);

            // BusinessDashboardOnly blocks business-dedicated routes (/api/support/business/*, /api/branches, /api/services)
            // while allowing shared Support routes, /api/support/customer/*, and Platform Admin routes
            var fullDetail = (await fullRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
            var bizRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/maintenance",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [MaintenanceSettingKeys.Mode] = nameof(MaintenanceModeType.BusinessDashboardOnly),
                        [MaintenanceSettingKeys.MessageEn] = "Business maintenance",
                        [MaintenanceSettingKeys.MessageAr] = "صيانة لوحة الأعمال",
                        [MaintenanceSettingKeys.ScheduledStartUtc] = DateTime.UtcNow.AddMinutes(-2).ToString("O"),
                        [MaintenanceSettingKeys.ScheduledEndUtc] = DateTime.UtcNow.AddMinutes(30).ToString("O")
                    },
                    fullDetail.ConcurrencyStamp,
                    "Business dashboard maintenance"));
            Assert.Equal(HttpStatusCode.OK, bizRes.StatusCode);
            var bizDetail = (await bizRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

            var arBizReq = new HttpRequestMessage(HttpMethod.Get, "/api/support/business/categories");
            arBizReq.Headers.Add("Accept-Language", "ar");
            var arBizRes = await adminClient.SendAsync(arBizReq);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, arBizRes.StatusCode);
            Assert.True(arBizRes.Headers.TryGetValues("Retry-After", out _));
            using (var doc = JsonDocument.Parse(await arBizRes.Content.ReadAsStringAsync()))
            {
                Assert.Equal("صيانة لوحة الأعمال", doc.RootElement.GetProperty("message").GetString());
            }

            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await adminClient.GetAsync("/api/branches")).StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await adminClient.GetAsync("/api/services")).StatusCode);
            Assert.NotEqual(HttpStatusCode.ServiceUnavailable, (await adminClient.GetAsync("/api/support/customer/categories")).StatusCode);
            Assert.NotEqual(HttpStatusCode.ServiceUnavailable, (await adminClient.GetAsync($"/api/support/attachments/{Guid.NewGuid()}")).StatusCode);
            Assert.NotEqual(HttpStatusCode.ServiceUnavailable, (await adminClient.GetAsync("/api/notifications")).StatusCode);
            Assert.NotEqual(HttpStatusCode.ServiceUnavailable, (await adminClient.PostAsJsonAsync("/api/legal/privacy-policy/accept", new { source = "web" })).StatusCode);
            Assert.NotEqual(HttpStatusCode.ServiceUnavailable, (await adminClient.GetAsync("/api/exports/metadata/plans")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/settings/sections/maintenance")).StatusCode);

            // Future window does not enforce maintenance yet
            var futureRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/maintenance",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [MaintenanceSettingKeys.Mode] = nameof(MaintenanceModeType.FullPublicService),
                        [MaintenanceSettingKeys.ScheduledStartUtc] = DateTime.UtcNow.AddHours(1).ToString("O"),
                        [MaintenanceSettingKeys.ScheduledEndUtc] = DateTime.UtcNow.AddHours(2).ToString("O")
                    },
                    bizDetail.ConcurrencyStamp,
                    "Future window"));
            Assert.Equal(HttpStatusCode.OK, futureRes.StatusCode);
            Assert.NotEqual(HttpStatusCode.ServiceUnavailable, (await anonClient.PostAsJsonAsync("/api/Auth/send-code", new { email = "x@taboor.local" })).StatusCode);
        }
        finally
        {
            var latest = (await (await adminClient.GetAsync("/api/platform/settings/sections/maintenance"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
            await adminClient.PostAsJsonAsync(
                "/api/platform/settings/sections/maintenance/reset",
                new ResetPlatformSettingSectionRequest(null, latest.ConcurrencyStamp, "Reset maintenance"));
        }
    }
}
