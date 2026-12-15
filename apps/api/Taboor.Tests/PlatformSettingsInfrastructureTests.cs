using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Features.Settings.Validation;
using Taboor_Domain.Entities;
using Taboor_Domain.Enums;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class PlatformSettingsInfrastructureTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public PlatformSettingsInfrastructureTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    private sealed record TestGeneralSectionModel(
        string SiteName,
        int MaxRetries,
        decimal TaxRate,
        bool MaintenanceBanner,
        string Mode,
        string SupportUrl,
        string SupportEmail,
        IReadOnlyList<string> AllowedDomains);

    private static PlatformSettingsRegistry BuildFixtureRegistry()
    {
        var sections = new List<PlatformSettingSectionDefinition>
        {
            new(
                Key: "fixture-general",
                GroupKey: PlatformSettingsGroups.Core,
                Order: 1,
                TitleKey: "Sections.General.Title",
                DescriptionKey: "Sections.General.Description",
                IconName: "Building2",
                IsImplemented: true,
                PlannedStep: 2,
                SectionValidator: values =>
                {
                    var errors = new Dictionary<string, string>();
                    if (values.TryGetValue("fixture.minWindow", out var minRaw) &&
                        values.TryGetValue("fixture.maxWindow", out var maxRaw) &&
                        int.TryParse(minRaw, out var minVal) &&
                        int.TryParse(maxRaw, out var maxVal) &&
                        minVal > maxVal)
                    {
                        errors["fixture.minWindow"] = "Minimum window cannot exceed maximum window.";
                    }

                    return errors;
                }),
            new(
                Key: "fixture-planned",
                GroupKey: PlatformSettingsGroups.Operations,
                Order: 2,
                TitleKey: "Sections.Maintenance.Title",
                DescriptionKey: "Sections.Maintenance.Description",
                IconName: "Wrench",
                IsImplemented: false,
                PlannedStep: 9)
        };

        var settings = new List<PlatformSettingDefinition>
        {
            new("fixture.siteName", "fixture-general", PlatformSettingValueType.String, "Taboor",
                new PlatformSettingValidationRules(Required: true, MinLength: 2, MaxLength: 50),
                "Site Name", "Public platform name", IsPublic: true),
            new("fixture.optionalNote", "fixture-general", PlatformSettingValueType.String, null,
                new PlatformSettingValidationRules(MaxLength: 20, CustomValidator: v => v == "forbidden" ? "Custom error" : null),
                "Optional Note", "Optional custom note"),
            new("fixture.maxRetries", "fixture-general", PlatformSettingValueType.Integer, "3",
                new PlatformSettingValidationRules(Required: true, MinValue: 1, MaxValue: 10),
                "Max Retries", "Retry limit"),
            new("fixture.taxRate", "fixture-general", PlatformSettingValueType.Decimal, "0.14",
                new PlatformSettingValidationRules(Required: true, MinValue: 0, MaxValue: 1),
                "Tax Rate", "Tax fraction"),
            new("fixture.maintenanceBanner", "fixture-general", PlatformSettingValueType.Boolean, "false",
                new PlatformSettingValidationRules(Required: true),
                "Maintenance Banner", "Banner toggle", IsPublic: true),
            new("fixture.mode", "fixture-general", PlatformSettingValueType.Enum, "Standard",
                new PlatformSettingValidationRules(Required: true, AllowedValues: ["Standard", "Strict"]),
                "Mode", "Operating mode"),
            new("fixture.supportUrl", "fixture-general", PlatformSettingValueType.Url, "https://taboor.app",
                new PlatformSettingValidationRules(Required: true, RequireHttpsUrl: true),
                "Support URL", "HTTPS support portal", IsPublic: true),
            new("fixture.supportEmail", "fixture-general", PlatformSettingValueType.Email, "support@taboor.app",
                new PlatformSettingValidationRules(Required: true),
                "Support Email", "Public support email"),
            new("fixture.allowedDomains", "fixture-general", PlatformSettingValueType.StringList, "[\"taboor.app\"]",
                new PlatformSettingValidationRules(),
                "Allowed Domains", "Domain list"),
            new("fixture.minWindow", "fixture-general", PlatformSettingValueType.Integer, "5",
                new PlatformSettingValidationRules(Required: true, MinValue: 1, MaxValue: 100),
                "Min Window", "Min window minutes"),
            new("fixture.maxWindow", "fixture-general", PlatformSettingValueType.Integer, "30",
                new PlatformSettingValidationRules(Required: true, MinValue: 1, MaxValue: 100),
                "Max Window", "Max window minutes"),
            new("fixture.apiSecret", "fixture-general", PlatformSettingValueType.String, "default-secret",
                new PlatformSettingValidationRules(Required: true, MinLength: 4),
                "API Secret", "Internal secret", IsPublic: false, IsEditable: true, IsSensitive: true),
            new("fixture.immutableVersion", "fixture-general", PlatformSettingValueType.String, "v1",
                new PlatformSettingValidationRules(Required: true),
                "Immutable Version", "Read-only value", IsPublic: true, IsEditable: false)
        };

        return PlatformSettingsRegistry.Create(sections, settings);
    }

    private WebApplicationFactory<Program> CreateFixtureFactory()
        => _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPlatformSettingsRegistry>();
                services.AddSingleton<IPlatformSettingsRegistry>(BuildFixtureRegistry());
            });
        });

    private async Task<HttpClient> CreateClientForFactoryAsync(
        WebApplicationFactory<Program> factory,
        string email)
    {
        var client = factory.CreateClient();
        var jwt = await _factory.GenerateJwtForEmailAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    private async Task EnsureUserWithPermissionsAsync(string email, string[] permissions)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var roleName = $"SettingsRole_{Guid.NewGuid():N}";
        var role = ApplicationRole.CreateCustom(roleName, "Test settings role");
        await roleManager.CreateAsync(role);

        foreach (var perm in permissions)
        {
            await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Settings Test User",
            PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true
        };
        await userManager.CreateAsync(user, "Test@1234");
        await userManager.AddToRoleAsync(user, roleName);
    }

    [Fact]
    public void Registry_Default_Validates_Planned_Sections_And_Guards_Invalid_Definitions()
    {
        var def = PlatformSettingsRegistry.Default;
        Assert.Equal(11, def.Sections.Count);
        Assert.Equal(78, def.Settings.Count);
        var general = def.FindSection(PlatformSettingsSections.General);
        Assert.NotNull(general);
        Assert.True(general!.IsImplemented);
        Assert.Equal(0, def.Sections.Count(s => !s.IsImplemented));
        Assert.Null(def.FindSection("nonexistent"));
        Assert.Empty(def.GetSettingsForSection("nonexistent"));
        Assert.Equal(49, def.GetPublicAllowlistedSettings().Count);

        Assert.Throws<InvalidOperationException>(() => PlatformSettingsRegistry.Create(
            [
                new("dup", "core", 1, "T", "D", "Icon", false, 2),
                new("dup", "core", 2, "T", "D", "Icon", false, 3)
            ],
            []));

        Assert.Throws<InvalidOperationException>(() => PlatformSettingsRegistry.Create(
            [new("sec", "core", 1, "T", "D", "Icon", true, 2)],
            [new("k1", "missing", PlatformSettingValueType.String, "a", new(), "T", "D")]));

        Assert.Throws<InvalidOperationException>(() => PlatformSettingsRegistry.Create(
            [new("sec", "core", 1, "T", "D", "Icon", true, 2)],
            [new("k1", "sec", PlatformSettingValueType.String, "a", new(), "T", "D", IsPublic: true, IsSensitive: true)]));

        Assert.Throws<InvalidOperationException>(() => PlatformSettingsRegistry.Create(
            [new("sec", "core", 1, "T", "D", "Icon", true, 2)],
            [
                new("dupKey", "sec", PlatformSettingValueType.String, "a", new(), "T", "D"),
                new("dupKey", "sec", PlatformSettingValueType.String, "b", new(), "T", "D")
            ]));

        Assert.Throws<InvalidOperationException>(() => PlatformSettingsRegistry.Create(
            [new("", "core", 1, "T", "D", "Icon", true, 2)],
            []));

        Assert.Throws<InvalidOperationException>(() => PlatformSettingsRegistry.Create(
            [new("sec", "core", 1, "T", "D", "Icon", true, 2)],
            [new("", "sec", PlatformSettingValueType.String, "a", new(), "T", "D")]));
    }

    [Fact]
    public void ValueConverter_Converts_All_Supported_Types()
    {
        var listDef = new PlatformSettingDefinition(
            "test.list", "sec", PlatformSettingValueType.StringList, "[\"a\",\"b\"]", new(), "T", "D");
        var list = PlatformSettingValueConverter.ConvertTo<IReadOnlyList<string>>(listDef, null);
        Assert.Equal(["a", "b"], list);

        Assert.True(PlatformSettingValueConverter.TryNormalize(PlatformSettingValueType.Integer, " 42 ", out var intNorm));
        Assert.Equal("42", intNorm);
        Assert.False(PlatformSettingValueConverter.TryNormalize(PlatformSettingValueType.Integer, "abc", out _));

        Assert.True(PlatformSettingValueConverter.TryNormalize(PlatformSettingValueType.Boolean, "TRUE", out var boolNorm));
        Assert.Equal("true", boolNorm);
        Assert.False(PlatformSettingValueConverter.TryNormalize(PlatformSettingValueType.Boolean, "yes", out _));

        Assert.True(PlatformSettingValueConverter.TryNormalize(PlatformSettingValueType.Decimal, " 0.25 ", out var decNorm));
        Assert.Equal("0.25", decNorm);
        Assert.False(PlatformSettingValueConverter.TryNormalize(PlatformSettingValueType.Decimal, "not-dec", out _));

        Assert.True(PlatformSettingValueConverter.TryNormalize(PlatformSettingValueType.StringList, "[\" a \", \"b\", \"A\"]", out var listNorm));
        Assert.Equal("[\"a\",\"b\"]", listNorm);
        Assert.False(PlatformSettingValueConverter.TryNormalize(PlatformSettingValueType.StringList, "not-json", out _));
        Assert.False(PlatformSettingValueConverter.TryNormalize(PlatformSettingValueType.String, null, out _));

        var decDef = new PlatformSettingDefinition("test.dec", "sec", PlatformSettingValueType.Decimal, "0.5", new(), "T", "D");
        Assert.Equal(0.5m, PlatformSettingValueConverter.ConvertTo<decimal>(decDef, null));

        var longDef = new PlatformSettingDefinition("test.long", "sec", PlatformSettingValueType.Integer, "100", new(), "T", "D");
        Assert.Equal(100L, PlatformSettingValueConverter.ConvertTo<long>(longDef, null));

        var enumDef = new PlatformSettingDefinition("test.enum", "sec", PlatformSettingValueType.Enum, "Integer", new(), "T", "D");
        Assert.Equal(PlatformSettingValueType.Integer, PlatformSettingValueConverter.ConvertTo<PlatformSettingValueType>(enumDef, null));

        var arrDef = new PlatformSettingDefinition("test.arr", "sec", PlatformSettingValueType.StringList, "[\"x\"]", new(), "T", "D");
        Assert.Equal(["x"], PlatformSettingValueConverter.ConvertTo<string[]>(arrDef, null));
        Assert.Equal(["x"], PlatformSettingValueConverter.ConvertTo<List<string>>(arrDef, null));
        Assert.Null(PlatformSettingValueConverter.ConvertTo<string?>(
            new PlatformSettingDefinition("test.null", "sec", PlatformSettingValueType.String, null, new(), "T", "D"), null));
        Assert.Throws<InvalidOperationException>(() => PlatformSettingValueConverter.ConvertTo<int>(
            new PlatformSettingDefinition("test.nullint", "sec", PlatformSettingValueType.Integer, null, new(), "T", "D"), null));
        Assert.Throws<NotSupportedException>(() => PlatformSettingValueConverter.ConvertTo<Guid>(longDef, null));
    }

    [Fact]
    public async Task Additional_Validator_Reset_And_Entity_Edge_Cases_Work()
    {
        Assert.Throws<ArgumentException>(() => Taboor_Domain.Entities.Settings.PlatformSettingSection.Create("", null, null, DateTime.UtcNow));
        Assert.Throws<ArgumentException>(() => Taboor_Domain.Entities.Settings.PlatformSettingEntry.Create("", "sec", PlatformSettingValueType.String, "v", 1, null, null, DateTime.UtcNow));
        Assert.Throws<ArgumentException>(() => Taboor_Domain.Entities.Settings.PlatformSettingEntry.Create("k", "", PlatformSettingValueType.String, "v", 1, null, null, DateTime.UtcNow));

        using var fixtureFactory = CreateFixtureFactory();
        var adminClient = await CreateClientForFactoryAsync(fixtureFactory, "admin@taboor.com");

        // Unimplemented section update rejected
        var plannedRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/fixture-planned",
            new UpdatePlatformSettingSectionRequest(new Dictionary<string, string?> { ["k"] = "v" }, "initial", null));
        Assert.Equal(HttpStatusCode.BadRequest, plannedRes.StatusCode);

        // Unknown section -> 404
        var notFoundRes = await adminClient.GetAsync("/api/platform/settings/sections/unknown-section");
        Assert.Equal(HttpStatusCode.NotFound, notFoundRes.StatusCode);

        // MinLength, MaxLength, Decimal range, InvalidEnum, CustomValidator, Required empty
        var edgeValidationRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/fixture-general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    ["fixture.siteName"] = "",
                    ["fixture.taxRate"] = "1.5",
                    ["fixture.mode"] = "InvalidMode",
                    ["fixture.maxRetries"] = "0"
                },
                "initial",
                null));
        Assert.Equal(HttpStatusCode.BadRequest, edgeValidationRes.StatusCode);

        var minLenRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/fixture-general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    ["fixture.siteName"] = "A",
                    ["fixture.optionalNote"] = "forbidden",
                    ["fixture.taxRate"] = "-0.1",
                    ["fixture.supportUrl"] = "https://valid.taboor.app"
                },
                "initial",
                null));
        Assert.Equal(HttpStatusCode.BadRequest, minLenRes.StatusCode);

        var maxLenRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/fixture-general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    ["fixture.optionalNote"] = new string('x', 30)
                },
                "initial",
                null));
        Assert.Equal(HttpStatusCode.BadRequest, maxLenRes.StatusCode);

        // Optional null clearing + unknown key in reset + noop reset on section with no overrides
        var noopReset = await adminClient.PostAsJsonAsync("/api/platform/settings/sections/fixture-general/reset",
            new ResetPlatformSettingSectionRequest(null, "initial", null));
        Assert.Equal(HttpStatusCode.OK, noopReset.StatusCode);

        var badReset = await adminClient.PostAsJsonAsync("/api/platform/settings/sections/fixture-general/reset",
            new ResetPlatformSettingSectionRequest(["fixture.unknownKey"], "initial", null));
        Assert.Equal(HttpStatusCode.BadRequest, badReset.StatusCode);

        using (var scope = fixtureFactory.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>();
            await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
                svc.GetSectionModelAsync("missing-sec", _ => 1));
            await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
                svc.GetValueAsync<string>("missing.key"));
        }

        // Partial reset by settingKeys & reverting override by setting back to DefaultValue
        var init = (await (await adminClient.GetAsync("/api/platform/settings/sections/fixture-general"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        var update = (await (await adminClient.PutAsJsonAsync("/api/platform/settings/sections/fixture-general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    ["fixture.siteName"] = "TempName",
                    ["fixture.maxRetries"] = "7"
                },
                init.ConcurrencyStamp,
                "Partial test"))).Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

        var partialReset = (await (await adminClient.PostAsJsonAsync("/api/platform/settings/sections/fixture-general/reset",
            new ResetPlatformSettingSectionRequest(["fixture.maxRetries"], update.ConcurrencyStamp, "Reset one key")))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.False(partialReset.Settings.Single(s => s.Key == "fixture.maxRetries").IsOverridden);
        Assert.True(partialReset.Settings.Single(s => s.Key == "fixture.siteName").IsOverridden);

        // Reverting remaining override back to default removes its override row cleanly
        var backToDefault = (await (await adminClient.PutAsJsonAsync("/api/platform/settings/sections/fixture-general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?> { ["fixture.siteName"] = "Taboor" },
                partialReset.ConcurrencyStamp,
                "Back to default"))).Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.False(backToDefault.Settings.Single(s => s.Key == "fixture.siteName").IsOverridden);
    }

    [Fact]
    public async Task Production_Endpoints_Return_Infrastructure_Status_With_Zero_Fake_Settings()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        var overviewRes = await adminClient.GetAsync("/api/platform/settings");
        Assert.Equal(HttpStatusCode.OK, overviewRes.StatusCode);
        var overview = (await overviewRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingsOverviewDto>>(JsonOptions))!.Data!;
        Assert.Equal(11, overview.Infrastructure.RegisteredSectionsCount);
        Assert.Equal(78, overview.Infrastructure.ActiveProductionSettingsCount);
        Assert.Equal(11, overview.Sections.Count);
        Assert.True(overview.Sections.Single(s => s.SectionKey == "general").IsImplemented);
        Assert.Equal(0, overview.Sections.Count(s => !s.IsImplemented));

        var sectionRes = await adminClient.GetAsync("/api/platform/settings/sections/notifications");
        Assert.Equal(HttpStatusCode.OK, sectionRes.StatusCode);
        var detail = (await sectionRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.True(detail.IsImplemented);
        Assert.NotEmpty(detail.Settings);

        var anonClient = _factory.CreateClient();
        var publicRes = await anonClient.GetAsync("/api/public/platform-config");
        Assert.Equal(HttpStatusCode.OK, publicRes.StatusCode);
        var pub = (await publicRes.Content.ReadFromJsonAsync<ApiResponse<PublicPlatformConfigDto>>(JsonOptions))!.Data!;
        Assert.Equal("Taboor", pub.Branding?.PlatformNameEn);
    }

    [Fact]
    public async Task EndToEnd_Settings_Lifecycle_Validation_Concurrency_Cache_Audit_And_Public_Allowlist()
    {
        using var fixtureFactory = CreateFixtureFactory();
        var adminClient = await CreateClientForFactoryAsync(fixtureFactory, "admin@taboor.com");
        var anonClient = fixtureFactory.CreateClient();

        // 1. Unauthorized anonymous access to admin endpoint is rejected
        var unauthRes = await anonClient.GetAsync("/api/platform/settings");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthRes.StatusCode);

        // 2. Non-privileged user gets 403 Forbidden
        var noPermEmail = $"noperm-settings-{Guid.NewGuid():N}@taboor.com";
        await EnsureUserWithPermissionsAsync(noPermEmail, []);
        var noPermClient = await CreateClientForFactoryAsync(fixtureFactory, noPermEmail);
        var forbidView = await noPermClient.GetAsync("/api/platform/settings/sections/fixture-general");
        Assert.Equal(HttpStatusCode.Forbidden, forbidView.StatusCode);

        // View-only user cannot update or reset
        var viewOnlyEmail = $"view-settings-{Guid.NewGuid():N}@taboor.com";
        await EnsureUserWithPermissionsAsync(viewOnlyEmail, [Permissions.Settings.View]);
        var viewOnlyClient = await CreateClientForFactoryAsync(fixtureFactory, viewOnlyEmail);
        Assert.Equal(HttpStatusCode.OK, (await viewOnlyClient.GetAsync("/api/platform/settings/sections/fixture-general")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewOnlyClient.PutAsJsonAsync("/api/platform/settings/sections/fixture-general",
            new UpdatePlatformSettingSectionRequest(new Dictionary<string, string?> { ["fixture.siteName"] = "X" }, "initial", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewOnlyClient.PostAsJsonAsync("/api/platform/settings/sections/fixture-general/reset",
            new ResetPlatformSettingSectionRequest(null, "initial", null))).StatusCode);

        // 3. Admin loads initial state (two admins simulate concurrent edit)
        int initialAuditCount;
        using (var scope = fixtureFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            initialAuditCount = await db.AuditLogs
                .CountAsync(a => a.EntityType == "PlatformSettingSection" && a.EntityId == "fixture-general");
        }
        var initialDetail = (await (await adminClient.GetAsync("/api/platform/settings/sections/fixture-general"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        var stamp1 = initialDetail.ConcurrencyStamp;
        var stamp2 = initialDetail.ConcurrencyStamp;

        // 4. Reject unknown setting, read-only setting, invalid range/email/URL/HTTPS, and cross-field dependency
        var invalidRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/fixture-general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    ["fixture.unknownKey"] = "abc",
                    ["fixture.immutableVersion"] = "v2",
                    ["fixture.maxRetries"] = "99",
                    ["fixture.supportUrl"] = "http://insecure.example.com",
                    ["fixture.supportEmail"] = "not-an-email"
                },
                stamp1,
                "Invalid test"));
        Assert.Equal(HttpStatusCode.BadRequest, invalidRes.StatusCode);

        // Cross-field validation failure must not partially persist
        var crossFieldRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/fixture-general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    ["fixture.siteName"] = "UpdatedBeforeFail",
                    ["fixture.minWindow"] = "50",
                    ["fixture.maxWindow"] = "10"
                },
                stamp1,
                "Cross field fail"));
        Assert.Equal(HttpStatusCode.BadRequest, crossFieldRes.StatusCode);

        // 5. Missing concurrency stamp is rejected
        var missingStampRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/fixture-general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?> { ["fixture.siteName"] = "NewName" },
                "",
                null));
        Assert.Equal(HttpStatusCode.BadRequest, missingStampRes.StatusCode);

        // 6. Valid atomic update including sensitive field
        var updateRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/fixture-general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    ["fixture.siteName"] = "Taboor Enterprise",
                    ["fixture.maxRetries"] = "5",
                    ["fixture.maintenanceBanner"] = "true",
                    ["fixture.apiSecret"] = "super-secret-value-123"
                },
                stamp1,
                "Initial configuration"));
        Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);
        var updatedDetail = (await updateRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(initialDetail.Version + 1, updatedDetail.Version);
        Assert.NotEqual(stamp1, updatedDetail.ConcurrencyStamp);
        Assert.Equal("Taboor Enterprise", updatedDetail.Settings.Single(s => s.Key == "fixture.siteName").EffectiveValue);
        Assert.Equal("[REDACTED]", updatedDetail.Settings.Single(s => s.Key == "fixture.apiSecret").EffectiveValue);

        // 7. Second admin submitting stale stamp gets 409 Conflict and does NOT overwrite
        var conflictRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/fixture-general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?> { ["fixture.siteName"] = "StaleOverwrite" },
                stamp2,
                "Stale edit"));
        Assert.Equal(HttpStatusCode.Conflict, conflictRes.StatusCode);

        // 8. Strongly typed read via DI & cache verification
        using (var scope = fixtureFactory.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>();
            var model = await svc.GetSectionModelAsync("fixture-general", dict => new TestGeneralSectionModel(
                dict["fixture.siteName"]!,
                int.Parse(dict["fixture.maxRetries"]!),
                decimal.Parse(dict["fixture.taxRate"]!),
                bool.Parse(dict["fixture.maintenanceBanner"]!),
                dict["fixture.mode"]!,
                dict["fixture.supportUrl"]!,
                dict["fixture.supportEmail"]!,
                System.Text.Json.JsonSerializer.Deserialize<List<string>>(dict["fixture.allowedDomains"]!)!));
            Assert.Equal("Taboor Enterprise", model.SiteName);
            Assert.Equal(5, model.MaxRetries);
            Assert.True(model.MaintenanceBanner);
        }

        // 9. Cache invalidation & restart persistence check
        using (var scope = fixtureFactory.Services.CreateScope())
        {
            var cache = scope.ServiceProvider.GetRequiredService<IPlatformSettingsCache>();
            Assert.True(cache.GetCachedEntryCount() >= 1);
            cache.InvalidateAll();
            Assert.Equal(0, cache.GetCachedEntryCount());

            var svc = scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>();
            var siteName = await svc.GetValueAsync<string>("fixture.siteName");
            Assert.Equal("Taboor Enterprise", siteName);
        }

        // 10. Public allowlist exposes ONLY IsPublic && !IsSensitive
        var publicRes = await anonClient.GetAsync("/api/public/platform-config");
        Assert.Equal(HttpStatusCode.OK, publicRes.StatusCode);
        var pub = (await publicRes.Content.ReadFromJsonAsync<ApiResponse<PublicPlatformConfigDto>>(JsonOptions))!.Data!;
        Assert.Equal("Taboor Enterprise", pub.Settings["fixture.siteName"]);
        Assert.Equal("true", pub.Settings["fixture.maintenanceBanner"]);
        Assert.False(pub.Settings.ContainsKey("fixture.apiSecret"));
        Assert.False(pub.Settings.ContainsKey("fixture.maxRetries"));

        // 11. Audit log recorded update with redacted secret and no-op does not record extra audit row
        using (var scope = fixtureFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var logs = await db.AuditLogs
                .Where(a => a.EntityType == "PlatformSettingSection" && a.EntityId == "fixture-general")
                .OrderBy(a => a.CreatedAt)
                .ToListAsync();
            Assert.Equal(initialAuditCount + 1, logs.Count);
            var latestLog = logs[^1];
            Assert.DoesNotContain("super-secret-value-123", latestLog.NewValuesJson ?? string.Empty);
            Assert.Contains("[REDACTED]", latestLog.NewValuesJson ?? string.Empty);
        }

        // No-op update
        var noopRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/fixture-general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?> { ["fixture.siteName"] = "Taboor Enterprise" },
                updatedDetail.ConcurrencyStamp,
                null));
        Assert.Equal(HttpStatusCode.OK, noopRes.StatusCode);
        var noopDetail = (await noopRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(updatedDetail.Version, noopDetail.Version);

        // 12. Reset defaults restores overrides & writes reset audit entry
        var resetRes = await adminClient.PostAsJsonAsync("/api/platform/settings/sections/fixture-general/reset",
            new ResetPlatformSettingSectionRequest(null, updatedDetail.ConcurrencyStamp, "Restore defaults"));
        Assert.Equal(HttpStatusCode.OK, resetRes.StatusCode);
        var resetDetail = (await resetRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(updatedDetail.Version + 1, resetDetail.Version);
        Assert.Equal("Taboor", resetDetail.Settings.Single(s => s.Key == "fixture.siteName").EffectiveValue);
        Assert.All(resetDetail.Settings, s => Assert.False(s.IsOverridden));

        using (var scope = fixtureFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var logs = await db.AuditLogs
                .Where(a => a.EntityType == "PlatformSettingSection" && a.EntityId == "fixture-general")
                .OrderBy(a => a.CreatedAt)
                .ToListAsync();
            Assert.Equal(initialAuditCount + 2, logs.Count);
            Assert.Equal(HistoryEventKeys.PlatformSettingsUpdated, logs[^2].EventKey);
            Assert.Equal(HistoryEventKeys.PlatformSettingsReset, logs[^1].EventKey);
        }
    }
}
