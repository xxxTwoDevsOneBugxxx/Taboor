using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class RoleManagementTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    [Fact]
    public async Task CreateUpdateDeactivateActivateDelete_CustomRoleLifecycle_Succeeds()
    {
        using var factory = new TaboorApiFactory();
        using var client = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        // 1. Create custom role
        var createResp = await client.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "Support Reviewer",
            description = "Reviews tenant issues",
            permissions = new[] { Permissions.Tenants.View, Permissions.Plans.View }
        });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);

        var createdPayload = await createResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions);
        var role = createdPayload!.Data!;
        Assert.Equal("Support Reviewer", role.Name);
        Assert.True(role.IsActive);
        Assert.False(role.IsSystemRole);
        Assert.Equal(2, role.Permissions.Count);

        // 2. Reject duplicate role name
        var dupResp = await client.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "support reviewer",
            description = "Duplicate"
        });
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

        // 3. Update custom role
        var updateResp = await client.PutAsJsonAsync($"/api/platform/roles/{role.Id}", new
        {
            name = "Support Lead",
            description = "Updated description"
        });
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updatedPayload = await updateResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions);
        Assert.Equal("Support Lead", updatedPayload!.Data!.Name);

        // 4. Reject deletion while active
        var deleteActiveResp = await client.DeleteAsync($"/api/platform/roles/{role.Id}");
        Assert.Equal(HttpStatusCode.Conflict, deleteActiveResp.StatusCode);

        // 5. Deactivate custom role & verify permissions preserved
        var deactivateResp = await client.PatchAsync($"/api/platform/roles/{role.Id}/deactivate", null);
        Assert.Equal(HttpStatusCode.OK, deactivateResp.StatusCode);

        var detailAfterDeactivate = await (await client.GetAsync($"/api/platform/roles/{role.Id}"))
            .Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions);
        Assert.False(detailAfterDeactivate!.Data!.IsActive);
        Assert.Equal(2, detailAfterDeactivate.Data.Permissions.Count);

        // 6. Reactivate & verify permissions still intact
        var activateResp = await client.PatchAsync($"/api/platform/roles/{role.Id}/activate", null);
        Assert.Equal(HttpStatusCode.OK, activateResp.StatusCode);

        // 7. Deactivate again and permanently delete
        await client.PatchAsync($"/api/platform/roles/{role.Id}/deactivate", null);
        var deleteResp = await client.DeleteAsync($"/api/platform/roles/{role.Id}");
        Assert.Equal(HttpStatusCode.OK, deleteResp.StatusCode);

        // 8. Verify role and its claims are gone
        var getDeletedResp = await client.GetAsync($"/api/platform/roles/{role.Id}");
        Assert.Equal(HttpStatusCode.NotFound, getDeletedResp.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.RoleClaims.AnyAsync(rc => rc.RoleId == role.Id));
    }

    [Fact]
    public async Task SystemRoles_CannotBeModifiedDeactivatedDeletedOrPermissionEdited()
    {
        using var factory = new TaboorApiFactory();
        using var client = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        var listResp = await client.GetFromJsonAsync<ApiResponse<List<RoleListItemDto>>>("/api/platform/roles?isSystemRole=true", JsonOptions);
        var systemRoles = listResp!.Data!;
        Assert.Contains(systemRoles, r => r.Name == SD.PlatformAdmin && r.IsSystemRole);
        Assert.Contains(systemRoles, r => r.Name == SD.Business && r.IsSystemRole);
        Assert.Contains(systemRoles, r => r.Name == SD.Customer && r.IsSystemRole);

        var platformAdminRole = systemRoles.First(r => r.Name == SD.PlatformAdmin);

        var editResp = await client.PutAsJsonAsync($"/api/platform/roles/{platformAdminRole.Id}", new { name = "RenamedAdmin" });
        Assert.Equal(HttpStatusCode.Forbidden, editResp.StatusCode);

        var deactivateResp = await client.PatchAsync($"/api/platform/roles/{platformAdminRole.Id}/deactivate", null);
        Assert.Equal(HttpStatusCode.Forbidden, deactivateResp.StatusCode);

        var deleteResp = await client.DeleteAsync($"/api/platform/roles/{platformAdminRole.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, deleteResp.StatusCode);

        var permsResp = await client.PutAsJsonAsync($"/api/platform/roles/{platformAdminRole.Id}/permissions", new
        {
            permissions = new[] { Permissions.Roles.View }
        });
        Assert.Equal(HttpStatusCode.Forbidden, permsResp.StatusCode);
    }

    [Fact]
    public async Task DeleteRole_RejectsWhenUsersAreAssigned()
    {
        using var factory = new TaboorApiFactory();
        using var client = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        var createResp = await client.PostAsJsonAsync("/api/platform/roles", new { name = "AssignedRole" });
        var roleId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions))!.Data!.Id;

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = "assigned@taboor.test",
                Email = "assigned@taboor.test",
                FullName = "Assigned User",
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };
            await userManager.CreateAsync(user, "Pass@123");
            await userManager.AddToRoleAsync(user, "AssignedRole");
        }

        await client.PatchAsync($"/api/platform/roles/{roleId}/deactivate", null);

        var deleteResp = await client.DeleteAsync($"/api/platform/roles/{roleId}");
        Assert.Equal(HttpStatusCode.Conflict, deleteResp.StatusCode);
        var err = await deleteResp.Content.ReadFromJsonAsync<ApiResponse<object>>(JsonOptions);
        Assert.Equal(RoleErrorCodes.RoleDeleteHasAssignedUsers, err!.ErrorCode);
    }

    [Fact]
    public async Task UpdateRolePermissions_ValidatesRejectsInvalidAndPreservesUnrelatedClaims()
    {
        using var factory = new TaboorApiFactory();
        using var client = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        var createResp = await client.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "Catalog Editor",
            permissions = new[] { Permissions.Plans.View }
        });
        var roleId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions))!.Data!.Id;

        // Add unrelated custom claim directly on the role
        using (var scope = factory.Services.CreateScope())
        {
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var role = await roleManager.FindByIdAsync(roleId);
            await roleManager.AddClaimAsync(role!, new Claim("department", "operations"));
        }

        // Reject unknown permission
        var unknownResp = await client.PutAsJsonAsync($"/api/platform/roles/{roleId}/permissions", new
        {
            permissions = new[] { "Platform.Unknown.Action" }
        });
        Assert.Equal(HttpStatusCode.BadRequest, unknownResp.StatusCode);

        // Reject tenant permission
        var tenantPermResp = await client.PutAsJsonAsync($"/api/platform/roles/{roleId}/permissions", new
        {
            permissions = new[] { "Tenant.Branches.View" }
        });
        Assert.Equal(HttpStatusCode.BadRequest, tenantPermResp.StatusCode);

        // Reject duplicate permissions
        var dupPermResp = await client.PutAsJsonAsync($"/api/platform/roles/{roleId}/permissions", new
        {
            permissions = new[] { Permissions.Plans.View, Permissions.Plans.View }
        });
        Assert.Equal(HttpStatusCode.BadRequest, dupPermResp.StatusCode);

        // Atomically replace permissions
        var replaceResp = await client.PutAsJsonAsync($"/api/platform/roles/{roleId}/permissions", new
        {
            permissions = new[] { Permissions.Plans.Edit, Permissions.Tenants.View }
        });
        Assert.Equal(HttpStatusCode.OK, replaceResp.StatusCode);
        var updatedPerms = (await replaceResp.Content.ReadFromJsonAsync<ApiResponse<List<string>>>(JsonOptions))!.Data!;
        Assert.Equal(2, updatedPerms.Count);
        Assert.Contains(Permissions.Plans.Edit, updatedPerms);
        Assert.Contains(Permissions.Tenants.View, updatedPerms);
        Assert.DoesNotContain(Permissions.Plans.View, updatedPerms);

        // Verify unrelated claim preserved
        using (var scope = factory.Services.CreateScope())
        {
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var role = await roleManager.FindByIdAsync(roleId);
            var claims = await roleManager.GetClaimsAsync(role!);
            Assert.Contains(claims, c => c.Type == "department" && c.Value == "operations");
        }
    }

    [Fact]
    public async Task PrivilegeEscalation_NonAdminCannotGrantPermissionsTheyDoNotPossess()
    {
        using var factory = new TaboorApiFactory();
        using var adminClient = await factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        // Create a delegated role manager who has Roles.View, Roles.Create, Roles.ManagePermissions, but NOT Plans.Delete
        await adminClient.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "Delegated Role Manager",
            permissions = new[]
            {
                Permissions.Roles.View,
                Permissions.Roles.Create,
                Permissions.Roles.ManagePermissions
            }
        });

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = "delegated@taboor.test",
                Email = "delegated@taboor.test",
                FullName = "Delegated Manager",
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };
            await userManager.CreateAsync(user, "Pass@123");
            await userManager.AddToRoleAsync(user, "Delegated Role Manager");
        }

        using var delegatedClient = await factory.CreateAuthenticatedClientAsync("delegated@taboor.test");

        var escalateResp = await delegatedClient.PostAsJsonAsync("/api/platform/roles", new
        {
            name = "Escalated Role",
            permissions = new[] { Permissions.Plans.Delete }
        });
        Assert.Equal(HttpStatusCode.Forbidden, escalateResp.StatusCode);
    }
}
