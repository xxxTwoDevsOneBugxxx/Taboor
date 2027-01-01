using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor_Application.Common;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.General;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class SqlServerSecurityIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed class CapturingEmailSender : IEmailSender
    {
        public ConcurrentBag<(string Email, string Subject, string Html, string? PlainText)> Sent { get; } = [];

        public Task SendEmailAsync(string email, string subject, string htmlMessage, string? plainTextMessage = null)
        {
            Sent.Add((email, subject, htmlMessage, plainTextMessage));
            return Task.CompletedTask;
        }
    }

    private readonly SqlServerLocalDbFactory _baseFactory = new();
    private readonly CapturingEmailSender _emailCapture = new();
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        await _baseFactory.InitializeAsync();
        _factory = _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(_emailCapture);
            });
        });
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _baseFactory.DisposeAsync();
    }

    [Fact]
    public async Task Concurrent_Otp_Resend_Uses_SqlServer_AppLock_And_Allows_Only_One_Within_Cooldown()
    {
        using var scope = _factory.Services.CreateScope();
        var settingsService = scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var authDetail = await settingsService.GetSectionDetailAsync(
            PlatformSettingsSections.Authentication,
            canManage: true,
            canRestoreDefaults: true);

        await settingsService.UpdateSectionAsync(
            PlatformSettingsSections.Authentication,
            new Dictionary<string, string?> { [AuthenticationSettingKeys.OtpResendCooldownSeconds] = "60" },
            authDetail.ConcurrencyStamp,
            "Enable 60s OTP resend cooldown for SQL Server app lock test",
            actorUserId: null,
            actorDisplayName: "SqlTest",
            canManage: true,
            canRestoreDefaults: true);

        var email = $"otp-race-{Guid.NewGuid():N}@taboor.local";
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "OTP Race User",
            PhoneNumber = $"010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true,
            PreferredLanguage = "en",
            CreatedAt = DateTime.UtcNow
        };
        Assert.True((await userManager.CreateAsync(user, "Valid@1234")).Succeeded);

        var client1 = _factory.CreateClient();
        var client2 = _factory.CreateClient();

        var t1 = client1.PostAsJsonAsync("/api/Auth/forgot-password", new { email });
        var t2 = client2.PostAsJsonAsync("/api/Auth/forgot-password", new { email });
        var responses = await Task.WhenAll(t1, t2);

        var statuses = responses.Select(r => r.StatusCode).ToList();
        Assert.Contains(HttpStatusCode.OK, statuses);
        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
    }

    [Fact]
    public async Task Branded_Localized_Emails_And_Exports_Reflect_General_And_Localization_Settings()
    {
        using var scope = _factory.Services.CreateScope();
        var settingsService = scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();

        var genDetail = await settingsService.GetSectionDetailAsync(
            PlatformSettingsSections.General,
            canManage: true,
            canRestoreDefaults: true);

        await settingsService.UpdateSectionAsync(
            PlatformSettingsSections.General,
            new Dictionary<string, string?>
            {
                [GeneralSettingKeys.PlatformNameEn] = "Taboor Enterprise",
                [GeneralSettingKeys.PlatformNameAr] = "طابور المؤسسي",
                [GeneralSettingKeys.CopyrightTextEn] = "© 2026 Taboor Enterprise",
                [GeneralSettingKeys.CopyrightTextAr] = "© 2026 طابور المؤسسي",
                [GeneralSettingKeys.SupportEmail] = "help@taboor-enterprise.local"
            },
            genDetail.ConcurrencyStamp,
            "Verify branded emails and exports",
            actorUserId: null,
            actorDisplayName: "SqlTest",
            canManage: true,
            canRestoreDefaults: true);

        var locDetail = await settingsService.GetSectionDetailAsync(
            PlatformSettingsSections.Localization,
            canManage: true,
            canRestoreDefaults: true);

        await settingsService.UpdateSectionAsync(
            PlatformSettingsSections.Localization,
            new Dictionary<string, string?>
            {
                [LocalizationSettingKeys.DefaultLanguage] = "ar",
                [LocalizationSettingKeys.DefaultTimeZone] = "Africa/Cairo",
                [LocalizationSettingKeys.DateFormat] = "DD/MM/YYYY"
            },
            locDetail.ConcurrencyStamp,
            "Verify Arabic and Cairo timezone in emails & exports",
            actorUserId: null,
            actorDisplayName: "SqlTest",
            canManage: true,
            canRestoreDefaults: true);

        var adminUser = await userManager.FindByEmailAsync("admin@taboor.com")
            ?? throw new InvalidOperationException("Admin not found");
        var jwt = await tokenService.GenerateAccessToken(adminUser);

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        // 1. Trigger email delivery via forgot-password
        var targetEmail = $"branded-mail-{Guid.NewGuid():N}@taboor.local";
        var targetUser = new ApplicationUser
        {
            UserName = targetEmail,
            Email = targetEmail,
            FullName = "Branded Mail User",
            PhoneNumber = $"010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true,
            PreferredLanguage = "ar",
            CreatedAt = DateTime.UtcNow
        };
        Assert.True((await userManager.CreateAsync(targetUser, "Valid@1234")).Succeeded);

        var forgotRes = await client.PostAsJsonAsync("/api/Auth/forgot-password", new { email = targetEmail });
        Assert.Equal(HttpStatusCode.OK, forgotRes.StatusCode);

        var sentMail = _emailCapture.Sent.FirstOrDefault(m => m.Email == targetEmail);
        Assert.False(string.IsNullOrWhiteSpace(sentMail.Html));
        Assert.Contains("طابور المؤسسي", sentMail.Html);

        // 2. Verify PDF, Excel, Word, and CSV exports
        foreach (var format in new[] { "Pdf", "Excel", "Word", "Csv" })
        {
            var exportRes = await client.PostAsJsonAsync("/api/exports/download", new
            {
                moduleKey = "reports.tenants",
                format,
                scope = format == "Csv" ? "FilteredTable" : "CompleteReport",
                language = "ar",
                parameters = new { preset = "Last30Days", includeCharts = format != "Csv" }
            });
            Assert.Equal(HttpStatusCode.OK, exportRes.StatusCode);
            var bytes = await exportRes.Content.ReadAsByteArrayAsync();
            Assert.NotEmpty(bytes);

            if (format == "Csv")
            {
                var csvText = Encoding.UTF8.GetString(bytes);
                Assert.DoesNotContain("© 2026 Taboor Enterprise", csvText);
                Assert.DoesNotContain("طابور المؤسسي", csvText);
            }
        }
    }
}
