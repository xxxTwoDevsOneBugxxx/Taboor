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
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.MobileApp;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Settings;
using Xunit;

namespace Taboor.Tests;

public class MobileAppSettingsTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public MobileAppSettingsTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<HttpClient> CreateClientWithPermissionsAsync(params string[] permissions)
    {
        var email = $"mobile-{Guid.NewGuid():N}@taboor.local";
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var roleName = $"MobileRole_{Guid.NewGuid():N}";
        var role = ApplicationRole.CreateCustom(roleName, "Mobile app settings test role");
        await roleManager.CreateAsync(role);
        foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Mobile Admin",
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
    public async Task MobileApp_Validation_StoreConfirmation_DowngradeProtection_Scheduling_And_PublicConfig_Work()
    {
        var adminClient = await CreateClientWithPermissionsAsync(
            Permissions.Settings.MobileApp.View,
            Permissions.Settings.MobileApp.Manage,
            Permissions.Settings.MobileApp.Activate,
            Permissions.Settings.MobileApp.Schedule);
        var anonClient = _factory.CreateClient();

        // 1. Validation: min > latest or http storeUrl -> 400
        var invalidRes = await adminClient.PostAsJsonAsync("/api/platform/settings/mobile-app", new
        {
            platform = "Android",
            latestVersion = "1.2.0",
            minimumSupportedVersion = "1.5.0",
            updatePolicy = "Optional",
            storeUrl = "http://insecure.example.com",
            storeAvailabilityConfirmed = false
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidRes.StatusCode);

        // 2. Create unconfirmed draft -> cannot activate without store confirmation (400)
        var draftRes = await adminClient.PostAsJsonAsync("/api/platform/settings/mobile-app", new
        {
            platform = "Android",
            latestVersion = "2.0.0",
            minimumSupportedVersion = "1.5.0",
            buildNumber = 200,
            updatePolicy = "Mandatory",
            storeUrl = "https://play.google.com/store/apps/details?id=com.taboor.app",
            releaseNotesEn = "Major update",
            releaseNotesAr = "تحديث رئيسي",
            updateMessageEn = "Please update",
            updateMessageAr = "يرجى التحديث",
            storeAvailabilityConfirmed = false
        });
        Assert.Equal(HttpStatusCode.OK, draftRes.StatusCode);
        var draft = (await draftRes.Content.ReadFromJsonAsync<ApiResponse<MobileAppReleasePolicyDto>>(JsonOptions))!.Data!;

        var unconfirmedAct = await adminClient.PostAsJsonAsync($"/api/platform/settings/mobile-app/{draft.Id}/activate", new
        {
            storeAvailabilityConfirmed = false,
            expectedConcurrencyStamp = draft.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.BadRequest, unconfirmedAct.StatusCode);

        // Stale concurrency stamp -> 409 Conflict
        var conflictAct = await adminClient.PostAsJsonAsync($"/api/platform/settings/mobile-app/{draft.Id}/activate", new
        {
            storeAvailabilityConfirmed = true,
            expectedConcurrencyStamp = "stale-stamp"
        });
        Assert.Equal(HttpStatusCode.Conflict, conflictAct.StatusCode);

        // 3. Activate with explicit store confirmation
        var actRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/mobile-app/{draft.Id}/activate", new
        {
            storeAvailabilityConfirmed = true,
            expectedConcurrencyStamp = draft.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, actRes.StatusCode);
        var active = (await actRes.Content.ReadFromJsonAsync<ApiResponse<MobileAppReleasePolicyDto>>(JsonOptions))!.Data!;
        Assert.Equal(MobileReleasePolicyStatus.Active, active.Status);
        Assert.True(active.StoreAvailabilityConfirmed);
        Assert.NotNull(active.StoreConfirmedAtUtc);

        // 4. Downgrade protection: creating a policy with 1.9.0 (< 2.0.0) fails with 400
        var downgradeRes = await adminClient.PostAsJsonAsync("/api/platform/settings/mobile-app", new
        {
            platform = "Android",
            latestVersion = "1.9.0",
            minimumSupportedVersion = "1.0.0",
            updatePolicy = "Optional",
            storeUrl = "https://play.google.com/store/apps/details?id=com.taboor.app",
            storeAvailabilityConfirmed = true
        });
        Assert.Equal(HttpStatusCode.BadRequest, downgradeRes.StatusCode);

        // 5. Public endpoint evaluates version comparison for Android and stays independent for iOS
        var pubAndroid = (await (await anonClient.GetAsync("/api/public/mobile-app-config?platform=Android&currentVersion=1.2.0"))
            .Content.ReadFromJsonAsync<ApiResponse<PublicMobileAppConfigDto>>(JsonOptions))!.Data!;
        Assert.True(pubAndroid.HasActivePolicy);
        Assert.True(pubAndroid.UpdateAvailable);
        Assert.True(pubAndroid.UpdateRequired);

        var pubIos = (await (await anonClient.GetAsync("/api/public/mobile-app-config?platform=Ios&currentVersion=1.2.0"))
            .Content.ReadFromJsonAsync<ApiResponse<PublicMobileAppConfigDto>>(JsonOptions))!.Data!;
        Assert.False(pubIos.HasActivePolicy);
    }
}

public class MobileAppSettingsEdgeTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public MobileAppSettingsEdgeTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<HttpClient> CreateClientWithPermissionsAsync(params string[] permissions)
    {
        var email = $"mob-edge-{Guid.NewGuid():N}@taboor.local";
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var roleName = $"MobEdgeRole_{Guid.NewGuid():N}";
        var role = ApplicationRole.CreateCustom(roleName, "Mobile edge test role");
        await roleManager.CreateAsync(role);
        foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Mobile Edge Tester",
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
    public async Task MobileApp_Validation_Schedule_Cancel_OptionalUpdate_And_BackgroundActivation_Work()
    {
        var adminClient = await CreateClientWithPermissionsAsync(
            Permissions.Settings.MobileApp.View,
            Permissions.Settings.MobileApp.Manage,
            Permissions.Settings.MobileApp.Activate,
            Permissions.Settings.MobileApp.Schedule);
        var anonClient = _factory.CreateClient();

        // 1. Invalid semver, min > latest, invalid store URL, non-positive build number -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync("/api/platform/settings/mobile-app", new
        {
            platform = "Ios",
            latestVersion = "invalid-ver",
            minimumSupportedVersion = "1.0.0",
            updatePolicy = "Optional",
            storeUrl = "https://apps.apple.com/app/taboor",
            storeAvailabilityConfirmed = true
        })).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync("/api/platform/settings/mobile-app", new
        {
            platform = "Ios",
            latestVersion = "1.0.0",
            minimumSupportedVersion = "2.0.0",
            updatePolicy = "Optional",
            storeUrl = "https://apps.apple.com/app/taboor",
            storeAvailabilityConfirmed = true
        })).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync("/api/platform/settings/mobile-app", new
        {
            platform = "Ios",
            latestVersion = "2.0.0",
            minimumSupportedVersion = "1.0.0",
            updatePolicy = "Optional",
            storeUrl = "http://insecure.example.com",
            storeAvailabilityConfirmed = true
        })).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync("/api/platform/settings/mobile-app", new
        {
            platform = "Ios",
            latestVersion = "2.0.0",
            minimumSupportedVersion = "1.0.0",
            buildNumber = 0,
            updatePolicy = "Optional",
            storeUrl = "https://apps.apple.com/app/taboor",
            storeAvailabilityConfirmed = true
        })).StatusCode);

        // 2. Create iOS draft (Optional), test Schedule validation & Cancel, then Activate
        var draftRes = await adminClient.PostAsJsonAsync("/api/platform/settings/mobile-app", new
        {
            platform = "Ios",
            latestVersion = "2.1.0",
            minimumSupportedVersion = "1.5.0",
            buildNumber = 42,
            updatePolicy = "Optional",
            storeUrl = "https://apps.apple.com/app/taboor",
            releaseNotesEn = "Bug fixes",
            releaseNotesAr = "إصلاحات",
            storeAvailabilityConfirmed = false
        });
        Assert.Equal(HttpStatusCode.OK, draftRes.StatusCode);
        var draft = (await draftRes.Content.ReadFromJsonAsync<ApiResponse<MobileAppReleasePolicyDto>>(JsonOptions))!.Data!;

        // Schedule without store confirmation -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/mobile-app/{draft.Id}/schedule",
            new
            {
                scheduledAtUtc = DateTime.UtcNow.AddHours(1),
                storeAvailabilityConfirmed = false,
                expectedConcurrencyStamp = draft.ConcurrencyStamp
            })).StatusCode);

        // Schedule with past time -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/mobile-app/{draft.Id}/schedule",
            new
            {
                scheduledAtUtc = DateTime.UtcNow.AddMinutes(-5),
                storeAvailabilityConfirmed = true,
                expectedConcurrencyStamp = draft.ConcurrencyStamp
            })).StatusCode);

        // Valid schedule -> OK
        var schedRes = await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/mobile-app/{draft.Id}/schedule",
            new
            {
                scheduledAtUtc = DateTime.UtcNow.AddHours(2),
                storeAvailabilityConfirmed = true,
                expectedConcurrencyStamp = draft.ConcurrencyStamp
            });
        Assert.Equal(HttpStatusCode.OK, schedRes.StatusCode);
        var scheduled = (await schedRes.Content.ReadFromJsonAsync<ApiResponse<MobileAppReleasePolicyDto>>(JsonOptions))!.Data!;
        Assert.Equal(MobileReleasePolicyStatus.Scheduled, scheduled.Status);

        // Stale cancel -> 409; valid cancel -> OK
        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/mobile-app/{draft.Id}/cancel",
            new { storeAvailabilityConfirmed = true, expectedConcurrencyStamp = "stale" })).StatusCode);

        var cancelRes = await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/mobile-app/{draft.Id}/cancel",
            new { storeAvailabilityConfirmed = true, expectedConcurrencyStamp = scheduled.ConcurrencyStamp });
        Assert.Equal(HttpStatusCode.OK, cancelRes.StatusCode);

        // Create and activate iOS Optional policy
        var draft2 = (await (await adminClient.PostAsJsonAsync("/api/platform/settings/mobile-app", new
        {
            platform = "Ios",
            latestVersion = "2.1.0",
            minimumSupportedVersion = "1.5.0",
            buildNumber = 43,
            updatePolicy = "Optional",
            storeUrl = "https://apps.apple.com/app/taboor",
            storeAvailabilityConfirmed = true
        })).Content.ReadFromJsonAsync<ApiResponse<MobileAppReleasePolicyDto>>(JsonOptions))!.Data!;

        var actRes = await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/mobile-app/{draft2.Id}/activate",
            new { storeAvailabilityConfirmed = true, expectedConcurrencyStamp = draft2.ConcurrencyStamp });
        Assert.Equal(HttpStatusCode.OK, actRes.StatusCode);

        // Public config: version 2.0.0 -> UpdateAvailable=true, UpdateRequired=false; version 2.1.0 -> both false
        var optPub = (await (await anonClient.GetAsync("/api/public/mobile-app-config?platform=Ios&currentVersion=2.0.0"))
            .Content.ReadFromJsonAsync<ApiResponse<PublicMobileAppConfigDto>>(JsonOptions))!.Data!;
        Assert.True(optPub.UpdateAvailable);
        Assert.False(optPub.UpdateRequired);

        var curPub = (await (await anonClient.GetAsync("/api/public/mobile-app-config?platform=Ios&currentVersion=2.1.0"))
            .Content.ReadFromJsonAsync<ApiResponse<PublicMobileAppConfigDto>>(JsonOptions))!.Data!;
        Assert.False(curPub.UpdateAvailable);
        Assert.False(curPub.UpdateRequired);

        // Invalid currentVersion string falls back safely
        var invalidVerPub = (await (await anonClient.GetAsync("/api/public/mobile-app-config?platform=Ios&currentVersion=not-semver"))
            .Content.ReadFromJsonAsync<ApiResponse<PublicMobileAppConfigDto>>(JsonOptions))!.Data!;
        Assert.True(invalidVerPub.HasActivePolicy);
        Assert.Null(invalidVerPub.UpdateAvailable);

        // Background ProcessScheduledPoliciesAsync activates due scheduled policy
        using (var scope = _factory.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IMobileAppPolicyService>();
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var duePolicy = MobileAppReleasePolicy.Create(
                MobilePlatform.Ios,
                "2.2.0",
                "1.5.0",
                44,
                MobileUpdatePolicyType.Optional,
                "https://apps.apple.com/app/taboor",
                "Notes",
                "ملاحظات",
                "Msg",
                "رسالة",
                true,
                null,
                "Admin");
            duePolicy.Schedule(DateTime.UtcNow.AddMinutes(-1), null, "Admin");
            db.MobileAppReleasePolicies.Add(duePolicy);
            await db.SaveChangesAsync();

            var activatedCount = await svc.ProcessScheduledPoliciesAsync();
            Assert.True(activatedCount >= 1);

            var overview = await svc.GetPlatformOverviewAsync(MobilePlatform.Ios);
            Assert.NotNull(overview.EffectiveActivePolicy);
            Assert.Equal("2.2.0", overview.EffectiveActivePolicy!.LatestVersion);

            // Cannot schedule an already Active policy
            await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
                svc.ScheduleAsync(duePolicy.Id, new ScheduleMobilePolicyRequest(DateTime.UtcNow.AddHours(1), true, duePolicy.ConcurrencyStamp), null, "Admin"));
        }

        // HTTP GET overview endpoint
        var ovHttp = await adminClient.GetAsync("/api/platform/settings/mobile-app/Ios");
        Assert.Equal(HttpStatusCode.OK, ovHttp.StatusCode);
    }
}
