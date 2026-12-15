using System.IdentityModel.Tokens.Jwt;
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
using Taboor_Application.Features.Auth.Commands.Login;
using Taboor_Application.Features.Auth.Commands.RefreshToken;
using Taboor_Application.Features.Auth.Commands.Register;
using Taboor_Application.Features.Auth.Commands.ResetPassword;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Features.Settings.Security;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Features.Users.Commands.RevokeAllUserSessions;
using Taboor_Application.Features.Users.Commands.RevokeUserSession;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class SecurityPlatformSettingsTests : IClassFixture<TaboorApiFactory>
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

    private readonly TaboorApiFactory _baseFactory;
    private readonly WebApplicationFactory<Program> _factory;

    public SecurityPlatformSettingsTests(TaboorApiFactory factory)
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

    private async Task ResetSecuritySectionToDefaultsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var settingsService = scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>();
        var detail = await settingsService.GetSectionDetailAsync(
            PlatformSettingsSections.Security,
            canManage: true,
            canRestoreDefaults: true);

        await settingsService.ResetSectionAsync(
            PlatformSettingsSections.Security,
            settingKeys: null,
            expectedConcurrencyStamp: detail.ConcurrencyStamp,
            reason: "Test cleanup reset",
            actorUserId: null,
            actorDisplayName: "Test Runner",
            canManage: true,
            canRestoreDefaults: true);
    }

    private async Task<HttpClient> CreateClientForEmailAsync(string email)
    {
        var client = _factory.CreateClient();
        var jwt = await _baseFactory.GenerateJwtForEmailAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    private async Task<PlatformSettingSectionDetailDto> UpdateSecurityAsync(
        Dictionary<string, string?> values,
        string reason = "Automated security test")
    {
        using var scope = _factory.Services.CreateScope();
        var settingsService = scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>();
        var detail = await settingsService.GetSectionDetailAsync(
            PlatformSettingsSections.Security,
            canManage: true,
            canRestoreDefaults: true);

        return await settingsService.UpdateSectionAsync(
            PlatformSettingsSections.Security,
            values,
            detail.ConcurrencyStamp,
            reason,
            actorUserId: null,
            actorDisplayName: "Test Admin",
            canManage: true,
            canRestoreDefaults: true);
    }

    private async Task<(string UserId, string Email)> CreateUserAsync(
        string password = "User@1234",
        params string[] permissions)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var email = $"sec-test-{Guid.NewGuid():N}@taboor.local";
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Security Test User",
            PhoneNumber = $"010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true,
            PreferredLanguage = "en",
            CreatedAt = DateTime.UtcNow
        };
        var res = await userManager.CreateAsync(user, password);
        Assert.True(res.Succeeded, string.Join(";", res.Errors.Select(e => e.Description)));

        if (permissions.Length > 0)
        {
            var roleName = $"SecRole_{Guid.NewGuid():N}";
            var role = ApplicationRole.CreateCustom(roleName, "Security test role");
            await roleManager.CreateAsync(role);
            foreach (var p in permissions)
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, p));
            }
            await userManager.AddToRoleAsync(user, roleName);
        }
        else
        {
            await userManager.AddToRoleAsync(user, SD.Customer);
        }

        return (user.Id, email);
    }

    [Fact]
    public async Task Defaults_Are_Compatible_And_Public_Config_Hides_Internal_Security_Fields()
    {
        await ResetSecuritySectionToDefaultsAsync();

        using (var scope = _factory.Services.CreateScope())
        {
            var settingsService = scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>();
            var sec = await settingsService.GetSecuritySettingsAsync();

            Assert.Equal(8, sec.PasswordMinLength);
            Assert.Equal(128, sec.PasswordMaxLength);
            Assert.True(sec.PasswordRequireUppercase);
            Assert.False(sec.PasswordRequireLowercase);
            Assert.True(sec.PasswordRequireDigit);
            Assert.False(sec.PasswordRequireNonAlphanumeric);
            Assert.False(sec.PasswordRejectCommonPasswords);
            Assert.Equal(0, sec.PasswordHistoryCount);
            Assert.True(sec.AccountLockoutEnabled);
            Assert.Equal(10, sec.MaxFailedLoginAttempts);
            Assert.Equal(120, sec.AccountLockoutMinutes);
            Assert.Equal(15, sec.AccessTokenExpiryMinutes);
            Assert.Equal(7, sec.RefreshTokenExpiryDays);
            Assert.Equal(30, sec.RememberMeExpiryDays);
            Assert.Null(sec.MaxConcurrentSessions);
            Assert.False(sec.NotifyNewSession);
            Assert.True(sec.NotifyPasswordChanged);
            Assert.True(sec.NotifyAccountLockout);
            Assert.True(sec.NotifySessionRevoked);
        }

        var anonClient = _factory.CreateClient();
        var publicRes = await anonClient.GetAsync("/api/public/platform-config");
        Assert.Equal(HttpStatusCode.OK, publicRes.StatusCode);
        var publicJson = await publicRes.Content.ReadAsStringAsync();
        var publicConfig = JsonSerializer.Deserialize<ApiResponse<PublicPlatformConfigDto>>(publicJson, JsonOptions)!.Data!;

        Assert.NotNull(publicConfig.Security);
        Assert.Equal(8, publicConfig.Security!.PasswordMinLength);
        Assert.Equal(128, publicConfig.Security.PasswordMaxLength);
        Assert.True(publicConfig.Security.PasswordRequireUppercase);
        Assert.False(publicConfig.Security.PasswordRequireLowercase);
        Assert.True(publicConfig.Security.PasswordRequireDigit);
        Assert.False(publicConfig.Security.PasswordRequireNonAlphanumeric);

        Assert.NotNull(publicConfig.Authentication);
        Assert.False(publicConfig.Authentication!.BusinessRegistrationAvailable);

        // Internal settings must never be exposed in public config
        Assert.DoesNotContain("passwordHistoryCount", publicJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("maxFailedLoginAttempts", publicJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("accessTokenExpiryMinutes", publicJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Validation_Rejects_Invalid_Cross_Field_And_Missing_Reason_And_Enforces_Concurrency_And_Permissions()
    {
        await ResetSecuritySectionToDefaultsAsync();

        // Unauthorized user cannot read or update
        var (_, viewerEmail) = await CreateUserAsync(
            permissions: [Permissions.Settings.View, Permissions.Settings.Security.View]);
        var (_, noPermEmail) = await CreateUserAsync();

        var noPermClient = await CreateClientForEmailAsync(noPermEmail);
        var noPermRes = await noPermClient.GetAsync("/api/platform/settings/sections/security");
        Assert.Equal(HttpStatusCode.Forbidden, noPermRes.StatusCode);

        var viewerClient = await CreateClientForEmailAsync(viewerEmail);
        var viewerGet = await viewerClient.GetAsync("/api/platform/settings/sections/security");
        Assert.Equal(HttpStatusCode.OK, viewerGet.StatusCode);

        var viewerDetail = (await viewerGet.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        var viewerPut = await viewerClient.PutAsJsonAsync("/api/platform/settings/sections/security", new
        {
            values = new Dictionary<string, string?> { [SecuritySettingKeys.PasswordMinLength] = "10" },
            expectedConcurrencyStamp = viewerDetail.ConcurrencyStamp,
            reason = "Should be forbidden"
        });
        Assert.Equal(HttpStatusCode.Forbidden, viewerPut.StatusCode);

        var adminClient = await CreateClientForEmailAsync("admin@taboor.com");

        // Missing reason on high-impact security change (e.g. disabling lockout) -> 400
        var missingReasonRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/security", new
        {
            values = new Dictionary<string, string?> { [SecuritySettingKeys.AccountLockoutEnabled] = "false" },
            expectedConcurrencyStamp = viewerDetail.ConcurrencyStamp,
            reason = ""
        });
        Assert.Equal(HttpStatusCode.BadRequest, missingReasonRes.StatusCode);

        // Min > Max -> 400
        var minGtMaxRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/security", new
        {
            values = new Dictionary<string, string?>
            {
                [SecuritySettingKeys.PasswordMinLength] = "32",
                [SecuritySettingKeys.PasswordMaxLength] = "24"
            },
            expectedConcurrencyStamp = viewerDetail.ConcurrencyStamp,
            reason = "Invalid bounds"
        });
        Assert.Equal(HttpStatusCode.BadRequest, minGtMaxRes.StatusCode);

        // RememberMe < RefreshToken -> 400
        var remLtRefRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/security", new
        {
            values = new Dictionary<string, string?>
            {
                [SecuritySettingKeys.RefreshTokenExpiryDays] = "30",
                [SecuritySettingKeys.RememberMeExpiryDays] = "14"
            },
            expectedConcurrencyStamp = viewerDetail.ConcurrencyStamp,
            reason = "Invalid token lifetimes"
        });
        Assert.Equal(HttpStatusCode.BadRequest, remLtRefRes.StatusCode);

        // Valid update succeeds, stale stamp returns 409 Conflict
        var validPut = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/security", new
        {
            values = new Dictionary<string, string?> { [SecuritySettingKeys.PasswordMinLength] = "10" },
            expectedConcurrencyStamp = viewerDetail.ConcurrencyStamp,
            reason = "Increase min length"
        });
        Assert.Equal(HttpStatusCode.OK, validPut.StatusCode);

        var stalePut = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/security", new
        {
            values = new Dictionary<string, string?> { [SecuritySettingKeys.PasswordMinLength] = "12" },
            expectedConcurrencyStamp = viewerDetail.ConcurrencyStamp,
            reason = "Stale update"
        });
        Assert.Equal(HttpStatusCode.Conflict, stalePut.StatusCode);

        await ResetSecuritySectionToDefaultsAsync();
    }

    [Fact]
    public async Task DynamicPasswordValidator_Enforces_Complexity_CommonPasswords_History_And_Preserves_Existing_Users()
    {
        await ResetSecuritySectionToDefaultsAsync();

        // Create user under compatibility defaults
        var (existingUserId, existingEmail) = await CreateUserAsync("WeakPass1");

        // Tighten policy: min 10, require lowercase, digit, uppercase, special, reject common, history=2
        await UpdateSecurityAsync(new Dictionary<string, string?>
        {
            [SecuritySettingKeys.PasswordMinLength] = "10",
            [SecuritySettingKeys.PasswordRequireUppercase] = "true",
            [SecuritySettingKeys.PasswordRequireLowercase] = "true",
            [SecuritySettingKeys.PasswordRequireDigit] = "true",
            [SecuritySettingKeys.PasswordRequireNonAlphanumeric] = "true",
            [SecuritySettingKeys.PasswordRejectCommonPasswords] = "true",
            [SecuritySettingKeys.PasswordHistoryCount] = "2"
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var policyService = scope.ServiceProvider.GetRequiredService<IDynamicPasswordPolicyService>();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // Existing user can still sign in with WeakPass1!
            var loginRes = await sender.Send(new LoginCommand(existingEmail, "WeakPass1"));
            Assert.False(string.IsNullOrWhiteSpace(loginRes.Token));

            var user = await userManager.FindByIdAsync(existingUserId);
            Assert.NotNull(user);

            // Common password rejected
            var commonToken = await userManager.GeneratePasswordResetTokenAsync(user!);
            var commonRes = await userManager.ResetPasswordAsync(user, commonToken, "Password123!");
            Assert.False(commonRes.Succeeded);
            Assert.Contains(commonRes.Errors, e => e.Code == "PasswordTooCommon");

            // Missing special char rejected
            var noSpecialRes = await userManager.ResetPasswordAsync(user, commonToken, "StrongPass12");
            Assert.False(noSpecialRes.Succeeded);
            Assert.Contains(noSpecialRes.Errors, e => e.Code == "PasswordRequiresNonAlphanumeric");

            // Change password to Valid#Pass101 and record history
            var pass1 = "Valid#Pass101";
            var change1 = await userManager.ResetPasswordAsync(user, commonToken, pass1);
            Assert.True(change1.Succeeded);
            await policyService.RecordPasswordHistoryAsync(user.Id, user.PasswordHash, 2);

            // Reusing pass1 should fail
            var token2 = await userManager.GeneratePasswordResetTokenAsync(user);
            var reuseRes = await userManager.ResetPasswordAsync(user, token2, pass1);
            Assert.False(reuseRes.Succeeded);
            Assert.Contains(reuseRes.Errors, e => e.Code == "PasswordReused");

            // Change to pass2, record history
            var pass2 = "Valid#Pass202";
            var change2 = await userManager.ResetPasswordAsync(user, token2, pass2);
            Assert.True(change2.Succeeded);
            await policyService.RecordPasswordHistoryAsync(user.Id, user.PasswordHash, 2);

            // History count is bounded to 2
            var historyCount = await context.UserPasswordHistories.CountAsync(h => h.UserId == user.Id);
            Assert.Equal(2, historyCount);

            // Change to pass3, now pass1 fell out of last-2 window and can be reused
            var pass3 = "Valid#Pass303";
            var token3 = await userManager.GeneratePasswordResetTokenAsync(user);
            Assert.True((await userManager.ResetPasswordAsync(user, token3, pass3)).Succeeded);
            await policyService.RecordPasswordHistoryAsync(user.Id, user.PasswordHash, 2);

            var token4 = await userManager.GeneratePasswordResetTokenAsync(user);
            Assert.True((await userManager.ResetPasswordAsync(user, token4, pass1)).Succeeded);
        }

        await ResetSecuritySectionToDefaultsAsync();
    }

    [Fact]
    public async Task Lockout_TokenLifetimes_SessionLimits_And_SecurityNotifications_Work_At_Runtime()
    {
        await ResetSecuritySectionToDefaultsAsync();

        await UpdateSecurityAsync(new Dictionary<string, string?>
        {
            [SecuritySettingKeys.AccountLockoutEnabled] = "true",
            [SecuritySettingKeys.MaxFailedLoginAttempts] = "3",
            [SecuritySettingKeys.AccountLockoutMinutes] = "45",
            [SecuritySettingKeys.AccessTokenExpiryMinutes] = "40",
            [SecuritySettingKeys.RefreshTokenExpiryDays] = "14",
            [SecuritySettingKeys.RememberMeExpiryDays] = "60",
            [SecuritySettingKeys.MaxConcurrentSessions] = "2",
            [SecuritySettingKeys.NotifyNewSession] = "true",
            [SecuritySettingKeys.NotifyPasswordChanged] = "true",
            [SecuritySettingKeys.NotifyAccountLockout] = "true",
            [SecuritySettingKeys.NotifySessionRevoked] = "true"
        });

        var (userId, email) = await CreateUserAsync("Valid@1234");

        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // 1. Dynamic lockout threshold = 3
            await Assert.ThrowsAsync<AppException>(() => sender.Send(new LoginCommand(email, "Wrong@111")));
            await Assert.ThrowsAsync<AppException>(() => sender.Send(new LoginCommand(email, "Wrong@222")));
            var lockEx = await Assert.ThrowsAsync<AppException>(() => sender.Send(new LoginCommand(email, "Wrong@333")));
            Assert.Equal(ErrorType.Forbidden, lockEx.ErrorType);

            var lockoutNotifExists = await context.PlatformNotifications.AnyAsync(n =>
                n.RecipientUserId == userId &&
                n.EventType == "Security.AccountLockout");
            Assert.True(lockoutNotifExists);

            // Verified OTP password reset clears lockout and sends NotifyPasswordChanged
            context.OtpCodes.Add(new OtpCode
            {
                Email = email.ToLowerInvariant(),
                Code = "654321",
                Purpose = OtpPurpose.PasswordReset,
                IsVerified = true,
                IsUsed = false,
                ExpiresAt = DateTime.UtcNow.AddMinutes(10),
                CreatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();

            await sender.Send(new ResetPasswordCommand(email, "654321", "Reset@1234", "Reset@1234"));

            var pwNotifExists = await context.PlatformNotifications.AnyAsync(n =>
                n.RecipientUserId == userId &&
                n.EventType == "Security.PasswordChanged");
            Assert.True(pwNotifExists);

            // 2. Dynamic JWT & Refresh & RememberMe lifetimes
            var stdLogin = await sender.Send(new LoginCommand(email, "Reset@1234", RememberMe: false));
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(stdLogin.Token);
            var accessMins = (jwt.ValidTo - jwt.ValidFrom).TotalMinutes;
            Assert.InRange(accessMins, 39.5, 40.5);

            var stdDays = (stdLogin.RefreshTokenExpiry - DateTime.UtcNow).TotalDays;
            Assert.InRange(stdDays, 13.8, 14.2);

            var remLogin = await sender.Send(new LoginCommand(email, "Reset@1234", RememberMe: true));
            var remDays = (remLogin.RefreshTokenExpiry - DateTime.UtcNow).TotalDays;
            Assert.InRange(remDays, 59.8, 60.2);

            // Rotation preserves IsRememberMe policy
            var rotatedRem = await sender.Send(new RefreshTokenCommand(remLogin.RefreshToken!));
            Assert.InRange((rotatedRem.RefreshTokenExpiry - DateTime.UtcNow).TotalDays, 59.8, 60.2);

            var rotatedStd = await sender.Send(new RefreshTokenCommand(stdLogin.RefreshToken!));
            Assert.InRange((rotatedStd.RefreshTokenExpiry - DateTime.UtcNow).TotalDays, 13.8, 14.2);

            // 3. MaxConcurrentSessions = 2 rejects 3rd login until a session is revoked
            await Task.Delay(25);
            var maxSessionsEx = await Assert.ThrowsAsync<AppException>(() =>
                sender.Send(new LoginCommand(email, "Reset@1234", RememberMe: false)));
            Assert.Equal(ErrorType.Forbidden, maxSessionsEx.ErrorType);
            Assert.Equal("MAX_CONCURRENT_SESSIONS_REACHED", maxSessionsEx.ErrorCode);

            var activeSessions = await context.RefreshTokens
                .AsNoTracking()
                .Where(rt => rt.UserId == userId && !rt.IsRevoked && !rt.IsUsed && rt.Expiry > DateTime.UtcNow)
                .ToListAsync();
            Assert.Equal(2, activeSessions.Count);

            var newSessionNotifExists = await context.PlatformNotifications.AnyAsync(n =>
                n.RecipientUserId == userId &&
                n.EventType == "Security.NewSession");
            Assert.True(newSessionNotifExists);

            // 4. Admin session revocation sends NotifySessionRevoked and frees capacity
            var sessionToRevoke = activeSessions.First().SessionId;
            await sender.Send(new RevokeUserSessionCommand(userId, sessionToRevoke));

            var thirdLogin = await sender.Send(new LoginCommand(email, "Reset@1234", RememberMe: false));
            Assert.False(string.IsNullOrWhiteSpace(thirdLogin.Token));

            await sender.Send(new RevokeAllUserSessionsCommand(userId));

            var revokedNotifCount = await context.PlatformNotifications.CountAsync(n =>
                n.RecipientUserId == userId &&
                n.EventType == "Security.SessionRevoked");
            Assert.True(revokedNotifCount >= 1);
        }

        await ResetSecuritySectionToDefaultsAsync();
    }

    [Fact]
    public async Task DynamicPasswordValidator_All_Rule_Branches_And_Disabled_Lockout_And_Disabled_Notifications_Work()
    {
        await ResetSecuritySectionToDefaultsAsync();

        await UpdateSecurityAsync(new Dictionary<string, string?>
        {
            [SecuritySettingKeys.PasswordMinLength] = "10",
            [SecuritySettingKeys.PasswordMaxLength] = "32",
            [SecuritySettingKeys.PasswordRequireUppercase] = "true",
            [SecuritySettingKeys.PasswordRequireLowercase] = "true",
            [SecuritySettingKeys.PasswordRequireDigit] = "true",
            [SecuritySettingKeys.PasswordRequireNonAlphanumeric] = "true",
            [SecuritySettingKeys.PasswordHistoryCount] = "0",
            [SecuritySettingKeys.AccountLockoutEnabled] = "false",
            [SecuritySettingKeys.NotifyNewSession] = "false",
            [SecuritySettingKeys.NotifyPasswordChanged] = "false",
            [SecuritySettingKeys.NotifyAccountLockout] = "false",
            [SecuritySettingKeys.NotifySessionRevoked] = "false"
        });

        var (userId, email) = await CreateUserAsync("Valid#Pass10");

        using (var scope = _factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var validator = scope.ServiceProvider.GetRequiredService<IDynamicPasswordPolicyService>() as IPasswordValidator<ApplicationUser>;
            var policyService = scope.ServiceProvider.GetRequiredService<IDynamicPasswordPolicyService>();
            var runtimeService = scope.ServiceProvider.GetRequiredService<ISecurityRuntimeService>();
            var settingsService = scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var user = await userManager.FindByIdAsync(userId);
            Assert.NotNull(user);
            Assert.NotNull(validator);

            // Cover every password rule failure branch
            Assert.False((await validator!.ValidateAsync(userManager, user!, "")).Succeeded);
            Assert.False((await validator.ValidateAsync(userManager, user!, "A1!a")).Succeeded); // TooShort
            Assert.False((await validator.ValidateAsync(userManager, user!, new string('A', 33) + "1!a")).Succeeded); // TooLong
            Assert.False((await validator.ValidateAsync(userManager, user!, "lowercase1!abc")).Succeeded); // RequiresUpper
            Assert.False((await validator.ValidateAsync(userManager, user!, "UPPERCASE1!ABC")).Succeeded); // RequiresLower
            Assert.False((await validator.ValidateAsync(userManager, user!, "NoDigitsHere!Ab")).Succeeded); // RequiresDigit

            // RecordPasswordHistoryAsync with historyCount=0 cleans up safely
            await policyService.RecordPasswordHistoryAsync(userId, user!.PasswordHash, 0);

            // Disabled lockout does not lock after repeated failed attempts
            for (var i = 0; i < 4; i++)
            {
                await Assert.ThrowsAsync<AppException>(() => sender.Send(new LoginCommand(email, "Wrong#Pass99")));
            }
            Assert.False(await userManager.IsLockedOutAsync(user));

            // Disabled notification branches are no-ops
            var sec = await settingsService.GetSecuritySettingsAsync();
            await runtimeService.NotifyNewSessionAsync(user, Guid.NewGuid(), "web", "Chrome", "Windows", sec);
            await runtimeService.NotifyPasswordChangedAsync(user, "noop", sec);
            await runtimeService.NotifyAccountLockoutAsync(user, DateTimeOffset.UtcNow.AddMinutes(10), sec);
            await runtimeService.NotifySessionRevokedAsync(user, "noop", sec);

            var notifCount = await context.PlatformNotifications.CountAsync(n => n.RecipientUserId == userId);
            Assert.Equal(0, notifCount);
        }

        await ResetSecuritySectionToDefaultsAsync();
    }
}
