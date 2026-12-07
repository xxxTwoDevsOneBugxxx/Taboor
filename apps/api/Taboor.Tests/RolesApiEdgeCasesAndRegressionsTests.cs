using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class RolesApiEdgeCasesAndRegressionsTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    [Fact]
    public async Task ValidationAndNotFound_ReturnsExpectedHttpStatusCodes()
    {
        using var factory = new TaboorApiFactory();
        using var adminClient = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        // 400 Validation on empty name & >500 description
        var emptyNameResp = await adminClient.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "   ",
            description = "Valid"
        });
        Assert.Equal(HttpStatusCode.BadRequest, emptyNameResp.StatusCode);

        var tooLongDescResp = await adminClient.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "Valid Role",
            description = new string('X', 501)
        });
        Assert.Equal(HttpStatusCode.BadRequest, tooLongDescResp.StatusCode);

        // 404 on unknown role ID across endpoints
        var missingId = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.GetAsync($"/api/platform/roles/{missingId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.GetAsync($"/api/platform/roles/{missingId}/users")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PutAsJsonAsync($"/api/platform/roles/{missingId}", new { name = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PatchAsync($"/api/platform/roles/{missingId}/activate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PatchAsync($"/api/platform/roles/{missingId}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.DeleteAsync($"/api/platform/roles/{missingId}")).StatusCode);
    }

    [Fact]
    public async Task ActivateAndDeactivate_RejectsRedundantStateTransitions()
    {
        using var factory = new TaboorApiFactory();
        using var adminClient = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        var createResp = await adminClient.PostAsJsonAsync("/api/platform/roles", new { name = "StateCheckRole" });
        var roleId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions))!.Data!.Id;

        // Already active -> 409 Conflict
        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.PatchAsync($"/api/platform/roles/{roleId}/activate", null)).StatusCode);

        // Deactivate -> 200 OK; Deactivate again -> 409 Conflict
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PatchAsync($"/api/platform/roles/{roleId}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.PatchAsync($"/api/platform/roles/{roleId}/deactivate", null)).StatusCode);
    }

    [Fact]
    public async Task AssignedUsersEndpoint_SupportsSearchPaginationAndAuthorization()
    {
        using var factory = new TaboorApiFactory();
        using var adminClient = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        var createResp = await adminClient.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "ViewerOnly",
            permissions = new[] { Permissions.Roles.View }
        });
        var roleId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions))!.Data!.Id;

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var u1 = new ApplicationUser { UserName = "alice@taboor.test", Email = "alice@taboor.test", FullName = "Alice Alpha", EmailConfirmed = true, CreatedAt = DateTime.UtcNow };
            var u2 = new ApplicationUser { UserName = "bob@taboor.test", Email = "bob@taboor.test", FullName = "Bob Beta", EmailConfirmed = true, CreatedAt = DateTime.UtcNow };
            await userManager.CreateAsync(u1, "Pass@123");
            await userManager.CreateAsync(u2, "Pass@123");
            await userManager.AddToRoleAsync(u1, "ViewerOnly");
            await userManager.AddToRoleAsync(u2, "ViewerOnly");
        }

        // Admin searches for "Alice"
        var searchResp = await adminClient.GetFromJsonAsync<ApiResponse<List<RoleAssignedUserDto>>>(
            $"/api/platform/roles/{roleId}/users?search=Alice&pageNumber=1&pageSize=10",
            JsonOptions);
        Assert.Equal(1, searchResp!.Pagination!.TotalCount);
        Assert.Single(searchResp.Data!);
        Assert.Equal("alice@taboor.test", searchResp.Data![0].Email);

        // User with only Roles.View (not Roles.ViewAssignedUsers) is forbidden
        using var viewerClient = await factory.CreateAuthenticatedClientAsync("alice@taboor.test");
        Assert.Equal(HttpStatusCode.OK, (await viewerClient.GetAsync("/api/platform/roles")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewerClient.GetAsync($"/api/platform/roles/{roleId}/users")).StatusCode);
    }

    [Fact]
    public async Task PlansAndTenantsAuthorization_EnforcesGranularPermissionsWithoutRegression()
    {
        using var factory = new TaboorApiFactory();
        using var adminClient = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        await adminClient.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "PlanReaderOnly",
            permissions = new[] { Permissions.Plans.View }
        });

        await adminClient.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "TenantReaderOnly",
            permissions = new[] { Permissions.Tenants.View }
        });

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var planReader = new ApplicationUser { UserName = "planreader@taboor.test", Email = "planreader@taboor.test", FullName = "Plan Reader", EmailConfirmed = true, CreatedAt = DateTime.UtcNow };
            var tenantReader = new ApplicationUser { UserName = "tenantreader@taboor.test", Email = "tenantreader@taboor.test", FullName = "Tenant Reader", EmailConfirmed = true, CreatedAt = DateTime.UtcNow };
            await userManager.CreateAsync(planReader, "Pass@123");
            await userManager.CreateAsync(tenantReader, "Pass@123");
            await userManager.AddToRoleAsync(planReader, "PlanReaderOnly");
            await userManager.AddToRoleAsync(tenantReader, "TenantReaderOnly");
        }

        using var planClient = await factory.CreateAuthenticatedClientAsync("planreader@taboor.test");
        Assert.Equal(HttpStatusCode.OK, (await planClient.GetAsync("/api/Plans")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await planClient.PostAsJsonAsync("/api/Plans", new { name = "Blocked" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await planClient.GetAsync("/api/Tenants")).StatusCode);

        using var tenantClient = await factory.CreateAuthenticatedClientAsync("tenantreader@taboor.test");
        Assert.Equal(HttpStatusCode.OK, (await tenantClient.GetAsync("/api/Tenants")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenantClient.PostAsJsonAsync("/api/Tenants", new { name = "Blocked" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenantClient.GetAsync("/api/Plans")).StatusCode);
    }

    [Fact]
    public async Task LastAdminLockout_BlocksRemovingManagePermissionsWhenNoOtherAdminExists()
    {
        using var factory = new TaboorApiFactory();
        using var adminClient = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        // Create a custom role with ManagePermissions & Roles.View
        var createResp = await adminClient.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "SolePermissionsManager",
            permissions = new[] { Permissions.Roles.View, Permissions.Roles.ManagePermissions }
        });
        var customRoleId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions))!.Data!.Id;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            // Create sole custom manager user
            var soleUser = new ApplicationUser
            {
                UserName = "sole@taboor.test",
                Email = "sole@taboor.test",
                FullName = "Sole Manager",
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };
            await userManager.CreateAsync(soleUser, "Pass@123");
            await userManager.AddToRoleAsync(soleUser, "SolePermissionsManager");

            // Remove all PlatformAdmin / Admin user-role links in this isolated test DB so SolePermissionsManager is the last admin
            var adminRoleIds = await db.Roles
                .Where(r => r.Name == SD.PlatformAdmin || r.Name == SD.LegacyAdmin || r.Name == SD.LegacyPlatformAdmin)
                .Select(r => r.Id)
                .ToListAsync();
            var adminLinks = await db.UserRoles.Where(ur => adminRoleIds.Contains(ur.RoleId)).ToListAsync();
            db.UserRoles.RemoveRange(adminLinks);
            await db.SaveChangesAsync();
        }

        using var soleClient = await factory.CreateAuthenticatedClientAsync("sole@taboor.test");

        // Removing ManagePermissions must be rejected with 409 Conflict
        var removeResp = await soleClient.PutAsJsonAsync($"/api/platform/roles/{customRoleId}/permissions", new
        {
            permissions = new[] { Permissions.Roles.View }
        });
        Assert.Equal(HttpStatusCode.Conflict, removeResp.StatusCode);

        // Verify ManagePermissions is still preserved
        var roleDetail = await soleClient.GetFromJsonAsync<ApiResponse<RoleDetailDto>>($"/api/platform/roles/{customRoleId}", JsonOptions);
        Assert.Contains(Permissions.Roles.ManagePermissions, roleDetail!.Data!.Permissions);
    }

    [Fact]
    public async Task RolePermissionsAndGroupedPermissionsEndpoints_ReturnExpectedPayloads()
    {
        using var factory = new TaboorApiFactory();
        using var adminClient = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        var createResp = await adminClient.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "GroupedTester",
            permissions = new[] { Permissions.Roles.View, Permissions.Plans.View }
        });
        var roleId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions))!.Data!.Id;

        // GET /api/platform/roles/{id}/permissions
        var rolePerms = await adminClient.GetFromJsonAsync<ApiResponse<List<string>>>(
            $"/api/platform/roles/{roleId}/permissions",
            JsonOptions);
        Assert.Equal(2, rolePerms!.Data!.Count);
        Assert.Contains(Permissions.Roles.View, rolePerms.Data);

        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.GetAsync($"/api/platform/roles/{Guid.NewGuid()}/permissions")).StatusCode);

        // GET /api/platform/permissions/grouped
        var groupedResp = await adminClient.GetFromJsonAsync<ApiResponse<List<PermissionGroupDto>>>(
            "/api/platform/permissions/grouped",
            JsonOptions);
        Assert.NotNull(groupedResp?.Data);
        Assert.NotEmpty(groupedResp!.Data!);
        Assert.Contains(groupedResp.Data, g => g.Group == Permissions.Roles.Group && g.Permissions.Count > 0);
    }
}
