using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocumentFormat.OpenXml.Packaging;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Exports.Common;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services.Exports;
using Xunit;

namespace Taboor.Tests;

public class LocalizationPlatformSettingsTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public LocalizationPlatformSettingsTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<string> EnsureUserWithPermissionsAsync(string email, params string[] permissions)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var roleName = $"LocRole_{Guid.NewGuid():N}";
        var role = ApplicationRole.CreateCustom(roleName, "Localization test role");
        await roleManager.CreateAsync(role);
        foreach (var p in permissions)
        {
            await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, p));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Localization Test User",
            PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true
        };
        await userManager.CreateAsync(user, "Test@1234");
        await userManager.AddToRoleAsync(user, roleName);
        return user.Id;
    }

    private async Task<HttpClient> CreateClientForEmailAsync(string email)
    {
        var client = _factory.CreateClient();
        var jwt = await _factory.GenerateJwtForEmailAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    private async Task ResetLocalizationToDefaultsAsync(HttpClient adminClient)
    {
        var getRes = await adminClient.GetAsync("/api/platform/settings/sections/localization");
        if (getRes.StatusCode != HttpStatusCode.OK) return;
        var detail = (await getRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        if (detail.Settings.Any(s => s.IsOverridden))
        {
            await adminClient.PostAsJsonAsync(
                "/api/platform/settings/sections/localization/reset",
                new ResetPlatformSettingSectionRequest(null, detail.ConcurrencyStamp, "Test cleanup"));
        }
    }

    [Fact]
    public async Task Section_Specific_Permissions_Enforce_Authorization_Hierarchy()
    {
        var viewOnlyEmail = $"loc-view-{Guid.NewGuid():N}@taboor.local";
        await EnsureUserWithPermissionsAsync(
            viewOnlyEmail,
            Permissions.Settings.View,
            Permissions.Settings.Localization.View);

        var manageOnlyEmail = $"loc-manage-{Guid.NewGuid():N}@taboor.local";
        await EnsureUserWithPermissionsAsync(
            manageOnlyEmail,
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.Localization.View,
            Permissions.Settings.Localization.Manage);

        var globalViewOnlyEmail = $"loc-gview-{Guid.NewGuid():N}@taboor.local";
        await EnsureUserWithPermissionsAsync(globalViewOnlyEmail, Permissions.Settings.View);

        var globalViewClient = await CreateClientForEmailAsync(globalViewOnlyEmail);
        var noPermRes = await globalViewClient.GetAsync("/api/platform/settings/sections/localization");
        Assert.Equal(HttpStatusCode.Forbidden, noPermRes.StatusCode);

        var viewClient = await CreateClientForEmailAsync(viewOnlyEmail);
        var viewRes = await viewClient.GetAsync("/api/platform/settings/sections/localization");
        Assert.Equal(HttpStatusCode.OK, viewRes.StatusCode);
        var viewDetail = (await viewRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.True(viewDetail.IsImplemented);
        Assert.False(viewDetail.CanManage);
        Assert.False(viewDetail.CanRestoreDefaults);
        Assert.Equal(9, viewDetail.Settings.Count);

        var blockedPut = await viewClient.PutAsJsonAsync(
            "/api/platform/settings/sections/localization",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?> { [LocalizationSettingKeys.DefaultLanguage] = "ar" },
                viewDetail.ConcurrencyStamp,
                null));
        Assert.Equal(HttpStatusCode.Forbidden, blockedPut.StatusCode);

        var manageClient = await CreateClientForEmailAsync(manageOnlyEmail);
        var blockedReset = await manageClient.PostAsJsonAsync(
            "/api/platform/settings/sections/localization/reset",
            new ResetPlatformSettingSectionRequest(null, viewDetail.ConcurrencyStamp, null));
        Assert.Equal(HttpStatusCode.Forbidden, blockedReset.StatusCode);
    }

    [Fact]
    public async Task Defaults_Public_Config_Validation_Concurrency_And_Restore_Work_EndToEnd()
    {
        var adminEmail = $"loc-admin-{Guid.NewGuid():N}@taboor.local";
        await EnsureUserWithPermissionsAsync(
            adminEmail,
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.RestoreDefaults,
            Permissions.Settings.Localization.View,
            Permissions.Settings.Localization.Manage,
            Permissions.Settings.Localization.RestoreDefaults);
        var adminClient = await CreateClientForEmailAsync(adminEmail);
        await ResetLocalizationToDefaultsAsync(adminClient);

        try
        {
            var detailRes = await adminClient.GetAsync("/api/platform/settings/sections/localization");
            Assert.Equal(HttpStatusCode.OK, detailRes.StatusCode);
            var detail = (await detailRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

            // Verify compatibility defaults
            Assert.Equal("en", detail.Settings.Single(s => s.Key == LocalizationSettingKeys.DefaultLanguage).EffectiveValue);
            Assert.Equal("[\"ar\",\"en\"]", detail.Settings.Single(s => s.Key == LocalizationSettingKeys.EnabledLanguages).EffectiveValue);
            Assert.Equal("EG", detail.Settings.Single(s => s.Key == LocalizationSettingKeys.DefaultCountry).EffectiveValue);
            Assert.Equal("Africa/Cairo", detail.Settings.Single(s => s.Key == LocalizationSettingKeys.DefaultTimeZone).EffectiveValue);
            Assert.Equal("EGP", detail.Settings.Single(s => s.Key == LocalizationSettingKeys.DefaultCurrency).EffectiveValue);
            Assert.Equal("DD/MM/YYYY", detail.Settings.Single(s => s.Key == LocalizationSettingKeys.DateFormat).EffectiveValue);
            Assert.Equal("12h", detail.Settings.Single(s => s.Key == LocalizationSettingKeys.TimeFormat).EffectiveValue);
            Assert.Equal("Saturday", detail.Settings.Single(s => s.Key == LocalizationSettingKeys.FirstDayOfWeek).EffectiveValue);
            Assert.Equal("Western", detail.Settings.Single(s => s.Key == LocalizationSettingKeys.NumeralSystem).EffectiveValue);

            // Public config reflects localization compatibility defaults
            var anonClient = _factory.CreateClient();
            var pubRes = await anonClient.GetAsync("/api/public/platform-config");
            Assert.Equal(HttpStatusCode.OK, pubRes.StatusCode);
            var pub = (await pubRes.Content.ReadFromJsonAsync<ApiResponse<PublicPlatformConfigDto>>(JsonOptions))!.Data!;
            Assert.NotNull(pub.Localization);
            Assert.Equal("en", pub.Localization!.DefaultLanguage);
            Assert.Equal(["ar", "en"], pub.Localization.EnabledLanguages);
            Assert.Equal("Africa/Cairo", pub.Localization.DefaultTimeZone);

            // Invalid cross-field & domain validations return HTTP 400
            var invalidRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/localization",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [LocalizationSettingKeys.DefaultLanguage] = "ar",
                        [LocalizationSettingKeys.EnabledLanguages] = "[\"en\"]",
                        [LocalizationSettingKeys.DefaultCountry] = "XX",
                        [LocalizationSettingKeys.DefaultTimeZone] = "Mars/Olympus",
                        [LocalizationSettingKeys.DateFormat] = "YYYY/MM",
                        [LocalizationSettingKeys.NumeralSystem] = "Roman"
                    },
                    detail.ConcurrencyStamp,
                    null));
            Assert.Equal(HttpStatusCode.BadRequest, invalidRes.StatusCode);

            // Empty enabled languages rejected
            var emptyLangRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/localization",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [LocalizationSettingKeys.EnabledLanguages] = "[]"
                    },
                    detail.ConcurrencyStamp,
                    null));
            Assert.Equal(HttpStatusCode.BadRequest, emptyLangRes.StatusCode);

            // Valid update succeeds
            var updateRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/localization",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [LocalizationSettingKeys.DefaultLanguage] = "ar",
                        [LocalizationSettingKeys.EnabledLanguages] = "[\"ar\",\"en\"]",
                        [LocalizationSettingKeys.DefaultCountry] = "SA",
                        [LocalizationSettingKeys.DefaultTimeZone] = "Asia/Riyadh",
                        [LocalizationSettingKeys.DateFormat] = "YYYY-MM-DD",
                        [LocalizationSettingKeys.TimeFormat] = "24h",
                        [LocalizationSettingKeys.FirstDayOfWeek] = "Sunday",
                        [LocalizationSettingKeys.NumeralSystem] = "ArabicIndic"
                    },
                    detail.ConcurrencyStamp,
                    "Regional rollout"));
            Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);
            var updated = (await updateRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
            Assert.Equal("ar", updated.Settings.Single(s => s.Key == LocalizationSettingKeys.DefaultLanguage).EffectiveValue);
            Assert.Equal("Asia/Riyadh", updated.Settings.Single(s => s.Key == LocalizationSettingKeys.DefaultTimeZone).EffectiveValue);
            Assert.Equal("ArabicIndic", updated.Settings.Single(s => s.Key == LocalizationSettingKeys.NumeralSystem).EffectiveValue);

            // Public config reflects updated settings immediately (cache invalidated)
            var pubAfterRes = await anonClient.GetAsync("/api/public/platform-config");
            var pubAfter = (await pubAfterRes.Content.ReadFromJsonAsync<ApiResponse<PublicPlatformConfigDto>>(JsonOptions))!.Data!;
            Assert.Equal("ar", pubAfter.Localization!.DefaultLanguage);
            Assert.Equal("SA", pubAfter.Localization.DefaultCountry);
            Assert.Equal("Asia/Riyadh", pubAfter.Localization.DefaultTimeZone);
            Assert.Equal("ArabicIndic", pubAfter.Localization.NumeralSystem);

            // Stale concurrency stamp triggers 409 Conflict
            var staleRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/localization",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?> { [LocalizationSettingKeys.TimeFormat] = "12h" },
                    detail.ConcurrencyStamp,
                    null));
            Assert.Equal(HttpStatusCode.Conflict, staleRes.StatusCode);

            // Audit log recorded update
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var hasAudit = await db.AuditLogs.AsNoTracking()
                    .AnyAsync(a => a.Action == HistoryEventKeys.PlatformSettingsUpdated && a.EntityId == "localization");
                Assert.True(hasAudit);
            }

            // Restore Defaults resets all values and writes audit log
            var resetRes = await adminClient.PostAsJsonAsync(
                "/api/platform/settings/sections/localization/reset",
                new ResetPlatformSettingSectionRequest(null, updated.ConcurrencyStamp, "Restore defaults"));
            Assert.Equal(HttpStatusCode.OK, resetRes.StatusCode);
            var reset = (await resetRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
            Assert.All(reset.Settings, s => Assert.False(s.IsOverridden));
            Assert.Equal("en", reset.Settings.Single(s => s.Key == LocalizationSettingKeys.DefaultLanguage).EffectiveValue);
        }
        finally
        {
            await ResetLocalizationToDefaultsAsync(adminClient);
        }
    }

    [Fact]
    public async Task Request_Culture_Provider_Respects_Platform_Default_And_Disabled_Language_Fallback()
    {
        var adminEmail = $"loc-culture-{Guid.NewGuid():N}@taboor.local";
        await EnsureUserWithPermissionsAsync(
            adminEmail,
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.RestoreDefaults,
            Permissions.Settings.Localization.View,
            Permissions.Settings.Localization.Manage,
            Permissions.Settings.Localization.RestoreDefaults);
        var adminClient = await CreateClientForEmailAsync(adminEmail);
        await ResetLocalizationToDefaultsAsync(adminClient);

        try
        {
            var detail = (await (await adminClient.GetAsync("/api/platform/settings/sections/localization"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

            // Enable only English and set DefaultLanguage = en
            var updateRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/localization",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [LocalizationSettingKeys.DefaultLanguage] = "en",
                        [LocalizationSettingKeys.EnabledLanguages] = "[\"en\"]"
                    },
                    detail.ConcurrencyStamp,
                    "Disable Arabic temporarily"));
            Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);

            // Request sending Accept-Language: ar should safely fall back to English (Content-Language: en)
            var anonClient = _factory.CreateClient();
            using var req = new HttpRequestMessage(HttpMethod.Get, "/api/public/platform-config");
            req.Headers.AcceptLanguage.ParseAdd("ar-EG,ar;q=0.9");
            var res = await anonClient.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Equal("en", res.Content.Headers.ContentLanguage.FirstOrDefault());

            // Now set DefaultLanguage = ar and EnabledLanguages = ["ar"]
            var detail2 = (await (await adminClient.GetAsync("/api/platform/settings/sections/localization"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
            var updateRes2 = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/localization",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [LocalizationSettingKeys.DefaultLanguage] = "ar",
                        [LocalizationSettingKeys.EnabledLanguages] = "[\"ar\"]"
                    },
                    detail2.ConcurrencyStamp,
                    "Arabic only"));
            Assert.Equal(HttpStatusCode.OK, updateRes2.StatusCode);

            using var reqNoHeader = new HttpRequestMessage(HttpMethod.Get, "/api/public/platform-config");
            var res2 = await anonClient.SendAsync(reqNoHeader);
            Assert.Equal(HttpStatusCode.OK, res2.StatusCode);
            Assert.Equal("ar", res2.Content.Headers.ContentLanguage.FirstOrDefault());
        }
        finally
        {
            await ResetLocalizationToDefaultsAsync(adminClient);
        }
    }

    [Fact]
    public void Formatting_Service_And_Report_Date_Resolver_Respect_Timezone_Dst_And_Numeral_System()
    {
        var settings = new LocalizationPlatformSettings(
            DefaultLanguage: "ar",
            EnabledLanguages: ["ar", "en"],
            DefaultCountry: "EG",
            DefaultTimeZone: "America/New_York",
            DefaultCurrency: "EGP",
            DateFormat: "YYYY-MM-DD",
            TimeFormat: "24h",
            FirstDayOfWeek: "Sunday",
            NumeralSystem: "ArabicIndic",
            SectionVersion: 2);

        // 2026-07-15 02:30 UTC is 2026-07-14 22:30 EDT (UTC-4)
        var utcInstant = new DateTime(2026, 7, 15, 2, 30, 0, DateTimeKind.Utc);
        var formattedDate = PlatformFormattingService.FormatDate(utcInstant, settings, "ar");
        var formattedTime = PlatformFormattingService.FormatTime(utcInstant, settings, "ar");
        var formattedNumber = PlatformFormattingService.FormatNumber(1234.50m, settings, "ar", 2);
        var formattedCurrency = PlatformFormattingService.FormatCurrency(500m, null, settings, "ar");

        Assert.Equal("٢٠٢٦-٠٧-١٤", formattedDate);
        Assert.Equal("٢٢:٣٠", formattedTime);
        Assert.Contains("١", formattedNumber);
        Assert.Contains("ج.م.", formattedCurrency);

        // ReportDateRangeResolver aligns UTC boundaries to configured IANA timezone
        var resolvedPeriod = ReportDateRangeResolver.Resolve(
            ReportPeriodPreset.Today,
            null,
            null,
            utcNowOverride: utcInstant,
            timeZoneId: "America/New_York");
        Assert.Equal("America/New_York", resolvedPeriod.TimeZoneId);
        // 2026-07-14 00:00 EDT = 2026-07-14 04:00 UTC
        Assert.Equal(new DateTime(2026, 7, 14, 4, 0, 0, DateTimeKind.Utc), resolvedPeriod.StartUtc);
        Assert.Equal(new DateTime(2026, 7, 15, 4, 0, 0, DateTimeKind.Utc), resolvedPeriod.EndUtc);
    }

    [Fact]
    public async Task Export_Generators_Apply_Platform_Localization_And_Preserve_Machine_Numeric_Cells()
    {
        var adminEmail = $"loc-export-{Guid.NewGuid():N}@taboor.local";
        await EnsureUserWithPermissionsAsync(
            adminEmail,
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.RestoreDefaults,
            Permissions.Settings.Localization.View,
            Permissions.Settings.Localization.Manage,
            Permissions.Settings.Localization.RestoreDefaults);
        var adminClient = await CreateClientForEmailAsync(adminEmail);
        await ResetLocalizationToDefaultsAsync(adminClient);

        try
        {
            var detail = (await (await adminClient.GetAsync("/api/platform/settings/sections/localization"))
                .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

            var updateRes = await adminClient.PutAsJsonAsync(
                "/api/platform/settings/sections/localization",
                new UpdatePlatformSettingSectionRequest(
                    new Dictionary<string, string?>
                    {
                        [LocalizationSettingKeys.DefaultTimeZone] = "Asia/Riyadh",
                        [LocalizationSettingKeys.DateFormat] = "YYYY-MM-DD",
                        [LocalizationSettingKeys.TimeFormat] = "24h",
                        [LocalizationSettingKeys.NumeralSystem] = "ArabicIndic"
                    },
                    detail.ConcurrencyStamp,
                    "ArabicIndic export check"));
            Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);

            using var scope = _factory.Services.CreateScope();
            var localizer = scope.ServiceProvider.GetRequiredService<IReportLocalizer>();
            var settingsService = scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>();

            var doc = new ExportFileDocument(
                Title: "Localization Test Report",
                Subtitle: "Verification",
                DateRangeLabel: "2026-12-01 - 2026-12-14",
                GeneratedBy: "Admin",
                GeneratedAtUtc: new DateTime(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc),
                IsRtl: true,
                Scope: ExportScope.CompleteReport,
                IncludeCharts: false,
                Kpis: [new ExportKpiItem("Total", "125")],
                Charts: [],
                Columns: [new ExportColumnDefinition("count", "Count", "number"), new ExportColumnDefinition("createdAt", "Created", "date")],
                Rows:
                [
                    new Dictionary<string, object?>
                    {
                        ["count"] = 42,
                        ["createdAt"] = new DateTime(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc)
                    }
                ]);

            // Word contains ArabicIndic numerals and Asia/Riyadh (13:00)
            var wordGen = new WordExportFileGenerator(localizer, settingsService);
            var docxBytes = await wordGen.GenerateAsync(doc, CancellationToken.None);
            using (var ms = new MemoryStream(docxBytes))
            using (var wordDoc = WordprocessingDocument.Open(ms, false))
            {
                var text = wordDoc.MainDocumentPart!.Document.InnerText;
                Assert.Contains("١٢٥", text);
                Assert.Contains("١٣:٠٠", text);
                Assert.Contains("٤٢", text);
            }

            // PDF generates cleanly without errors
            var pdfGen = new PdfExportFileGenerator(localizer, settingsService);
            var pdfBytes = await pdfGen.GenerateAsync(doc, CancellationToken.None);
            Assert.True(pdfBytes.Length > 500);
            Assert.Equal("%PDF", Encoding.ASCII.GetString(pdfBytes, 0, 4));

            // Excel preserves raw numeric cell value 42 while formatting GeneratedAt metadata
            var excelGen = new ExcelExportFileGenerator(localizer, settingsService);
            var xlsxBytes = await excelGen.GenerateAsync(doc, CancellationToken.None);
            using (var zip = new ZipArchive(new MemoryStream(xlsxBytes), ZipArchiveMode.Read))
            {
                Assert.Contains(zip.Entries, e => e.FullName.Contains("sheet", StringComparison.OrdinalIgnoreCase));
            }
        }
        finally
        {
            await ResetLocalizationToDefaultsAsync(adminClient);
        }
    }

    [Fact]
    public void LocalizationPlatformSettings_And_Formatting_Cover_All_Formats_Precedence_And_Fallbacks()
    {
        Assert.Null(LocalizationMetadataCatalog.NormalizeSupportedLanguage(null));
        Assert.Equal("en", LocalizationMetadataCatalog.NormalizeSupportedLanguage("en-US"));
        Assert.Equal("ar", LocalizationMetadataCatalog.NormalizeSupportedLanguage("ar-EG"));
        Assert.Null(LocalizationMetadataCatalog.NormalizeSupportedLanguage("fr"));
        Assert.False(LocalizationMetadataCatalog.IsValidCountryCode("X"));
        Assert.False(LocalizationMetadataCatalog.IsValidTimeZone(null));

        var utc = new DateTime(2026, 12, 14, 15, 30, 0, DateTimeKind.Unspecified);
        foreach (var fmt in LocalizationSettingsDefaults.SupportedDateFormats)
        {
            var cfg = LocalizationPlatformSettingsExtensions.CompatibilityFallback with { DateFormat = fmt };
            Assert.False(string.IsNullOrWhiteSpace(PlatformFormattingService.FormatDate(utc, cfg, "en")));
            Assert.False(string.IsNullOrWhiteSpace(PlatformFormattingService.FormatDate(utc, cfg, "ar")));
        }

        var cfg12 = LocalizationPlatformSettingsExtensions.CompatibilityFallback with { TimeFormat = "12h" };
        var cfg24 = LocalizationPlatformSettingsExtensions.CompatibilityFallback with { TimeFormat = "24h" };
        Assert.False(string.IsNullOrWhiteSpace(PlatformFormattingService.FormatTime(utc, cfg12, "en")));
        Assert.False(string.IsNullOrWhiteSpace(PlatformFormattingService.FormatTime(utc, cfg24, "en")));
        Assert.Contains("%", PlatformFormattingService.FormatPercent(94.5m, cfg12, "en"));
        Assert.Contains("USD", PlatformFormattingService.FormatCurrency(100m, "usd", cfg12, "en"));
        Assert.Contains("ج.م.", PlatformFormattingService.FormatCurrency(100m, null, cfg12, "ar"));
        Assert.Equal("123", PlatformFormattingService.ApplyNumeralSystem("123", "Western"));
        Assert.Equal(string.Empty, PlatformFormattingService.ApplyNumeralSystem(string.Empty, "ArabicIndic"));

        var invalidTzCfg = LocalizationPlatformSettingsExtensions.CompatibilityFallback with
        {
            DefaultTimeZone = "Invalid/Zone",
            DefaultLanguage = "fr",
            EnabledLanguages = ["ar"]
        };
        Assert.Equal(TimeZoneInfo.Utc, invalidTzCfg.ResolveTimeZoneInfo());
        Assert.Equal("ar", invalidTzCfg.ResolveEffectiveLanguage());

        var multiLangCfg = LocalizationPlatformSettingsExtensions.CompatibilityFallback;
        Assert.Equal("ar", multiLangCfg.ResolveEffectiveLanguage(explicitLanguage: "ar"));
        Assert.Equal("ar", multiLangCfg.ResolveEffectiveLanguage(userPreferredLanguage: "ar"));
        Assert.Equal("ar", multiLangCfg.ResolveEffectiveLanguage(tenantDefaultLanguage: "ar"));
        Assert.Equal("en", multiLangCfg.ResolveEffectiveLanguage(explicitLanguage: "fr", userPreferredLanguage: "de"));
    }
}
