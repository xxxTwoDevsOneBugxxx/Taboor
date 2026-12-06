using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Localization;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Application.Resources;
using Taboor_Application.Services;
using Xunit;

namespace Taboor.Tests;

public class LocalizationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    [Fact]
    public async Task PermissionsEndpoint_ReturnsArabicAndEnglish_AndFallsBackForUnsupportedCulture()
    {
        using var factory = new TaboorApiFactory();
        using var client = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        // Arabic
        var arRequest = new HttpRequestMessage(HttpMethod.Get, "/api/platform/permissions");
        arRequest.Headers.AcceptLanguage.ParseAdd("ar");
        var arResp = await client.SendAsync(arRequest);
        Assert.Equal(HttpStatusCode.OK, arResp.StatusCode);
        Assert.Contains("Accept-Language", arResp.Headers.Vary);

        var arItems = (await arResp.Content.ReadFromJsonAsync<ApiResponse<List<PermissionItemDto>>>(JsonOptions))!.Data!;
        var arRolesView = arItems.First(p => p.Key == Permissions.Roles.View);
        Assert.Equal("عرض الأدوار", arRolesView.DisplayName);
        Assert.Equal("إدارة الأدوار", arRolesView.GroupName);

        // English
        var enRequest = new HttpRequestMessage(HttpMethod.Get, "/api/platform/permissions");
        enRequest.Headers.AcceptLanguage.ParseAdd("en");
        var enResp = await client.SendAsync(enRequest);
        Assert.Equal(HttpStatusCode.OK, enResp.StatusCode);

        var enItems = (await enResp.Content.ReadFromJsonAsync<ApiResponse<List<PermissionItemDto>>>(JsonOptions))!.Data!;
        var enRolesView = enItems.First(p => p.Key == Permissions.Roles.View);
        Assert.Equal("View Roles", enRolesView.DisplayName);
        Assert.Equal("Role Management", enRolesView.GroupName);

        // Unsupported culture fallback -> English
        var frRequest = new HttpRequestMessage(HttpMethod.Get, "/api/platform/permissions");
        frRequest.Headers.AcceptLanguage.ParseAdd("fr");
        var frResp = await client.SendAsync(frRequest);
        Assert.Equal(HttpStatusCode.OK, frResp.StatusCode);

        var frItems = (await frResp.Content.ReadFromJsonAsync<ApiResponse<List<PermissionItemDto>>>(JsonOptions))!.Data!;
        var frRolesView = frItems.First(p => p.Key == Permissions.Roles.View);
        Assert.Equal("View Roles", frRolesView.DisplayName);
        Assert.Equal(arRolesView.Key, frRolesView.Key);
    }

    [Fact]
    public void PermissionLocalizer_FallsBackToKeyWhenTranslationMissing()
    {
        var stubLocalizer = new MissingTranslationStringLocalizer();
        var localizer = new PermissionLocalizer(stubLocalizer);
        var def = new PermissionDefinition(
            "Platform.Custom.Test",
            "Custom",
            "Missing.Translation.Key",
            "Missing.Group.Key");

        Assert.Equal("Platform.Custom.Test", localizer.GetDisplayName(def));
        Assert.Equal("Custom", localizer.GetGroupName(def));
    }

    private sealed class MissingTranslationStringLocalizer : IStringLocalizer<PermissionResources>
    {
        public LocalizedString this[string name] => new(name, name, resourceNotFound: true);
        public LocalizedString this[string name, params object[] arguments] => new(name, name, resourceNotFound: true);
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => Array.Empty<LocalizedString>();
    }
}
