using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Domain.Entities;
using Xunit;

namespace Taboor.Tests;

public class AuthorizationAndJwtRevocationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    [Fact]
    public async Task UnauthenticatedAndTenantUsers_AreRejectedFromPlatformEndpoints()
    {
        using var factory = new TaboorApiFactory();
        using var anonClient = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/platform/roles")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/Plans")).StatusCode);

        // Business tenant user
        using var businessClient = await factory.CreateAuthenticatedClientAsync("customer@taboor.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await businessClient.GetAsync("/api/platform/roles")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await businessClient.GetAsync("/api/Plans")).StatusCode);

        var myPermsResp = await businessClient.GetFromJsonAsync<ApiResponse<List<string>>>("/api/platform/permissions/me", JsonOptions);
        Assert.Empty(myPermsResp!.Data!);

        // Mobile Customer user
        using var customerClient = await factory.CreateAuthenticatedClientAsync("user@taboor.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await customerClient.GetAsync("/api/platform/roles")).StatusCode);
    }

    [Fact]
    public async Task CustomRole_SupportsMultipleRoleUnion_AndImmediateJwtRevocationOnDeactivationOrRemoval()
    {
        using var factory = new TaboorApiFactory();
        using var adminClient = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        // Role A grants Plans.View
        var roleAResp = await adminClient.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "Plans Viewer",
            permissions = new[] { Permissions.Plans.View }
        });
        var roleAId = (await roleAResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions))!.Data!.Id;

        // Role B grants Tenants.View
        var roleBResp = await adminClient.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "Tenants Viewer",
            permissions = new[] { Permissions.Tenants.View }
        });
        var roleBId = (await roleBResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions))!.Data!.Id;

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = "multirole@taboor.test",
                Email = "multirole@taboor.test",
                FullName = "Multi Role User",
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };
            await userManager.CreateAsync(user, "Pass@123");
            await userManager.AddToRoleAsync(user, "Plans Viewer");
            await userManager.AddToRoleAsync(user, "Tenants Viewer");
        }

        // Single JWT issued BEFORE role changes
        using var userClient = await factory.CreateAuthenticatedClientAsync("multirole@taboor.test");

        // Can access both Plans and Tenants, but NOT Roles
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/Plans")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/Tenants")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await userClient.GetAsync("/api/platform/roles")).StatusCode);

        // Deactivate Role A ("Plans Viewer") -> SAME existing JWT must immediately lose Plans.View while keeping Tenants.View!
        await adminClient.PatchAsync($"/api/platform/roles/{roleAId}/deactivate", null);

        Assert.Equal(HttpStatusCode.Forbidden, (await userClient.GetAsync("/api/Plans")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/Tenants")).StatusCode);

        // Remove Tenants.View from Role B -> SAME existing JWT must immediately lose Tenants.View!
        await adminClient.PutAsJsonAsync($"/api/platform/roles/{roleBId}/permissions", new
        {
            permissions = Array.Empty<string>()
        });

        Assert.Equal(HttpStatusCode.Forbidden, (await userClient.GetAsync("/api/Tenants")).StatusCode);

        // Reactivate Role A -> SAME existing JWT regains Plans.View!
        await adminClient.PatchAsync($"/api/platform/roles/{roleAId}/activate", null);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/Plans")).StatusCode);
    }
}
