using System.Buffers.Binary;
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
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.General;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class GeneralPlatformSettingsTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public GeneralPlatformSettingsTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    private static byte[] CreateMinimalPngBytes(int width = 64, int height = 64)
    {
        var bytes = new byte[33];
        // PNG signature
        bytes[0] = 0x89; bytes[1] = 0x50; bytes[2] = 0x4E; bytes[3] = 0x47;
        bytes[4] = 0x0D; bytes[5] = 0x0A; bytes[6] = 0x1A; bytes[7] = 0x0A;
        // IHDR length (13)
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8, 4), 13);
        bytes[12] = (byte)'I'; bytes[13] = (byte)'H'; bytes[14] = (byte)'D'; bytes[15] = (byte)'R';
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);
        bytes[24] = 8; // bit depth
        bytes[25] = 6; // RGBA
        return bytes;
    }

    private static byte[] CreateMinimalWebpLosslessBytes(int width = 64, int height = 64)
    {
        var bytes = new byte[30];
        bytes[0] = (byte)'R'; bytes[1] = (byte)'I'; bytes[2] = (byte)'F'; bytes[3] = (byte)'F';
        bytes[8] = (byte)'W'; bytes[9] = (byte)'E'; bytes[10] = (byte)'B'; bytes[11] = (byte)'P';
        bytes[12] = (byte)'V'; bytes[13] = (byte)'P'; bytes[14] = (byte)'8'; bytes[15] = (byte)'L';
        uint packed = (uint)((width - 1) & 0x3FFF) | ((uint)((height - 1) & 0x3FFF) << 14);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(21, 4), packed);
        return bytes;
    }

    private static byte[] CreateMinimalWebpLossyBytes(ushort width = 64, ushort height = 64)
    {
        var bytes = new byte[30];
        bytes[0] = (byte)'R'; bytes[1] = (byte)'I'; bytes[2] = (byte)'F'; bytes[3] = (byte)'F';
        bytes[8] = (byte)'W'; bytes[9] = (byte)'E'; bytes[10] = (byte)'B'; bytes[11] = (byte)'P';
        bytes[12] = (byte)'V'; bytes[13] = (byte)'P'; bytes[14] = (byte)'8'; bytes[15] = (byte)' ';
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(26, 2), width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28, 2), height);
        return bytes;
    }

    private static byte[] CreateMinimalWebpExtendedBytes(int width = 64, int height = 64)
    {
        var bytes = new byte[30];
        bytes[0] = (byte)'R'; bytes[1] = (byte)'I'; bytes[2] = (byte)'F'; bytes[3] = (byte)'F';
        bytes[8] = (byte)'W'; bytes[9] = (byte)'E'; bytes[10] = (byte)'B'; bytes[11] = (byte)'P';
        bytes[12] = (byte)'V'; bytes[13] = (byte)'P'; bytes[14] = (byte)'8'; bytes[15] = (byte)'X';
        int w = width - 1;
        int h = height - 1;
        bytes[24] = (byte)(w & 0xFF); bytes[25] = (byte)((w >> 8) & 0xFF); bytes[26] = (byte)((w >> 16) & 0xFF);
        bytes[27] = (byte)(h & 0xFF); bytes[28] = (byte)((h >> 8) & 0xFF); bytes[29] = (byte)((h >> 16) & 0xFF);
        return bytes;
    }

    private static byte[] CreateMinimalIcoBytes(byte width = 32, byte height = 32)
    {
        var bytes = new byte[22];
        bytes[0] = 0x00; bytes[1] = 0x00; bytes[2] = 0x01; bytes[3] = 0x00;
        bytes[4] = 0x01; bytes[5] = 0x00; // 1 image
        bytes[6] = width;
        bytes[7] = height;
        return bytes;
    }

    private static MultipartFormDataContent BuildFileContent(byte[] bytes, string fileName, string contentType)
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", fileName);
        return form;
    }

    private async Task<string> EnsureUserWithPermissionsAsync(string email, params string[] permissions)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var roleName = $"GenRole_{Guid.NewGuid():N}";
        var role = ApplicationRole.CreateCustom(roleName, "General test role");
        await roleManager.CreateAsync(role);
        foreach (var p in permissions)
        {
            await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, p));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "General Test User",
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

    [Fact]
    public async Task Section_Specific_Permissions_Enforce_Authorization_Hierarchy()
    {
        // Global View only (missing General.View) -> 403 on GET /sections/general
        var globalViewOnly = $"gview-{Guid.NewGuid():N}@taboor.com";
        await EnsureUserWithPermissionsAsync(globalViewOnly, Permissions.Settings.View);
        var globalClient = await CreateClientForEmailAsync(globalViewOnly);
        Assert.Equal(HttpStatusCode.Forbidden, (await globalClient.GetAsync("/api/platform/settings/sections/general")).StatusCode);

        // View only (Settings.View + General.View) -> GET OK, PUT/POST 403
        var viewOnly = $"genview-{Guid.NewGuid():N}@taboor.com";
        await EnsureUserWithPermissionsAsync(viewOnly, Permissions.Settings.View, Permissions.Settings.General.View);
        var viewClient = await CreateClientForEmailAsync(viewOnly);
        Assert.Equal(HttpStatusCode.OK, (await viewClient.GetAsync("/api/platform/settings/sections/general")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewClient.PutAsJsonAsync("/api/platform/settings/sections/general",
            new UpdatePlatformSettingSectionRequest(new Dictionary<string, string?> { [GeneralSettingKeys.PlatformNameEn] = "X" }, "initial", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewClient.PostAsync("/api/platform/settings/general/assets/lightLogo",
            BuildFileContent(CreateMinimalPngBytes(), "logo.png", "image/png"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewClient.PostAsJsonAsync("/api/platform/settings/sections/general/reset",
            new ResetPlatformSettingSectionRequest(null, "initial", null))).StatusCode);

        // Manage without RestoreDefaults -> reset is 403
        var manageOnly = $"genmanage-{Guid.NewGuid():N}@taboor.com";
        await EnsureUserWithPermissionsAsync(manageOnly,
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.General.View,
            Permissions.Settings.General.Manage);
        var manageClient = await CreateClientForEmailAsync(manageOnly);
        Assert.Equal(HttpStatusCode.Forbidden, (await manageClient.PostAsJsonAsync("/api/platform/settings/sections/general/reset",
            new ResetPlatformSettingSectionRequest(null, "initial", null))).StatusCode);
    }

    [Fact]
    public async Task Asset_Upload_Validation_Rejects_Svg_Oversized_And_Invalid_Images()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        // Reject SVG
        var svgBytes = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>");
        var svgRes = await adminClient.PostAsync("/api/platform/settings/general/assets/lightLogo",
            BuildFileContent(svgBytes, "logo.svg", "image/svg+xml"));
        Assert.Equal(HttpStatusCode.BadRequest, svgRes.StatusCode);

        // Reject fake PNG (invalid magic bytes)
        var fakeRes = await adminClient.PostAsync("/api/platform/settings/general/assets/lightLogo",
            BuildFileContent(Encoding.UTF8.GetBytes("not-a-png-file"), "evil.png", "image/png"));
        Assert.Equal(HttpStatusCode.BadRequest, fakeRes.StatusCode);

        // Reject oversized favicon (> 512 KB)
        var bigFavicon = new byte[513 * 1024];
        var bigRes = await adminClient.PostAsync("/api/platform/settings/general/assets/favicon",
            BuildFileContent(bigFavicon, "fav.ico", "image/x-icon"));
        Assert.Equal(HttpStatusCode.BadRequest, bigRes.StatusCode);

        // Reject invalid assetKind
        var badKindRes = await adminClient.PostAsync("/api/platform/settings/general/assets/unknownKind",
            BuildFileContent(CreateMinimalPngBytes(), "logo.png", "image/png"));
        Assert.Equal(HttpStatusCode.BadRequest, badKindRes.StatusCode);

        // Reject tiny dimensions (< 32px for logo) & empty file
        var tinyRes = await adminClient.PostAsync("/api/platform/settings/general/assets/darkLogo",
            BuildFileContent(CreateMinimalPngBytes(8, 8), "tiny.png", "image/png"));
        Assert.Equal(HttpStatusCode.BadRequest, tinyRes.StatusCode);

        var emptyRes = await adminClient.PostAsync("/api/platform/settings/general/assets/darkLogo",
            BuildFileContent([], "empty.png", "image/png"));
        Assert.Equal(HttpStatusCode.BadRequest, emptyRes.StatusCode);

        // WebP VP8, VP8L, VP8X & ICO 256px decoding
        Assert.True(Taboor_Infrastructure.Services.Settings.PlatformBrandingAssetStorage.TryDecodeImage(
            CreateMinimalWebpLosslessBytes(96, 48), false, out var extL, out var ctL, out var wL, out var hL));
        Assert.Equal(".webp", extL);
        Assert.Equal("image/webp", ctL);
        Assert.Equal(96, wL);
        Assert.Equal(48, hL);

        Assert.True(Taboor_Infrastructure.Services.Settings.PlatformBrandingAssetStorage.TryDecodeImage(
            CreateMinimalWebpLossyBytes(120, 60), false, out _, out _, out var wLossy, out var hLossy));
        Assert.Equal(120, wLossy);
        Assert.Equal(60, hLossy);

        Assert.True(Taboor_Infrastructure.Services.Settings.PlatformBrandingAssetStorage.TryDecodeImage(
            CreateMinimalWebpExtendedBytes(200, 100), false, out _, out _, out var wExt, out var hExt));
        Assert.Equal(200, wExt);
        Assert.Equal(100, hExt);

        Assert.True(Taboor_Infrastructure.Services.Settings.PlatformBrandingAssetStorage.TryDecodeImage(
            CreateMinimalIcoBytes(0, 0), true, out var extIco, out var ctIco, out var wIco, out var hIco));
        Assert.Equal(".ico", extIco);
        Assert.Equal("image/x-icon", ctIco);
        Assert.Equal(256, wIco);
        Assert.Equal(256, hIco);
    }

    [Fact]
    public async Task General_Settings_EndToEnd_Branding_Lifecycle_Emails_Exports_And_Tenant_Isolation()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var anonClient = _factory.CreateClient();

        // 1. Seed a tenant to verify Tenant Branding Isolation
        Guid tenantId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tenant = Tenant.Create(
                "Clinic Isolation Test",
                "clinic-isolation-test",
                "isolation@clinic.com",
                "+201000001122",
                logoUrl: "/uploads/logos/clinic-custom.png");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        // 2. Load initial General Settings
        var initialDetail = (await (await adminClient.GetAsync("/api/platform/settings/sections/general"))
            .Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.True(initialDetail.IsImplemented);
        Assert.Equal(22, initialDetail.Settings.Count);
        var stamp0 = initialDetail.ConcurrencyStamp;

        // 3. Reject HTML/script injection and invalid phone numbers
        var invalidRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    [GeneralSettingKeys.PlatformNameEn] = "<script>alert(1)</script>",
                    [GeneralSettingKeys.ContactPhone] = "invalid-phone",
                    [GeneralSettingKeys.OfficialWebsite] = "javascript:alert(1)"
                },
                stamp0,
                null));
        Assert.Equal(HttpStatusCode.BadRequest, invalidRes.StatusCode);

        // 4. Stage valid PNG light logo + ICO favicon
        var stageLightRes = await adminClient.PostAsync("/api/platform/settings/general/assets/lightLogo",
            BuildFileContent(CreateMinimalPngBytes(128, 128), "light.png", "image/png"));
        Assert.Equal(HttpStatusCode.OK, stageLightRes.StatusCode);
        var stagedLight = (await stageLightRes.Content.ReadFromJsonAsync<ApiResponse<StagedBrandingAssetResult>>(JsonOptions))!.Data!;
        Assert.StartsWith("staging:", stagedLight.StagingAssetId);

        // Staged preview requires auth & works for admin
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync(stagedLight.PreviewUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync(stagedLight.PreviewUrl)).StatusCode);

        var stageFavRes = await adminClient.PostAsync("/api/platform/settings/general/assets/favicon",
            BuildFileContent(CreateMinimalIcoBytes(32, 32), "favicon.ico", "image/x-icon"));
        Assert.Equal(HttpStatusCode.OK, stageFavRes.StatusCode);
        var stagedFav = (await stageFavRes.Content.ReadFromJsonAsync<ApiResponse<StagedBrandingAssetResult>>(JsonOptions))!.Data!;

        // 5. Save General Settings with custom names, international & Egyptian phones, contact, social, company, & staged assets
        var updateRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?>
                {
                    [GeneralSettingKeys.PlatformNameEn] = "Taboor Pro",
                    [GeneralSettingKeys.PlatformNameAr] = "طابور برو",
                    [GeneralSettingKeys.LightLogoAsset] = stagedLight.StagingAssetId,
                    [GeneralSettingKeys.FaviconAsset] = stagedFav.StagingAssetId,
                    [GeneralSettingKeys.SupportEmail] = "help@taboorpro.app",
                    [GeneralSettingKeys.ContactPhone] = "+44 20 7946 0958",
                    [GeneralSettingKeys.WhatsappNumber] = "+20 100 123 4567",
                    [GeneralSettingKeys.OfficialWebsite] = "https://taboorpro.app",
                    [GeneralSettingKeys.FacebookUrl] = "https://facebook.com/taboorpro",
                    [GeneralSettingKeys.CopyrightTextEn] = "© 2026 Taboor Pro LLC",
                    [GeneralSettingKeys.CopyrightTextAr] = "© 2026 طابور برو"
                },
                stamp0,
                "Configure custom branding"));
        Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);
        var updatedDetail = (await updateRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        var activeLightId = updatedDetail.Settings.Single(s => s.Key == GeneralSettingKeys.LightLogoAsset).EffectiveValue!;
        Assert.False(activeLightId.StartsWith("staging:", StringComparison.Ordinal));

        // 6. Concurrency conflict check preserves latest persisted values
        var conflictRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?> { [GeneralSettingKeys.PlatformNameEn] = "Stale Name" },
                stamp0,
                null));
        Assert.Equal(HttpStatusCode.Conflict, conflictRes.StatusCode);

        // 7. Public config exposes allowlisted branding & active asset downloads anonymously
        var publicRes = await anonClient.GetAsync("/api/public/platform-config");
        Assert.Equal(HttpStatusCode.OK, publicRes.StatusCode);
        var pub = (await publicRes.Content.ReadFromJsonAsync<ApiResponse<PublicPlatformConfigDto>>(JsonOptions))!.Data!;
        Assert.NotNull(pub.Branding);
        Assert.Equal("Taboor Pro", pub.Branding!.PlatformNameEn);
        Assert.Equal("طابور برو", pub.Branding.PlatformNameAr);
        Assert.Equal("help@taboorpro.app", pub.Branding.SupportEmail);
        Assert.NotNull(pub.Branding.LightLogoUrl);
        Assert.NotNull(pub.Branding.FaviconUrl);
        Assert.Equal("https://facebook.com/taboorpro", pub.Branding.SocialLinks.FacebookUrl);
        Assert.Null(pub.Branding.SocialLinks.InstagramUrl);

        var assetRes = await anonClient.GetAsync(pub.Branding.LightLogoUrl!);
        Assert.Equal(HttpStatusCode.OK, assetRes.StatusCode);
        Assert.Equal("image/png", assetRes.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", assetRes.Headers.GetValues("X-Content-Type-Options").Single());

        // 8. Email templates & Exports reflect updated platform branding
        using (var scope = _factory.Services.CreateScope())
        {
            var emailSvc = scope.ServiceProvider.GetRequiredService<IEmailTemplateService>();
            var enHtml = emailSvc.GenerateVerificationEmail("123456", "en");
            var arHtml = emailSvc.GenerateVerificationEmail("123456", "ar");
            Assert.Contains("Taboor Pro", enHtml);
            Assert.Contains("help@taboorpro.app", enHtml);
            Assert.Contains("Taboor Pro LLC", enHtml);
            Assert.Contains("طابور برو", arHtml);

            var inviteHtml = emailSvc.GenerateUserInvitationEmail("Ahmed", "https://taboor.app/invite", 48, "en");
            Assert.Contains("Taboor Pro", inviteHtml);
            var emailChangeHtml = emailSvc.GenerateEmailChangeVerificationEmail("Ahmed", "https://taboor.app/verify", "new@taboor.app", 24, "ar");
            Assert.Contains("طابور برو", emailChangeHtml);
            var emailNotifyHtml = emailSvc.GenerateEmailChangeNotificationEmail("Ahmed", "new@taboor.app", "en");
            Assert.Contains("Taboor Pro", emailNotifyHtml);
            var resetConfirmHtml = emailSvc.GeneratePasswordResetConfirmationEmail("ar");
            Assert.Contains("طابور برو", resetConfirmHtml);
            var welcomeHtml = emailSvc.GenerateTenantOwnerWelcomeEmail("Acme", "Ahmed", "123456", "en", "https://taboor.app/setup");
            Assert.Contains("Taboor Pro", welcomeHtml);

            var doc = new ExportFileDocument(
                Title: "Summary Report",
                Subtitle: "Unit verification",
                DateRangeLabel: "Last 30 days",
                GeneratedBy: "admin@taboor.com",
                GeneratedAtUtc: DateTime.UtcNow,
                IsRtl: false,
                IncludeCharts: false,
                Scope: ExportScope.CompleteReport,
                Kpis: [new ExportKpiItem("Total", "10")],
                Charts: [],
                Columns: [new ExportColumnDefinition("col", "Col")],
                Rows: [new Dictionary<string, object?> { ["col"] = "row" }]);

            var generators = scope.ServiceProvider.GetServices<IExportFileGenerator>().ToDictionary(g => g.Format);
            var pdfBytes = await generators[ExportFormat.Pdf].GenerateAsync(doc, CancellationToken.None);
            Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdfBytes, 0, 4));

            var wordBytes = await generators[ExportFormat.Word].GenerateAsync(doc, CancellationToken.None);
            using (var wms = new MemoryStream(wordBytes))
            using (var wordDoc = WordprocessingDocument.Open(wms, false))
            {
                var headerText = wordDoc.MainDocumentPart!.HeaderParts.First().Header.InnerText;
                Assert.Contains("Taboor Pro", headerText);
            }

            var excelBytes = await generators[ExportFormat.Excel].GenerateAsync(doc, CancellationToken.None);
            using var zip = new ZipArchive(new MemoryStream(excelBytes), ZipArchiveMode.Read);
            Assert.NotNull(zip.GetEntry("xl/worksheets/sheet1.xml"));

            // Verify tenant branding remained isolated
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tenantAfter = await db.Tenants.AsNoTracking().SingleAsync(t => t.Id == tenantId);
            Assert.Equal("Clinic Isolation Test", tenantAfter.Name);
            Assert.Equal("/uploads/logos/clinic-custom.png", tenantAfter.LogoUrl);
        }

        // 9. Clear optional field & restore defaults cleans up active assets
        var clearRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/general",
            new UpdatePlatformSettingSectionRequest(
                new Dictionary<string, string?> { [GeneralSettingKeys.FacebookUrl] = "" },
                updatedDetail.ConcurrencyStamp,
                "Clear optional field"));
        Assert.Equal(HttpStatusCode.OK, clearRes.StatusCode);
        var clearedDetail = (await clearRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.Null(clearedDetail.Settings.Single(s => s.Key == GeneralSettingKeys.FacebookUrl).EffectiveValue);

        var resetRes = await adminClient.PostAsJsonAsync("/api/platform/settings/sections/general/reset",
            new ResetPlatformSettingSectionRequest(null, clearedDetail.ConcurrencyStamp, "Restore Taboor defaults"));
        Assert.Equal(HttpStatusCode.OK, resetRes.StatusCode);
        var resetDetail = (await resetRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(GeneralSettingsDefaults.PlatformNameEn, resetDetail.Settings.Single(s => s.Key == GeneralSettingKeys.PlatformNameEn).EffectiveValue);
        Assert.Null(resetDetail.Settings.Single(s => s.Key == GeneralSettingKeys.LightLogoAsset).EffectiveValue);

        // Old active asset URL now returns 404
        Assert.Equal(HttpStatusCode.NotFound, (await anonClient.GetAsync(pub.Branding.LightLogoUrl!)).StatusCode);

        // Audit logs recorded updates & reset
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var logs = await db.AuditLogs
                .Where(a => a.EntityType == "PlatformSettingSection" && a.EntityId == "general")
                .ToListAsync();
            Assert.Contains(logs, l => l.EventKey == HistoryEventKeys.PlatformSettingsUpdated);
            Assert.Contains(logs, l => l.EventKey == HistoryEventKeys.PlatformSettingsReset);
        }
    }
}
