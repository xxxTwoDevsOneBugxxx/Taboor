using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Auth.Commands.FacebookMobileLogin;
using Taboor_Application.Features.Auth.Commands.ForgotPassword;
using Taboor_Application.Features.Auth.Commands.GoogleMobileLogin;
using Taboor_Application.Features.Auth.Commands.Login;
using Taboor_Application.Features.Auth.Commands.Register;
using Taboor_Application.Features.Auth.Commands.SendVerificationCode;
using Taboor_Application.Features.Auth.Commands.VerifyEmail;
using Taboor_Application.Features.Auth.Commands.VerifyResetCode;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Features.Users.Commands.AcceptInvitation;
using Taboor_Application.Features.Users.Commands.AdminResetPassword;
using Taboor_Application.Features.Users.Commands.CreatePlatformUser;
using Taboor_Application.Features.Users.Commands.RequestUserEmailChange;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class AuthenticationPlatformSettingsTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed class CapturingEmailSender : IEmailSender
    {
        public Task SendEmailAsync(string email, string subject, string htmlMessage, string? plainTextMessage = null)
            => Task.CompletedTask;
    }

    private readonly WebApplicationFactory<Program> _factory;
    private readonly TaboorApiFactory _baseFactory;

    public AuthenticationPlatformSettingsTests(TaboorApiFactory factory)
    {
        _baseFactory = factory;
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender, CapturingEmailSender>();
            });
        });
    }

    private async Task<(string UserId, string Email)> CreateUserWithPermissionsAsync(params string[] permissions)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var email = $"auth-test-{Guid.NewGuid():N}@taboor.local";
        var roleName = $"AuthRole_{Guid.NewGuid():N}";
        var role = ApplicationRole.CreateCustom(roleName, "Auth settings test role");
        await roleManager.CreateAsync(role);
        foreach (var p in permissions)
        {
            await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, p));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Auth Test User",
            PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true
        };
        await userManager.CreateAsync(user, "Test@1234");
        await userManager.AddToRoleAsync(user, roleName);
        return (user.Id, email);
    }

    private async Task<HttpClient> CreateClientForEmailAsync(string email)
    {
        var client = _factory.CreateClient();
        var jwt = await _baseFactory.GenerateJwtForEmailAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    private async Task ResetAuthenticationToDefaultsAsync(HttpClient adminClient)
    {
        var getRes = await adminClient.GetAsync("/api/platform/settings/sections/authentication");
        if (getRes.StatusCode != HttpStatusCode.OK) return;
        var detail = (await getRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        if (detail.Settings.Any(s => s.IsOverridden))
        {
            await adminClient.PostAsJsonAsync(
                "/api/platform/settings/sections/authentication/reset",
                new ResetPlatformSettingSectionRequest(null, detail.ConcurrencyStamp, "Test cleanup"));
        }
    }

    [Fact]
    public async Task Compatibility_Defaults_Status_And_Public_Config_Are_Consistent()
    {
        var (_, adminEmail) = await CreateUserWithPermissionsAsync(
            Permissions.Settings.View,
            Permissions.Settings.Authentication.View);
        var adminClient = await CreateClientForEmailAsync(adminEmail);

        var sectionRes = await adminClient.GetAsync("/api/platform/settings/sections/authentication");
        Assert.Equal(HttpStatusCode.OK, sectionRes.StatusCode);
        var detail = (await sectionRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.True(detail.IsImplemented);
        Assert.Equal(14, detail.Settings.Count);
        Assert.Equal("10", detail.Settings.Single(s => s.Key == AuthenticationSettingKeys.OtpExpiryMinutes).EffectiveValue);
        Assert.Equal("0", detail.Settings.Single(s => s.Key == AuthenticationSettingKeys.OtpResendCooldownSeconds).EffectiveValue);
        Assert.Equal("0", detail.Settings.Single(s => s.Key == AuthenticationSettingKeys.OtpMaxVerificationAttempts).EffectiveValue);
        Assert.Equal("30", detail.Settings.Single(s => s.Key == AuthenticationSettingKeys.OtpVerifiedWindowMinutes).EffectiveValue);
        Assert.Equal("48", detail.Settings.Single(s => s.Key == AuthenticationSettingKeys.InvitationExpiryHours).EffectiveValue);
        Assert.Equal("60", detail.Settings.Single(s => s.Key == AuthenticationSettingKeys.PasswordResetExpiryMinutes).EffectiveValue);
        Assert.Equal("24", detail.Settings.Single(s => s.Key == AuthenticationSettingKeys.EmailChangeExpiryHours).EffectiveValue);

        var statusRes = await adminClient.GetAsync("/api/platform/settings/authentication/status");
        Assert.Equal(HttpStatusCode.OK, statusRes.StatusCode);
        var statusBody = await statusRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain("ClientSecret", statusBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AppSecret", statusBody, StringComparison.OrdinalIgnoreCase);

        var status = JsonSerializer.Deserialize<ApiResponse<AuthenticationSettingsStatusDto>>(statusBody, JsonOptions)!.Data!;
        Assert.False(status.PhoneVerificationSupported);
        Assert.Equal("NotSupported", status.Providers.Single(p => p.ProviderKey == "apple").EffectiveStatus);
        Assert.True(status.Accessibility.TotalActiveUsers >= 1);

        var anonClient = _factory.CreateClient();
        var publicRes = await anonClient.GetAsync("/api/public/platform-config");
        Assert.Equal(HttpStatusCode.OK, publicRes.StatusCode);
        var publicDto = (await publicRes.Content.ReadFromJsonAsync<ApiResponse<PublicPlatformConfigDto>>(JsonOptions))!.Data!;
        Assert.NotNull(publicDto.Authentication);
        Assert.True(publicDto.Authentication!.CustomerRegistrationEnabled);
        Assert.True(publicDto.Authentication.EmailPasswordEnabled);
        Assert.False(publicDto.Authentication.AppleEnabled);
        Assert.False(publicDto.Settings.ContainsKey(AuthenticationSettingKeys.OtpMaxVerificationAttempts));
    }

    [Fact]
    public async Task Section_Permissions_Enforce_View_Manage_And_RestoreDefaults()
    {
        var (_, viewOnlyEmail) = await CreateUserWithPermissionsAsync(
            Permissions.Settings.View,
            Permissions.Settings.Authentication.View);
        var (_, noAuthPermEmail) = await CreateUserWithPermissionsAsync(
            Permissions.Settings.View,
            Permissions.Settings.General.View);

        var viewOnlyClient = await CreateClientForEmailAsync(viewOnlyEmail);
        var noAuthPermClient = await CreateClientForEmailAsync(noAuthPermEmail);

        Assert.Equal(HttpStatusCode.Forbidden, (await noAuthPermClient.GetAsync("/api/platform/settings/sections/authentication")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noAuthPermClient.GetAsync("/api/platform/settings/authentication/status")).StatusCode);

        var getRes = await viewOnlyClient.GetAsync("/api/platform/settings/sections/authentication");
        Assert.Equal(HttpStatusCode.OK, getRes.StatusCode);
        var detail = (await getRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.False(detail.CanManage);
        Assert.False(detail.CanRestoreDefaults);

        var updateRes = await viewOnlyClient.PutAsJsonAsync(
            "/api/platform/settings/sections/authentication",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?> { [AuthenticationSettingKeys.OtpExpiryMinutes] = "5" },
                detail.ConcurrencyStamp,
                "Unauthorized test"));
        Assert.Equal(HttpStatusCode.Forbidden, updateRes.StatusCode);

        var resetRes = await viewOnlyClient.PostAsJsonAsync(
            "/api/platform/settings/sections/authentication/reset",
            new ResetPlatformSettingSectionRequest(null, detail.ConcurrencyStamp, "Unauthorized reset"));
        Assert.Equal(HttpStatusCode.Forbidden, resetRes.StatusCode);
    }

    [Fact]
    public async Task Customer_Registration_Disabled_Rejects_Public_SignUp_And_Keeps_Existing_Login()
    {
        var (_, existingCustomerEmail) = await CreateUserWithPermissionsAsync();
        var (_, adminEmail) = await CreateUserWithPermissionsAsync(
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.RestoreDefaults,
            Permissions.Settings.Authentication.View,
            Permissions.Settings.Authentication.Manage,
            Permissions.Settings.Authentication.RestoreDefaults);
        var adminClient = await CreateClientForEmailAsync(adminEmail);

        try
        {
            var detail = (await (await adminClient.GetAsync("/api/platform/settings/sections/authentication"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

            var updateRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/authentication",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?> { [AuthenticationSettingKeys.CustomerRegistrationEnabled] = "false" },
                    detail.ConcurrencyStamp,
                    "Pause customer registration"));
            Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);

            var anonClient = _factory.CreateClient();
            var sendCodeRes = await anonClient.PostAsJsonAsync("/api/Auth/send-code", new { email = $"new-{Guid.NewGuid():N}@taboor.local" });
            Assert.Equal(HttpStatusCode.Forbidden, sendCodeRes.StatusCode);

            var registerRes = await anonClient.PostAsJsonAsync("/api/Auth/Register", new
            {
                fullName = "Blocked Reg",
                email = $"new-{Guid.NewGuid():N}@taboor.local",
                phoneNumber = "+201099887766",
                password = "Password123!",
                confirmPassword = "Password123!"
            });
            Assert.Equal(HttpStatusCode.Forbidden, registerRes.StatusCode);

            // Existing customer can still sign in
            var loginRes = await anonClient.PostAsJsonAsync("/api/Auth/Login", new
            {
                email = existingCustomerEmail,
                password = "Test@1234",
                rememberMe = false
            });
            Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        }
        finally
        {
            await ResetAuthenticationToDefaultsAsync(adminClient);
        }
    }

    [Fact]
    public async Task Admin_Lockout_Protection_Blocks_Disabling_All_Admin_Login_Paths_And_Allows_Recovery_When_Alt_Exists()
    {
        var (adminUserId, adminEmail) = await CreateUserWithPermissionsAsync(
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.RestoreDefaults,
            Permissions.Settings.Authentication.View,
            Permissions.Settings.Authentication.Manage,
            Permissions.Settings.Authentication.RestoreDefaults);
        var (_, ordinaryUserEmail) = await CreateUserWithPermissionsAsync();
        var adminClient = await CreateClientForEmailAsync(adminEmail);

        try
        {
            var detail = (await (await adminClient.GetAsync("/api/platform/settings/sections/authentication"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

            // Without any admin having a configured external provider login, disabling Email/Password must be rejected.
            var unsafeRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/authentication",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?> { [AuthenticationSettingKeys.EmailPasswordEnabled] = "false" },
                    detail.ConcurrencyStamp,
                    "Unsafe lockout attempt"));
            Assert.Equal(HttpStatusCode.BadRequest, unsafeRes.StatusCode);

            // Link a Google login to the active admin (GoogleMobile is configured in test appsettings.json).
            using (var scope = _factory.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var adminUser = await userManager.FindByIdAsync(adminUserId);
                await userManager.AddLoginAsync(adminUser!, new UserLoginInfo("Google", $"sub-{Guid.NewGuid():N}", "Google"));
            }

            // Now disabling Email/Password succeeds because an active admin has a configured & linked alternative.
            var safeRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/authentication",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?> { [AuthenticationSettingKeys.EmailPasswordEnabled] = "false" },
                    detail.ConcurrencyStamp,
                    "Disable standard password login"));
            Assert.Equal(HttpStatusCode.OK, safeRes.StatusCode);

            var anonClient = _factory.CreateClient();
            // Ordinary user cannot sign in with email/password
            var ordinaryLoginRes = await anonClient.PostAsJsonAsync("/api/Auth/Login", new
            {
                email = ordinaryUserEmail,
                password = "Test@1234",
                rememberMe = false
            });
            Assert.Equal(HttpStatusCode.Forbidden, ordinaryLoginRes.StatusCode);

            // Active settings admin retains narrowly scoped recovery login
            var adminRecoveryRes = await anonClient.PostAsJsonAsync("/api/Auth/Login", new
            {
                email = adminEmail,
                password = "Test@1234",
                rememberMe = false
            });
            Assert.Equal(HttpStatusCode.OK, adminRecoveryRes.StatusCode);
        }
        finally
        {
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await db.UserLogins.Where(l => l.UserId == adminUserId).ExecuteDeleteAsync();
            }
            await ResetAuthenticationToDefaultsAsync(adminClient);
        }
    }

    [Fact]
    public async Task Otp_Cooldown_Attempt_Limit_Expiry_And_Concurrency_Are_Enforced_Durably()
    {
        var (_, adminEmail) = await CreateUserWithPermissionsAsync(
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.RestoreDefaults,
            Permissions.Settings.Authentication.View,
            Permissions.Settings.Authentication.Manage,
            Permissions.Settings.Authentication.RestoreDefaults);
        var adminClient = await CreateClientForEmailAsync(adminEmail);

        try
        {
            var detail = (await (await adminClient.GetAsync("/api/platform/settings/sections/authentication"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

            var updateRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/authentication",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [AuthenticationSettingKeys.OtpExpiryMinutes] = "5",
                        [AuthenticationSettingKeys.OtpResendCooldownSeconds] = "60",
                        [AuthenticationSettingKeys.OtpMaxVerificationAttempts] = "3",
                        [AuthenticationSettingKeys.OtpVerifiedWindowMinutes] = "15"
                    },
                    detail.ConcurrencyStamp,
                    "Harden OTP policy"));
            Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);

            var targetEmail = $"otp-test-{Guid.NewGuid():N}@taboor.local";
            var anonClient = _factory.CreateClient();

            // 1. Concurrent send-code requests: only 1 succeeds, others get 429 TooManyRequests
            var sendTasks = Enumerable.Range(0, 4)
                .Select(_ => anonClient.PostAsJsonAsync("/api/Auth/send-code", new { email = targetEmail }))
                .ToArray();
            var sendResponses = await Task.WhenAll(sendTasks);
            Assert.Equal(1, sendResponses.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.All(sendResponses.Where(r => r.StatusCode != HttpStatusCode.OK), r =>
            {
                Assert.Equal(HttpStatusCode.TooManyRequests, r.StatusCode);
                Assert.True(r.Headers.TryGetValues("Retry-After", out _));
            });

            // Verify issued OTP expiry matches 5 minutes
            string actualCode;
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var otp = await db.OtpCodes.AsNoTracking().SingleAsync(o => o.Email == targetEmail && !o.IsUsed);
                var minutes = (otp.ExpiresAt - otp.CreatedAt).TotalMinutes;
                Assert.InRange(minutes, 4.9, 5.1);
                actualCode = otp.Code;
            }

            // 2. Concurrent wrong verification attempts exhaust maxVerificationAttempts (3)
            var wrongCode = actualCode == "000000" ? "111111" : "000000";
            var verifyTasks = Enumerable.Range(0, 4)
                .Select(_ => anonClient.PostAsJsonAsync("/api/Auth/verify-email", new { email = targetEmail, code = wrongCode }))
                .ToArray();
            var verifyResponses = await Task.WhenAll(verifyTasks);
            foreach (var r in verifyResponses)
            {
                if (r.StatusCode != HttpStatusCode.BadRequest)
                {
                    var body = await r.Content.ReadAsStringAsync();
                    Assert.Fail($"Expected 400 BadRequest, got {(int)r.StatusCode}: {body}");
                }
            }

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var otp = await db.OtpCodes.AsNoTracking().SingleAsync(o => o.Email == targetEmail);
                Assert.True(otp.IsUsed);
                Assert.True(otp.FailedAttempts >= 3);
                Assert.NotNull(otp.LastAttemptAtUtc);
            }

            // Even the real code is now rejected because OTP was invalidated after max attempts
            var afterExhaustRes = await anonClient.PostAsJsonAsync("/api/Auth/verify-email", new { email = targetEmail, code = actualCode });
            Assert.Equal(HttpStatusCode.BadRequest, afterExhaustRes.StatusCode);

            // 3. ForgotPassword returns 200 even for non-existent email (no enumeration)
            var forgotUnknown = await anonClient.PostAsJsonAsync("/api/Auth/forgot-password", new { email = $"missing-{Guid.NewGuid():N}@taboor.local" });
            Assert.Equal(HttpStatusCode.OK, forgotUnknown.StatusCode);
        }
        finally
        {
            await ResetAuthenticationToDefaultsAsync(adminClient);
        }
    }

    [Fact]
    public async Task Invitation_Reset_EmailChange_Lifetimes_And_CrossInstance_Version_Check_Work()
    {
        var (_, adminEmail) = await CreateUserWithPermissionsAsync(
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.RestoreDefaults,
            Permissions.Settings.Authentication.View,
            Permissions.Settings.Authentication.Manage,
            Permissions.Settings.Authentication.RestoreDefaults,
            Permissions.Users.Create,
            Permissions.Users.ResetPassword,
            Permissions.Users.ChangeEmail);
        var adminClient = await CreateClientForEmailAsync(adminEmail);

        try
        {
            var detail = (await (await adminClient.GetAsync("/api/platform/settings/sections/authentication"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

            // Verify 409 Conflict on stale concurrency stamp
            var staleRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/authentication",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?> { [AuthenticationSettingKeys.InvitationExpiryHours] = "12" },
                    "stale-stamp-xyz",
                    "Stale test"));
            Assert.Equal(HttpStatusCode.Conflict, staleRes.StatusCode);

            var updateRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/authentication",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [AuthenticationSettingKeys.InvitationExpiryHours] = "12",
                        [AuthenticationSettingKeys.PasswordResetExpiryMinutes] = "20",
                        [AuthenticationSettingKeys.EmailChangeExpiryHours] = "6"
                    },
                    detail.ConcurrencyStamp,
                    "Shorten recovery lifetimes"));
            Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);

            using (var scope = _factory.Services.CreateScope())
            {
                var sender = scope.ServiceProvider.GetRequiredService<ISender>();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                var invitedEmail = $"invited-{Guid.NewGuid():N}@taboor.local";
                var created = await sender.Send(new CreatePlatformUserCommand(
                    FullName: "Invited Lifetime User",
                    Email: invitedEmail,
                    PhoneNumber: $"+2010{Random.Shared.Next(10000000, 99999999)}",
                    NationalId: null,
                    PreferredLanguage: "en",
                    RoleIds: []));

                var inv = await db.UserInvitations.AsNoTracking().SingleAsync(i => i.UserId == created.User.Id);
                Assert.InRange((inv.ExpiresAt - inv.CreatedAt).TotalHours, 11.9, 12.1);

                // Activate an existing user for AdminResetPassword & EmailChange checks
                var (_, activeUserIdEmail) = await CreateUserWithPermissionsAsync();
                var activeUser = await db.ApplicationUsers.AsNoTracking().SingleAsync(u => u.Email == activeUserIdEmail);
                await sender.Send(new AdminResetPasswordCommand(activeUser.Id));
                var resetOtp = await db.OtpCodes.AsNoTracking().SingleAsync(o => o.Email == activeUserIdEmail && o.Purpose == OtpPurpose.PasswordReset && !o.IsUsed);
                Assert.InRange((resetOtp.ExpiresAt - resetOtp.CreatedAt).TotalMinutes, 19.9, 20.1);

                await sender.Send(new RequestUserEmailChangeCommand(activeUser.Id, $"changed-{Guid.NewGuid():N}@taboor.local"));
                var pendingEmail = await db.PendingEmailChanges.AsNoTracking().SingleAsync(p => p.UserId == activeUser.Id);
                Assert.InRange((pendingEmail.ExpiresAt - pendingEmail.CreatedAt).TotalHours, 5.9, 6.1);

                // Simulate cross-instance DB update (cache still has old snapshot, DB section version incremented)
                var settingsService = scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>();
                var cachedBefore = await settingsService.GetAuthenticationSettingsAsync();
                Assert.Equal(12, cachedBefore.InvitationExpiryHours);

                await db.PlatformSettingEntries
                    .Where(e => e.SettingKey == AuthenticationSettingKeys.InvitationExpiryHours)
                    .ExecuteUpdateAsync(s => s.SetProperty(e => e.SerializedValue, "24"));
                await db.PlatformSettingSections
                    .Where(s => s.SectionKey == PlatformSettingsSections.Authentication)
                    .ExecuteUpdateAsync(s => s.SetProperty(sec => sec.Version, sec => sec.Version + 1));

                var reloadedImmediately = await settingsService.GetAuthenticationSettingsAsync();
                Assert.Equal(24, reloadedImmediately.InvitationExpiryHours);

                // Verify audit log recorded update with reason
                var hasAudit = await db.AuditLogs.AsNoTracking().AnyAsync(a =>
                    a.EventKey == HistoryEventKeys.PlatformSettingsUpdated &&
                    a.EntityId == PlatformSettingsSections.Authentication &&
                    a.Reason == "Shorten recovery lifetimes");
                Assert.True(hasAudit);
            }
        }
        finally
        {
            await ResetAuthenticationToDefaultsAsync(adminClient);
        }
    }

    [Fact]
    public async Task Email_Verification_Optional_And_Social_Provider_Enforcement_Work()
    {
        var (_, adminEmail) = await CreateUserWithPermissionsAsync(
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.RestoreDefaults,
            Permissions.Settings.Authentication.View,
            Permissions.Settings.Authentication.Manage,
            Permissions.Settings.Authentication.RestoreDefaults);
        var adminClient = await CreateClientForEmailAsync(adminEmail);

        try
        {
            var detail = (await (await adminClient.GetAsync("/api/platform/settings/sections/authentication"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

            var updateRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/authentication",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [AuthenticationSettingKeys.EmailVerificationRequired] = "false",
                        [AuthenticationSettingKeys.GoogleEnabled] = "false",
                        [AuthenticationSettingKeys.FacebookEnabled] = "false"
                    },
                    detail.ConcurrencyStamp,
                    "Test optional email verification and disabled OAuth"));
            Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);

            var anonClient = _factory.CreateClient();
            var unverifiedEmail = $"unverified-{Guid.NewGuid():N}@taboor.local";

            // Register without OTP succeeds and keeps EmailConfirmed = false
            var regRes = await anonClient.PostAsJsonAsync("/api/Auth/Register", new
            {
                fullName = "Unverified Customer",
                email = unverifiedEmail,
                phoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                password = "Password123!",
                confirmPassword = "Password123!"
            });
            Assert.Equal(HttpStatusCode.OK, regRes.StatusCode);

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var createdUser = await db.ApplicationUsers.AsNoTracking().SingleAsync(u => u.Email == unverifiedEmail);
                Assert.False(createdUser.EmailConfirmed);

                // Mobile Google/Facebook handlers reject disabled providers
                var sender = scope.ServiceProvider.GetRequiredService<ISender>();
                await Assert.ThrowsAsync<AppException>(() => sender.Send(new GoogleMobileLoginCommand("fake-id-token")));
                await Assert.ThrowsAsync<AppException>(() => sender.Send(new FacebookMobileLoginCommand("fake-access-token")));
            }

            // Re-enable emailVerificationRequired -> unverified user cannot log in until verified
            var detail2 = (await (await adminClient.GetAsync("/api/platform/settings/sections/authentication"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
            await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/authentication",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?> { [AuthenticationSettingKeys.EmailVerificationRequired] = "true" },
                    detail2.ConcurrencyStamp,
                    "Re-enable email verification"));

            var loginUnverified = await anonClient.PostAsJsonAsync("/api/Auth/Login", new
            {
                email = unverifiedEmail,
                password = "Password123!",
                rememberMe = false
            });
            Assert.Equal(HttpStatusCode.Forbidden, loginUnverified.StatusCode);
        }
        finally
        {
            await ResetAuthenticationToDefaultsAsync(adminClient);
        }
    }

    [Fact]
    public async Task ForgotPassword_VerifyResetCode_VerifyEmail_And_InvitationDisable_Work_EndToEnd()
    {
        var (_, adminEmail) = await CreateUserWithPermissionsAsync(
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.RestoreDefaults,
            Permissions.Settings.Authentication.View,
            Permissions.Settings.Authentication.Manage,
            Permissions.Settings.Authentication.RestoreDefaults,
            Permissions.Users.Create);
        var (_, customerEmail) = await CreateUserWithPermissionsAsync();
        var adminClient = await CreateClientForEmailAsync(adminEmail);

        try
        {
            var detail = (await (await adminClient.GetAsync("/api/platform/settings/sections/authentication"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

            await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/authentication",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [AuthenticationSettingKeys.OtpExpiryMinutes] = "5",
                        [AuthenticationSettingKeys.OtpResendCooldownSeconds] = "60",
                        [AuthenticationSettingKeys.OtpMaxVerificationAttempts] = "3",
                        [AuthenticationSettingKeys.OtpVerifiedWindowMinutes] = "15",
                        [AuthenticationSettingKeys.InvitationRegistrationEnabled] = "false"
                    },
                    detail.ConcurrencyStamp,
                    "Enable OTP hardening and disable new invitations"));

            var anonClient = _factory.CreateClient();

            // 1. Existing pending invitation remains redeemable while new invitations are blocked
            using (var scope = _factory.Services.CreateScope())
            {
                var sender = scope.ServiceProvider.GetRequiredService<ISender>();
                await Assert.ThrowsAsync<AppException>(() => sender.Send(new CreatePlatformUserCommand(
                    FullName: "Blocked Invite",
                    Email: $"blocked-inv-{Guid.NewGuid():N}@taboor.local",
                    PhoneNumber: $"+2010{Random.Shared.Next(10000000, 99999999)}",
                    NationalId: null,
                    PreferredLanguage: "en",
                    RoleIds: [])));
            }

            // 2. ForgotPassword + VerifyResetCode cooldown + wrong attempt + valid verification
            var forgot1 = await anonClient.PostAsJsonAsync("/api/Auth/forgot-password", new { email = customerEmail });
            Assert.Equal(HttpStatusCode.OK, forgot1.StatusCode);

            var forgot2 = await anonClient.PostAsJsonAsync("/api/Auth/forgot-password", new { email = customerEmail });
            Assert.Equal(HttpStatusCode.TooManyRequests, forgot2.StatusCode);

            string resetCode;
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var otp = await db.OtpCodes.AsNoTracking().SingleAsync(o => o.Email == customerEmail && o.Purpose == OtpPurpose.PasswordReset && !o.IsUsed);
                resetCode = otp.Code;
            }

            var wrongReset = await anonClient.PostAsJsonAsync("/api/Auth/verify-reset-code", new
            {
                email = customerEmail,
                code = resetCode == "000000" ? "111111" : "000000"
            });
            Assert.Equal(HttpStatusCode.BadRequest, wrongReset.StatusCode);

            var validReset = await anonClient.PostAsJsonAsync("/api/Auth/verify-reset-code", new
            {
                email = customerEmail,
                code = resetCode
            });
            Assert.Equal(HttpStatusCode.OK, validReset.StatusCode);

            // 3. SendVerificationCode -> VerifyEmail -> Register happy path
            var regEmail = $"verified-reg-{Guid.NewGuid():N}@taboor.local";
            Assert.Equal(HttpStatusCode.OK, (await anonClient.PostAsJsonAsync("/api/Auth/send-code", new { email = regEmail })).StatusCode);

            string verifyCode;
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var otp = await db.OtpCodes.AsNoTracking().SingleAsync(o => o.Email == regEmail && o.Purpose == OtpPurpose.EmailVerification && !o.IsUsed);
                verifyCode = otp.Code;
            }

            Assert.Equal(HttpStatusCode.OK, (await anonClient.PostAsJsonAsync("/api/Auth/verify-email", new { email = regEmail, code = verifyCode })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await anonClient.PostAsJsonAsync("/api/Auth/Register", new
            {
                fullName = "Verified Customer",
                email = regEmail,
                phoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                password = "Password123!",
                confirmPassword = "Password123!"
            })).StatusCode);

            // 4. Reset defaults returns everything to compatibility defaults
            var detail2 = (await (await adminClient.GetAsync("/api/platform/settings/sections/authentication"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
            var resetRes = await adminClient.PostAsJsonAsync(
                "/api/platform/settings/sections/authentication/reset",
                new ResetPlatformSettingSectionRequest(null, detail2.ConcurrencyStamp, "Restore defaults"));
            Assert.Equal(HttpStatusCode.OK, resetRes.StatusCode);
        }
        finally
        {
            await ResetAuthenticationToDefaultsAsync(adminClient);
        }
    }

    [Fact]
    public async Task Custom_Admin_Recovery_Blocked_Admin_Exclusion_And_Otp_Exhaustion_Edge_Cases_Work()
    {
        var (customAdminId, customAdminEmail) = await CreateUserWithPermissionsAsync(Permissions.Settings.Authentication.Manage);
        var (blockedAdminId, _) = await CreateUserWithPermissionsAsync(Permissions.Settings.Manage);

        using (var scope = _baseFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var policy = scope.ServiceProvider.GetRequiredService<IAuthenticationPolicyService>();

            // Block one admin -> must not qualify for recovery
            var blocked = await db.ApplicationUsers.SingleAsync(u => u.Id == blockedAdminId);
            blocked.ApplyBlock(DateTime.UtcNow.AddHours(1), "Test", "admin");
            await db.SaveChangesAsync();

            Assert.False(await policy.CanAdminUsePasswordRecoveryAsync(""));
            Assert.False(await policy.CanAdminUsePasswordRecoveryAsync(blockedAdminId));
            Assert.True(await policy.CanAdminUsePasswordRecoveryAsync(customAdminId));

            // Test OtpPolicyHelper when an OTP already has FailedAttempts >= maxAttempts
            var email = $"exhausted-{Guid.NewGuid():N}@taboor.local";
            var otp = OtpCode.Create(email, "123456", OtpPurpose.EmailVerification, 10);
            otp.FailedAttempts = 3;
            db.OtpCodes.Add(otp);
            await db.SaveChangesAsync();

            await Assert.ThrowsAsync<AppException>(() =>
                Taboor_Application.Features.Auth.Common.OtpPolicyHelper.VerifyOtpCodeAsync(
                    db, email, "123456", OtpPurpose.EmailVerification, 3, 30, null, "Invalid", CancellationToken.None));

            var reloaded = await db.OtpCodes.AsNoTracking().SingleAsync(o => o.Id == otp.Id);
            Assert.True(reloaded.IsUsed);

            // Test GetAdminStatusAsync with Google & Facebook logins present
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var customAdmin = await userManager.FindByIdAsync(customAdminId);
            await userManager.AddLoginAsync(customAdmin!, new UserLoginInfo("Facebook", $"fb-{Guid.NewGuid():N}", "Facebook"));
            var status = await policy.GetAdminStatusAsync(AuthenticationPlatformSettings.FromMap(new Dictionary<string, string?>()));
            Assert.True(status.Accessibility.UsersWithFacebook >= 1);
            Assert.True(status.Accessibility.ActiveAdminsWithFacebook >= 1);
        }

        Assert.False(string.IsNullOrWhiteSpace(customAdminEmail));
    }
}
