using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Application.Features.Users.Requests;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class UsersManagementIntegrationTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly WebApplicationFactory<Program> _factory;
    private readonly CapturingEmailService _emailCapture = new();

    public UsersManagementIntegrationTests(TaboorApiFactory baseFactory)
    {
        _factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(_emailCapture);
            });
        });
    }

    [Fact]
    public async Task Unauthenticated_And_Unauthorized_Requests_Are_Rejected()
    {
        using var anonClient = _factory.CreateClient();
        var unauth = await anonClient.GetAsync("/api/platform/users");
        Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

        var viewerEmail = $"no-perm-{Guid.NewGuid():N}@taboor.com";
        await SeedUserAsync(viewerEmail, "No Perm User", "Pass123!");
        using var client = await CreateAuthenticatedClientAsync(viewerEmail);
        var forbidden = await client.GetAsync("/api/platform/users");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Create_Invite_Validate_Accept_And_Login_Lifecycle_Works()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");

        var email = $"invited-{Guid.NewGuid():N}@taboor.com";
        var createResp = await admin.PostAsJsonAsync("/api/platform/users", new CreatePlatformUserRequest(
            FullName: "Invited Staff",
            Email: email,
            PhoneNumber: "+201001112233",
            NationalId: null,
            PreferredLanguage: "en",
            RoleIds: null));

        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var createJson = await createResp.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var userId = createJson.GetProperty("data").GetProperty("user").GetProperty("id").GetString()!;
        Assert.True(createJson.GetProperty("data").GetProperty("emailDelivered").GetBoolean());

        var rawToken = _emailCapture.ExtractLastTokenFor(email, "token=");
        Assert.False(string.IsNullOrWhiteSpace(rawToken));

        // Duplicate email rejected
        var dupResp = await admin.PostAsJsonAsync("/api/platform/users", new CreatePlatformUserRequest(
            FullName: "Dup User",
            Email: email,
            PhoneNumber: null,
            NationalId: null,
            PreferredLanguage: "en",
            RoleIds: null));
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

        // Validate invitation publicly
        using var anon = _factory.CreateClient();
        var valResp = await anon.GetAsync($"/api/invitations/validate?token={Uri.EscapeDataString(rawToken)}");
        Assert.Equal(HttpStatusCode.OK, valResp.StatusCode);
        var valJson = await valResp.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.True(valJson.GetProperty("data").GetProperty("isValid").GetBoolean());

        // Accept invitation
        var acceptResp = await anon.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(
            Token: rawToken,
            NewPassword: "StrongPassword1!"));
        Assert.Equal(HttpStatusCode.OK, acceptResp.StatusCode);

        // Reusing same token fails
        var reuseResp = await anon.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(
            Token: rawToken,
            NewPassword: "StrongPassword2!"));
        Assert.Equal(HttpStatusCode.Conflict, reuseResp.StatusCode);

        // Validate now reports invalid
        var valAfter = await anon.GetFromJsonAsync<JsonElement>($"/api/invitations/validate?token={Uri.EscapeDataString(rawToken)}", JsonOptions);
        Assert.False(valAfter.GetProperty("data").GetProperty("isValid").GetBoolean());

        // Detail shows activated + emailConfirmed + hasPassword
        var detail = await admin.GetFromJsonAsync<JsonElement>($"/api/platform/users/{userId}", JsonOptions);
        var data = detail.GetProperty("data");
        Assert.True(data.GetProperty("isActivated").GetBoolean());
        Assert.True(data.GetProperty("emailConfirmed").GetBoolean());
        Assert.True(data.GetProperty("hasPassword").GetBoolean());
    }

    [Fact]
    public async Task Resend_And_Cancel_Invitation_Invalidate_Previous_Tokens()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");
        var email = $"resend-{Guid.NewGuid():N}@taboor.com";

        var createResp = await admin.PostAsJsonAsync("/api/platform/users", new CreatePlatformUserRequest(
            FullName: "Resend Target",
            Email: email,
            PhoneNumber: null,
            NationalId: null,
            PreferredLanguage: "en",
            RoleIds: null));
        createResp.EnsureSuccessStatusCode();
        var userId = (await createResp.Content.ReadFromJsonAsync<JsonElement>(JsonOptions))
            .GetProperty("data").GetProperty("user").GetProperty("id").GetString()!;

        var firstToken = _emailCapture.ExtractLastTokenFor(email, "token=");

        var resendResp = await admin.PostAsync($"/api/platform/users/{userId}/invitation/resend", null);
        Assert.Equal(HttpStatusCode.OK, resendResp.StatusCode);
        var secondToken = _emailCapture.ExtractLastTokenFor(email, "token=");
        Assert.NotEqual(firstToken, secondToken);

        using var anon = _factory.CreateClient();
        var firstVal = await anon.GetFromJsonAsync<JsonElement>($"/api/invitations/validate?token={Uri.EscapeDataString(firstToken)}", JsonOptions);
        Assert.False(firstVal.GetProperty("data").GetProperty("isValid").GetBoolean());

        var secondVal = await anon.GetFromJsonAsync<JsonElement>($"/api/invitations/validate?token={Uri.EscapeDataString(secondToken)}", JsonOptions);
        Assert.True(secondVal.GetProperty("data").GetProperty("isValid").GetBoolean());

        var cancelResp = await admin.PostAsync($"/api/platform/users/{userId}/invitation/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);

        var afterCancelVal = await anon.GetFromJsonAsync<JsonElement>($"/api/invitations/validate?token={Uri.EscapeDataString(secondToken)}", JsonOptions);
        Assert.False(afterCancelVal.GetProperty("data").GetProperty("isValid").GetBoolean());
    }

    [Fact]
    public async Task Email_Change_Verification_Flow_Updates_Email_And_Blocks_Token_Reuse()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");
        var oldEmail = $"emailold-{Guid.NewGuid():N}@taboor.com";
        var newEmail = $"emailnew-{Guid.NewGuid():N}@taboor.com";
        var userId = await SeedUserAsync(oldEmail, "Email Change User", "Pass123!");

        var reqResp = await admin.PostAsJsonAsync(
            $"/api/platform/users/{userId}/email-change",
            new RequestUserEmailChangeRequest(newEmail));
        Assert.Equal(HttpStatusCode.OK, reqResp.StatusCode);

        var verifyToken = _emailCapture.ExtractLastTokenFor(newEmail, "token=");
        Assert.False(string.IsNullOrWhiteSpace(verifyToken));

        using var anon = _factory.CreateClient();
        var verifyResp = await anon.PostAsJsonAsync(
            "/api/invitations/verify-email-change",
            new VerifyEmailChangeRequest(verifyToken));
        Assert.Equal(HttpStatusCode.OK, verifyResp.StatusCode);

        var detail = await admin.GetFromJsonAsync<JsonElement>($"/api/platform/users/{userId}", JsonOptions);
        Assert.Equal(newEmail, detail.GetProperty("data").GetProperty("email").GetString());

        // Reusing token fails
        var reuseResp = await anon.PostAsJsonAsync(
            "/api/invitations/verify-email-change",
            new VerifyEmailChangeRequest(verifyToken));
        Assert.Equal(HttpStatusCode.BadRequest, reuseResp.StatusCode);
    }

    [Fact]
    public async Task Block_Revokes_Active_Session_Jwt_Immediately_And_Unblock_Restores()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");
        var targetEmail = $"sessionuser-{Guid.NewGuid():N}@taboor.com";
        var userId = await SeedUserAsync(targetEmail, "Session Target", "Pass123!", ["PlatformAdmin"]);

        // Create a real session + JWT with sid claim
        Guid sessionId;
        string sessionJwt;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
            var user = await userManager.FindByIdAsync(userId);
            Assert.NotNull(user);

            sessionId = Guid.NewGuid();
            db.RefreshTokens.Add(RefreshToken.CreateSession(
                user.Id, $"rt-{Guid.NewGuid():N}", DateTime.UtcNow.AddDays(7), sessionId,
                "Web", "Chrome on Windows", "Windows", "Chrome", "127.0.0.1"));
            await db.SaveChangesAsync();

            sessionJwt = await tokenService.GenerateAccessToken(user, sessionId);
        }

        using var targetClient = _factory.CreateClient();
        targetClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionJwt);

        // Works before block
        var beforeBlock = await targetClient.GetAsync("/api/platform/users");
        Assert.Equal(HttpStatusCode.OK, beforeBlock.StatusCode);

        // Block target user
        var blockResp = await admin.PostAsJsonAsync(
            $"/api/platform/users/{userId}/block",
            new BlockUserRequest("Suspended for test", DateTime.UtcNow.AddHours(4)));
        Assert.Equal(HttpStatusCode.OK, blockResp.StatusCode);

        // Immediately rejected on next request via OnTokenValidated + ISessionValidationService
        var afterBlock = await targetClient.GetAsync("/api/platform/users");
        Assert.Equal(HttpStatusCode.Unauthorized, afterBlock.StatusCode);

        // Unblock restores
        var unblockResp = await admin.PostAsync($"/api/platform/users/{userId}/unblock", null);
        Assert.Equal(HttpStatusCode.OK, unblockResp.StatusCode);
    }

    [Fact]
    public async Task SoftDelete_Restore_And_Controlled_PermanentDelete_Work()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");
        var email = $"lifecycle-{Guid.NewGuid():N}@taboor.com";
        var userId = await SeedUserAsync(email, "Lifecycle User", "Pass123!");

        // Cannot permanently delete while active
        var permActive = await admin.PostAsJsonAsync(
            $"/api/platform/users/{userId}/permanent-delete",
            new PermanentDeleteUserRequest(email));
        Assert.Equal(HttpStatusCode.Conflict, permActive.StatusCode);

        // Soft delete
        var softDel = await admin.DeleteAsync($"/api/platform/users/{userId}");
        Assert.Equal(HttpStatusCode.OK, softDel.StatusCode);

        // Appears in deleted list
        var deletedList = await admin.GetFromJsonAsync<JsonElement>("/api/platform/users/deleted?search=" + Uri.EscapeDataString(email), JsonOptions);
        Assert.Equal(1, deletedList.GetProperty("data").GetArrayLength());

        // Restore
        var restoreResp = await admin.PostAsync($"/api/platform/users/{userId}/restore", null);
        Assert.Equal(HttpStatusCode.OK, restoreResp.StatusCode);

        // Soft delete again and test wrong confirmEmail
        await admin.DeleteAsync($"/api/platform/users/{userId}");
        var wrongConfirm = await admin.PostAsJsonAsync(
            $"/api/platform/users/{userId}/permanent-delete",
            new PermanentDeleteUserRequest("wrong@taboor.com"));
        Assert.Equal(HttpStatusCode.BadRequest, wrongConfirm.StatusCode);

        // Matching confirmEmail succeeds
        var rightConfirm = await admin.PostAsJsonAsync(
            $"/api/platform/users/{userId}/permanent-delete",
            new PermanentDeleteUserRequest(email));
        Assert.Equal(HttpStatusCode.OK, rightConfirm.StatusCode);

        var afterPerm = await admin.GetAsync($"/api/platform/users/{userId}");
        Assert.Equal(HttpStatusCode.NotFound, afterPerm.StatusCode);
    }

    [Fact]
    public async Task Memberships_Activity_And_SelfProtection_Are_Enforced()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");

        // Admin cannot block or soft-delete themselves
        string adminId;
        Guid tenantId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            adminId = (await userManager.FindByEmailAsync("admin@taboor.com"))!.Id;

            var tenant = Tenant.Create("Test Clinic", $"test-clinic-{Guid.NewGuid():N}", "clinic@taboor.com", "+201001234567");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        var selfBlock = await admin.PostAsJsonAsync(
            $"/api/platform/users/{adminId}/block",
            new BlockUserRequest("Self block", null));
        Assert.Equal(HttpStatusCode.Forbidden, selfBlock.StatusCode);

        var selfDelete = await admin.DeleteAsync($"/api/platform/users/{adminId}");
        Assert.Equal(HttpStatusCode.Forbidden, selfDelete.StatusCode);

        // Target user membership CRUD + activity log
        var userEmail = $"member-{Guid.NewGuid():N}@taboor.com";
        var userId = await SeedUserAsync(userEmail, "Member User", "Pass123!");

        var addMem = await admin.PostAsJsonAsync(
            $"/api/platform/users/{userId}/memberships",
            new AddUserMembershipRequest(tenantId, TenantRole.Staff, "Receptionist"));
        Assert.Equal(HttpStatusCode.OK, addMem.StatusCode);
        var membershipId = (await addMem.Content.ReadFromJsonAsync<JsonElement>(JsonOptions))
            .GetProperty("data").GetProperty("membershipId").GetGuid();

        // Update membership
        var updMem = await admin.PutAsJsonAsync(
            $"/api/platform/users/{userId}/memberships/{membershipId}",
            new UpdateUserMembershipRequest(TenantRole.Admin, "Branch Manager"));
        Assert.Equal(HttpStatusCode.OK, updMem.StatusCode);

        // Activity log includes membership events
        var activity = await admin.GetFromJsonAsync<JsonElement>($"/api/platform/users/{userId}/activity", JsonOptions);
        Assert.True(activity.GetProperty("data").GetArrayLength() >= 2);

        // Remove membership
        var delMem = await admin.DeleteAsync($"/api/platform/users/{userId}/memberships/{membershipId}");
        Assert.Equal(HttpStatusCode.OK, delMem.StatusCode);
    }

    [Fact]
    public async Task Summary_Endpoint_Enforces_Auth_And_Computes_Accurate_Lifecycle_Counts()
    {
        using var anon = _factory.CreateClient();
        var unauth = await anon.GetAsync("/api/platform/users/summary");
        Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

        var noPermEmail = $"noperm-sum-{Guid.NewGuid():N}@taboor.com";
        await SeedUserAsync(noPermEmail, "No Perm Summary", "Pass123!");
        using var noPermClient = await CreateAuthenticatedClientAsync(noPermEmail);
        var forbidden = await noPermClient.GetAsync("/api/platform/users/summary");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");
        var baseline = await admin.GetFromJsonAsync<JsonElement>("/api/platform/users/summary", JsonOptions);
        var baseTotal = baseline.GetProperty("data").GetProperty("totalUsers").GetInt32();
        var baseActive = baseline.GetProperty("data").GetProperty("activeUsers").GetInt32();
        var basePending = baseline.GetProperty("data").GetProperty("pendingInvitations").GetInt32();
        var baseBlocked = baseline.GetProperty("data").GetProperty("blockedUsers").GetInt32();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            // 1. Active user
            var activeUser = new ApplicationUser { FullName = "Sum Active", Email = $"sum-a-{Guid.NewGuid():N}@taboor.com", UserName = $"sum-a-{Guid.NewGuid():N}@taboor.com", IsActivated = true, EmailConfirmed = true };
            await userManager.CreateAsync(activeUser, "Pass123!");

            // 2. Pending valid invitation
            var pendingUser = new ApplicationUser { FullName = "Sum Pending", Email = $"sum-p-{Guid.NewGuid():N}@taboor.com", UserName = $"sum-p-{Guid.NewGuid():N}@taboor.com", IsActivated = false };
            await userManager.CreateAsync(pendingUser, "Pass123!");
            db.UserInvitations.Add(UserInvitation.Create(pendingUser.Id, pendingUser.Email!, $"h1-{Guid.NewGuid():N}", DateTime.UtcNow.AddHours(24), null));

            // 3. Expired invitation (counted in TotalUsers, NOT in PendingInvitations)
            var expiredUser = new ApplicationUser { FullName = "Sum Expired", Email = $"sum-e-{Guid.NewGuid():N}@taboor.com", UserName = $"sum-e-{Guid.NewGuid():N}@taboor.com", IsActivated = false };
            await userManager.CreateAsync(expiredUser, "Pass123!");
            db.UserInvitations.Add(UserInvitation.Create(expiredUser.Id, expiredUser.Email!, $"h2-{Guid.NewGuid():N}", DateTime.UtcNow.AddHours(-2), null));

            // 4. Cancelled invitation (counted in TotalUsers, NOT in PendingInvitations)
            var cancelledUser = new ApplicationUser { FullName = "Sum Cancelled", Email = $"sum-c-{Guid.NewGuid():N}@taboor.com", UserName = $"sum-c-{Guid.NewGuid():N}@taboor.com", IsActivated = false };
            await userManager.CreateAsync(cancelledUser, "Pass123!");
            var cancelledInv = UserInvitation.Create(cancelledUser.Id, cancelledUser.Email!, $"h3-{Guid.NewGuid():N}", DateTime.UtcNow.AddHours(24), null);
            cancelledInv.Cancel(null);
            db.UserInvitations.Add(cancelledInv);

            // 5. Temporary active block
            var tempBlocked = new ApplicationUser { FullName = "Sum TempBlock", Email = $"sum-tb-{Guid.NewGuid():N}@taboor.com", UserName = $"sum-tb-{Guid.NewGuid():N}@taboor.com", IsActivated = true };
            tempBlocked.ApplyBlock(DateTime.UtcNow.AddHours(4), "Temp block", null);
            await userManager.CreateAsync(tempBlocked, "Pass123!");

            // 6. Indefinite block
            var indBlocked = new ApplicationUser { FullName = "Sum IndBlock", Email = $"sum-ib-{Guid.NewGuid():N}@taboor.com", UserName = $"sum-ib-{Guid.NewGuid():N}@taboor.com", IsActivated = true };
            indBlocked.ApplyBlock(null, "Indefinite block", null);
            await userManager.CreateAsync(indBlocked, "Pass123!");

            // 7. Expired temporary block (counts as Active, NOT Blocked)
            var expBlocked = new ApplicationUser { FullName = "Sum ExpBlock", Email = $"sum-eb-{Guid.NewGuid():N}@taboor.com", UserName = $"sum-eb-{Guid.NewGuid():N}@taboor.com", IsActivated = true };
            expBlocked.ApplyBlock(DateTime.UtcNow.AddMinutes(-10), "Expired block", null);
            await userManager.CreateAsync(expBlocked, "Pass123!");

            // 8. Soft-deleted user (excluded from all 4 counts)
            var softDeleted = new ApplicationUser { FullName = "Sum Deleted", Email = $"sum-d-{Guid.NewGuid():N}@taboor.com", UserName = $"sum-d-{Guid.NewGuid():N}@taboor.com", IsActivated = true };
            softDeleted.MarkSoftDeleted("admin");
            await userManager.CreateAsync(softDeleted, "Pass123!");

            await db.SaveChangesAsync();
        }

        var after = await admin.GetFromJsonAsync<JsonElement>("/api/platform/users/summary", JsonOptions);
        var data = after.GetProperty("data");
        Assert.Equal(baseTotal + 7, data.GetProperty("totalUsers").GetInt32());
        Assert.Equal(baseActive + 2, data.GetProperty("activeUsers").GetInt32());
        Assert.Equal(basePending + 1, data.GetProperty("pendingInvitations").GetInt32());
        Assert.Equal(baseBlocked + 2, data.GetProperty("blockedUsers").GetInt32());
    }

    [Fact]
    public async Task UpdatePlatformUser_And_UpdateUserRoles_Enforce_Uniqueness_Permissions_And_Audit()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");

        // Seed a custom role and two users
        var customRoleResp = await admin.PostAsJsonAsync("/api/platform/roles", new
        {
            name = $"UserTester_{Guid.NewGuid():N}",
            permissions = new[] { Permissions.Users.View, Permissions.Users.Edit }
        });
        customRoleResp.EnsureSuccessStatusCode();
        var customRoleId = (await customRoleResp.Content.ReadFromJsonAsync<JsonElement>(JsonOptions))
            .GetProperty("data").GetProperty("id").GetString()!;

        var u1Email = $"upd1-{Guid.NewGuid():N}@taboor.com";
        var u2Email = $"upd2-{Guid.NewGuid():N}@taboor.com";
        var u1Id = await SeedUserAsync(u1Email, "Update One", "Pass123!");
        var u2Id = await SeedUserAsync(u2Email, "Update Two", "Pass123!");

        // Update profile + phone + nationalId + language + roles
        var updResp = await admin.PutAsJsonAsync(
            $"/api/platform/users/{u1Id}",
            new UpdatePlatformUserRequest("Update One Edited", "+201009998877", "29901011234567", "ar", [customRoleId]));
        Assert.Equal(HttpStatusCode.OK, updResp.StatusCode);
        var updJson = await updResp.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.Equal("Update One Edited", updJson.GetProperty("data").GetProperty("fullName").GetString());
        Assert.Equal("ar", updJson.GetProperty("data").GetProperty("preferredLanguage").GetString());

        // Duplicate phone rejected on u2
        var dupPhone = await admin.PutAsJsonAsync(
            $"/api/platform/users/{u2Id}",
            new UpdatePlatformUserRequest("Update Two", "+201009998877", null, "en", null));
        Assert.Equal(HttpStatusCode.Conflict, dupPhone.StatusCode);

        // Duplicate nationalId rejected on u2
        var dupNid = await admin.PutAsJsonAsync(
            $"/api/platform/users/{u2Id}",
            new UpdatePlatformUserRequest("Update Two", null, "29901011234567", "en", null));
        Assert.Equal(HttpStatusCode.Conflict, dupNid.StatusCode);

        // UpdateUserRoles endpoint
        var rolesResp = await admin.PutAsJsonAsync(
            $"/api/platform/users/{u2Id}/roles",
            new UpdateUserRolesRequest([customRoleId]));
        Assert.Equal(HttpStatusCode.OK, rolesResp.StatusCode);
        var rolesArr = (await rolesResp.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data");
        Assert.Equal(1, rolesArr.GetArrayLength());

        // Remove roles
        var clearRoles = await admin.PutAsJsonAsync(
            $"/api/platform/users/{u2Id}/roles",
            new UpdateUserRolesRequest([]));
        Assert.Equal(HttpStatusCode.OK, clearRoles.StatusCode);

        // Non-existent user -> 404
        var notFound = await admin.PutAsJsonAsync(
            $"/api/platform/users/{Guid.NewGuid()}",
            new UpdatePlatformUserRequest("Missing", null, null, "en", null));
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);

        // User with only Platform.Users.Edit (no ManageRoles) cannot change roles via UpdatePlatformUser
        var limitedEmail = $"editonly-{Guid.NewGuid():N}@taboor.com";
        var limitedId = await SeedUserAsync(limitedEmail, "Edit Only", "Pass123!");
        await admin.PutAsJsonAsync($"/api/platform/users/{limitedId}/roles", new UpdateUserRolesRequest([customRoleId]));
        using var limitedClient = await CreateAuthenticatedClientAsync(limitedEmail);
        var escalResp = await limitedClient.PutAsJsonAsync(
            $"/api/platform/users/{u2Id}",
            new UpdatePlatformUserRequest("Update Two", null, null, "en", [customRoleId]));
        Assert.Equal(HttpStatusCode.Forbidden, escalResp.StatusCode);
    }

    [Fact]
    public async Task Sessions_List_RevokeOne_RevokeAll_AdminResetPassword_And_TenantsLookup_Work()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");

        var targetEmail = $"sessops-{Guid.NewGuid():N}@taboor.com";
        var userId = await SeedUserAsync(targetEmail, "Sessions Ops", "Pass123!", ["PlatformAdmin"]);

        Guid s1 = Guid.NewGuid();
        Guid s2 = Guid.NewGuid();
        string jwt1;
        string jwt2;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
            var user = await userManager.FindByIdAsync(userId);
            Assert.NotNull(user);

            db.RefreshTokens.Add(RefreshToken.CreateSession(userId, $"rt1-{Guid.NewGuid():N}", DateTime.UtcNow.AddDays(7), s1, "Web", "Edge", "Windows", "Edge", "10.0.0.1"));
            db.RefreshTokens.Add(RefreshToken.CreateSession(userId, $"rt2-{Guid.NewGuid():N}", DateTime.UtcNow.AddDays(7), s2, "Mobile", "iPhone 15", "iOS", "App", "10.0.0.2"));
            db.Tenants.Add(Tenant.Create("Lookup Dental", $"lookup-dental-{Guid.NewGuid():N}", "d@taboor.com", "+201001234567"));
            await db.SaveChangesAsync();

            jwt1 = await tokenService.GenerateAccessToken(user, s1);
            jwt2 = await tokenService.GenerateAccessToken(user, s2);
        }

        // Tenants lookup
        var lookupResp = await admin.GetFromJsonAsync<JsonElement>("/api/platform/users/tenants-lookup?search=Lookup", JsonOptions);
        Assert.True(lookupResp.GetProperty("data").GetArrayLength() >= 1);

        // Get sessions lists both
        var sessionsResp = await admin.GetFromJsonAsync<JsonElement>($"/api/platform/users/{userId}/sessions", JsonOptions);
        Assert.Equal(2, sessionsResp.GetProperty("data").GetArrayLength());

        // Revoke individual session s1 -> jwt1 rejected, jwt2 still valid
        var revOne = await admin.DeleteAsync($"/api/platform/users/{userId}/sessions/{s1}");
        Assert.Equal(HttpStatusCode.OK, revOne.StatusCode);

        using var client1 = _factory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt1);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client1.GetAsync("/api/platform/users")).StatusCode);

        using var client2 = _factory.CreateClient();
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt2);
        Assert.Equal(HttpStatusCode.OK, (await client2.GetAsync("/api/platform/users")).StatusCode);

        // Revoke non-existent session -> 404
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/platform/users/{userId}/sessions/{Guid.NewGuid()}")).StatusCode);

        // AdminResetPassword sends email (to active user) & rejects unactivated/deleted
        var resetResp = await admin.PostAsync($"/api/platform/users/{userId}/reset-password", null);
        Assert.Equal(HttpStatusCode.OK, resetResp.StatusCode);
        Assert.Contains(_emailCapture.SentEmails, e => e.To == targetEmail);

        // Revoke all sessions -> jwt2 also rejected
        var revAll = await admin.DeleteAsync($"/api/platform/users/{userId}/sessions");
        Assert.Equal(HttpStatusCode.OK, revAll.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client2.GetAsync("/api/platform/users")).StatusCode);
    }

    [Fact]
    public async Task GetPlatformUsers_Supports_All_Filters_And_Sort_Options()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");

        foreach (var sortBy in new[] { "fullName", "email", "lastLoginAt", "createdAt" })
        {
            var resp = await admin.GetAsync($"/api/platform/users?pageNumber=1&pageSize=5&sortBy={sortBy}&sortDescending=false&emailConfirmed=true&status=Active");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }

        foreach (var status in new[] { "Invited", "InvitationExpired", "InvitationCancelled", "Blocked" })
        {
            var resp = await admin.GetAsync($"/api/platform/users?status={status}");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }

        var delSort = await admin.GetAsync("/api/platform/users/deleted?sortBy=deletedAt&sortDescending=true");
        Assert.Equal(HttpStatusCode.OK, delSort.StatusCode);
    }

    [Fact]
    public async Task Error_Paths_And_Edge_Branches_Return_Clean_Status_Codes()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");

        // 404s for non-existent user across endpoints
        var missingId = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/platform/users/{missingId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/platform/users/{missingId}/sessions")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/platform/users/{missingId}/activity")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/platform/users/{missingId}/permanent-delete-eligibility")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/platform/users/{missingId}/invitation/resend", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/platform/users/{missingId}/invitation/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/platform/users/{missingId}/unblock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/platform/users/{missingId}/reset-password", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/platform/users/{missingId}/restore", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/platform/users/{missingId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/platform/users/{missingId}/sessions")).StatusCode);

        // Unblock a non-blocked user -> 409 Conflict
        var activeEmail = $"edge-active-{Guid.NewGuid():N}@taboor.com";
        var activeId = await SeedUserAsync(activeEmail, "Edge Active", "Pass123!");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/platform/users/{activeId}/unblock", null)).StatusCode);

        // Restore a non-deleted user -> 409 Conflict
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/platform/users/{activeId}/restore", null)).StatusCode);

        // Resend / cancel invitation on already-active user -> 409 Conflict
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/platform/users/{activeId}/invitation/resend", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/platform/users/{activeId}/invitation/cancel", null)).StatusCode);

        // Unknown role ID rejected on UpdateUserRoles
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/platform/users/{activeId}/roles", new UpdateUserRolesRequest([Guid.NewGuid().ToString()]))).StatusCode);

        // AdminResetPassword rejected on unactivated user -> 409 Conflict
        var invitedEmail = $"edge-inv-{Guid.NewGuid():N}@taboor.com";
        var invCreate = await admin.PostAsJsonAsync("/api/platform/users", new CreatePlatformUserRequest("Edge Invited", invitedEmail, "+201007776655", "29801011234567", "en", null));
        Assert.Equal(HttpStatusCode.Created, invCreate.StatusCode);
        var invitedId = (await invCreate.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data").GetProperty("user").GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/platform/users/{invitedId}/reset-password", null)).StatusCode);

        // Email change on invited user immediately updates email and issues new invitation
        var nextInvEmail = $"edge-inv2-{Guid.NewGuid():N}@taboor.com";
        var invEmailChange = await admin.PostAsJsonAsync($"/api/platform/users/{invitedId}/email-change", new RequestUserEmailChangeRequest(nextInvEmail));
        Assert.Equal(HttpStatusCode.OK, invEmailChange.StatusCode);
    }

    [Fact]
    public async Task MobileAuthContracts_And_SessionSidRevocation_WorkCorrectly()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");
        using var anon = _factory.CreateClient();

        var email = $"mobile-auth-{Guid.NewGuid():N}@taboor.com";
        var password = "StrongPassword1!";
        var userId = await SeedUserAsync(email, "Mobile Auth User", password, ["PlatformAdmin"]);

        // 1. Login returns JWT containing sid claim + refreshToken
        var loginRes = await anon.PostAsJsonAsync("/api/auth/Login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var loginData = (await loginRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data");
        var accessToken = loginData.GetProperty("token").GetString()!;
        var refreshToken = loginData.GetProperty("refreshToken").GetString()!;

        var jwtHandler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
        var jwt = jwtHandler.ReadJwtToken(accessToken);
        var sidClaim = jwt.Claims.FirstOrDefault(c => c.Type == "sid")?.Value;
        Assert.False(string.IsNullOrWhiteSpace(sidClaim));

        // 2. RefreshToken preserves sid and rotates refresh token
        var refreshRes = await anon.PostAsJsonAsync("/api/auth/refresh", new { refreshToken });
        Assert.Equal(HttpStatusCode.OK, refreshRes.StatusCode);
        var refreshData = (await refreshRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data");
        var newAccessToken = refreshData.GetProperty("accessToken").GetString()!;
        var rotatedJwt = jwtHandler.ReadJwtToken(newAccessToken);
        Assert.Equal(sidClaim, rotatedJwt.Claims.FirstOrDefault(c => c.Type == "sid")?.Value);

        // 3. Verify active JWT works, then test reuse theft detection & session revocation
        using var userClient = _factory.CreateClient();
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", newAccessToken);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/platform/users/summary")).StatusCode);

        // Reuse of old refreshToken triggers theft protection -> 401 and revokes all sessions
        var reuseRes = await anon.PostAsJsonAsync("/api/auth/refresh", new { refreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, reuseRes.StatusCode);

        // Theft detection already revoked the session, and explicit revoke-all also succeeds
        Assert.Equal(HttpStatusCode.Unauthorized, (await userClient.GetAsync("/api/platform/users/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/platform/users/{userId}/sessions")).StatusCode);

        // 4. Mobile social login endpoints reject invalid provider tokens cleanly (401/400)
        var googleRes = await anon.PostAsJsonAsync("/api/auth/GoogleMobile", new { idToken = "invalid-google-token" });
        Assert.True(googleRes.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest);
        var fbRes = await anon.PostAsJsonAsync("/api/auth/FacebookMobile", new { accessToken = "invalid-fb-token" });
        Assert.True(fbRes.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task InactiveRoleRejection_NationalIdMasking_And_ActivityPagination_Work()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");

        // Create and deactivate a custom role
        var roleRes = await admin.PostAsJsonAsync("/api/platform/roles", new { name = $"InactiveRole_{Guid.NewGuid():N}", description = "To deactivate", permissionKeys = new[] { "Platform.Users.View" } });
        Assert.Equal(HttpStatusCode.Created, roleRes.StatusCode);
        var roleId = (await roleRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data").GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync($"/api/platform/roles/{roleId}/deactivate", null)).StatusCode);

        // Assigning inactive role to a user -> 409 Conflict
        var email = $"inactive-role-user-{Guid.NewGuid():N}@taboor.com";
        var userId = await SeedUserAsync(email, "Inactive Role Test", "StrongPass1!");
        var assignInactive = await admin.PutAsJsonAsync($"/api/platform/users/{userId}/roles", new UpdateUserRolesRequest([roleId]));
        Assert.Equal(HttpStatusCode.Conflict, assignInactive.StatusCode);

        // Update user with NationalId and verify masking in detail response
        var uniqueNatId = $"299010{Random.Shared.Next(10000000, 99999999)}";
        var updateRes = await admin.PutAsJsonAsync($"/api/platform/users/{userId}", new UpdatePlatformUserRequest("Updated Mask User", $"+2010{Random.Shared.Next(10000000, 99999999)}", uniqueNatId, "ar", null));
        Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);
        var detail = (await updateRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data");
        Assert.Equal("Updated Mask User", detail.GetProperty("fullName").GetString());
        Assert.Contains("****", detail.GetProperty("maskedNationalId").GetString());

        // Activity log pagination
        var actRes = await admin.GetAsync($"/api/platform/users/{userId}/activity?pageNumber=1&pageSize=5");
        Assert.Equal(HttpStatusCode.OK, actRes.StatusCode);
        var actData = (await actRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data");
        Assert.True(actData.GetArrayLength() >= 1);
    }

    [Fact]
    public async Task BranchCoverage_FiltersLocalizationAndEdgeTransitions_Work()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@taboor.com");
        using var anon = _factory.CreateClient();

        // 1. Create Arabic user with role assignment -> triggers Arabic invitation email branch & role assignment
        var arEmail = $"ar-user-{Guid.NewGuid():N}@taboor.com";
        var arPhone = $"+2010{Random.Shared.Next(10000000, 99999999)}";
        var rolesRes = await admin.GetAsync("/api/platform/roles?pageSize=10");
        var firstRoleId = (await rolesRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions))
            .GetProperty("data")[0].GetProperty("id").GetString()!;

        var createAr = await admin.PostAsJsonAsync("/api/platform/users", new CreatePlatformUserRequest(
            "مستخدم عربي", arEmail, arPhone, null, "ar", [firstRoleId]));
        Assert.Equal(HttpStatusCode.Created, createAr.StatusCode);
        var arUserId = (await createAr.Content.ReadFromJsonAsync<JsonElement>(JsonOptions))
            .GetProperty("data").GetProperty("user").GetProperty("id").GetString()!;

        // Duplicate phone on CreatePlatformUser -> 409 Conflict
        var dupPhone = await admin.PostAsJsonAsync("/api/platform/users", new CreatePlatformUserRequest(
            "Dup Phone", $"dup-phone-{Guid.NewGuid():N}@taboor.com", arPhone, null, "en", null));
        Assert.Equal(HttpStatusCode.Conflict, dupPhone.StatusCode);

        // Resend invitation for Arabic user -> captures old token (now revoked) and new token
        var oldToken = _emailCapture.ExtractLastTokenFor(arEmail, "token=");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/platform/users/{arUserId}/invitation/resend", null)).StatusCode);
        var newToken = _emailCapture.ExtractLastTokenFor(arEmail, "token=");

        // Validating and accepting revoked token -> 200 (isValid=false) on validate, 409 Conflict on accept
        var valRevoked = await anon.GetAsync($"/api/invitations/validate?token={Uri.EscapeDataString(oldToken)}");
        Assert.Equal(HttpStatusCode.OK, valRevoked.StatusCode);
        Assert.False((await valRevoked.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data").GetProperty("isValid").GetBoolean());
        var valMissing = await anon.GetAsync("/api/invitations/validate?token=missing-token");
        Assert.Equal(HttpStatusCode.OK, valMissing.StatusCode);
        Assert.False((await valMissing.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data").GetProperty("isValid").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await anon.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(oldToken, "StrongPass1!"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest("non-existent-token", "StrongPass1!"))).StatusCode);

        // Accept valid token -> 200, then re-accept same token -> 409 Conflict
        Assert.Equal(HttpStatusCode.OK, (await anon.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(newToken, "StrongPass1!"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await anon.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(newToken, "StrongPass1!"))).StatusCode);

        // 2. Request email change twice on active Arabic user (revokes first pending email change), then verify
        var nextEmail1 = $"ar-next1-{Guid.NewGuid():N}@taboor.com";
        var nextEmail2 = $"ar-next2-{Guid.NewGuid():N}@taboor.com";
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/users/{arUserId}/email-change", new RequestUserEmailChangeRequest(nextEmail1))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/users/{arUserId}/email-change", new RequestUserEmailChangeRequest(nextEmail2))).StatusCode);

        // Duplicate email on email change -> 409 Conflict
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/users/{arUserId}/email-change", new RequestUserEmailChangeRequest("admin@taboor.com"))).StatusCode);

        var verifyToken = _emailCapture.ExtractLastTokenFor(nextEmail2, "token=");
        Assert.Equal(HttpStatusCode.OK, (await anon.PostAsJsonAsync("/api/invitations/verify-email-change", new VerifyEmailChangeRequest(verifyToken))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/invitations/verify-email-change", new VerifyEmailChangeRequest(verifyToken))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/invitations/verify-email-change", new VerifyEmailChangeRequest("invalid-email-token"))).StatusCode);

        // 3. Query filters & sort combinations in GetPlatformUsers
        foreach (var qs in new[]
        {
            $"status=active&emailVerified=true&roleId={firstRoleId}&sortBy=fullname&sortDescending=false",
            "status=invited&emailVerified=false&sortBy=email&sortDescending=true",
            "status=blocked&sortBy=status&sortDescending=false",
            "sortBy=lastloginat&sortDescending=true"
        })
        {
            var qRes = await admin.GetAsync($"/api/platform/users?{qs}");
            Assert.Equal(HttpStatusCode.OK, qRes.StatusCode);
        }

        // 4. Block, email change, unblock, and error paths
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/users/{arUserId}/block", new BlockUserRequest("Policy check", DateTime.UtcNow.AddDays(1)))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/users/{arUserId}/email-change", new RequestUserEmailChangeRequest($"blocked-{Guid.NewGuid():N}@taboor.com"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/platform/users/{arUserId}/unblock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/platform/users/{arUserId}/unblock", null)).StatusCode);

        // 404 NotFound branches across lifecycle & membership endpoints
        var missingId = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/platform/users/{missingId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/platform/users/{missingId}/block", new BlockUserRequest("Missing", null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/platform/users/{missingId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/platform/users/{missingId}/permanent-delete-eligibility")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/platform/users/{missingId}/permanent-delete", new PermanentDeleteUserRequest("none@taboor.com"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/platform/users/{arUserId}/memberships/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/platform/users/{missingId}/invitation/resend", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/platform/users/{missingId}/invitation/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/platform/users/{missingId}/reset-password", null)).StatusCode);

        // 5. Indefinite block, PermanentDelete guards, and SoftDelete self/already-deleted guards
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/users/{arUserId}/block", new BlockUserRequest("Indefinite policy block", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/users/{arUserId}/permanent-delete", new PermanentDeleteUserRequest(nextEmail2))).StatusCode);

        // Soft delete, then try soft-delete again -> 409, block deleted -> 409, permanent delete with wrong email -> 400
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/platform/users/{arUserId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/platform/users/{arUserId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/platform/users/{arUserId}/block", new BlockUserRequest("Cannot block deleted", null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/platform/users/{arUserId}/permanent-delete", new PermanentDeleteUserRequest("wrong@taboor.com"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/users/{arUserId}/permanent-delete", new PermanentDeleteUserRequest(nextEmail2))).StatusCode);

        // 6. SMTP failure recovery on CreatePlatformUser & ResendUserInvitation
        var failEmail = $"smtp-fail-{Guid.NewGuid():N}@taboor.com";
        var failCreate = await admin.PostAsJsonAsync("/api/platform/users", new CreatePlatformUserRequest(
            "SMTP Fail User", failEmail, $"+2010{Random.Shared.Next(10000000, 99999999)}", null, "en", null));
        Assert.Equal(HttpStatusCode.Created, failCreate.StatusCode);
        var failData = (await failCreate.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data");
        Assert.False(failData.GetProperty("emailDelivered").GetBoolean());
        var failUserId = failData.GetProperty("user").GetProperty("id").GetString()!;

        var failResend = await admin.PostAsync($"/api/platform/users/{failUserId}/invitation/resend", null);
        Assert.Equal(HttpStatusCode.OK, failResend.StatusCode);
        Assert.False((await failResend.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data").GetProperty("emailDelivered").GetBoolean());

        // 7. UpdateUserMembership edge branches (demote last owner -> 409, valid update -> 200, missing -> 404)
        var ownerEmail = $"mem-upd-{Guid.NewGuid():N}@taboor.com";
        var ownerId = await SeedUserAsync(ownerEmail, "Mem Owner", "StrongPass1!");
        Guid tenantId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var t = Taboor_Domain.Entities.Tenant.Create("Upd Clinic", $"upd-clinic-{Guid.NewGuid():N}", "upd@taboor.com", "+201001234567");
            db.Tenants.Add(t);
            await db.SaveChangesAsync();
            tenantId = t.Id;
        }
        var addMem = await admin.PostAsJsonAsync($"/api/platform/users/{ownerId}/memberships", new AddUserMembershipRequest(tenantId, Taboor_Domain.Entities.TenantRole.Owner, "Founder"));
        Assert.Equal(HttpStatusCode.OK, addMem.StatusCode);
        var memId = (await addMem.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data").GetProperty("membershipId").GetGuid();

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/platform/users/{ownerId}/memberships/{memId}", new UpdateUserMembershipRequest(Taboor_Domain.Entities.TenantRole.Staff, "Staff"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/platform/users/{ownerId}/memberships/{memId}", new UpdateUserMembershipRequest(Taboor_Domain.Entities.TenantRole.Owner, "Lead Owner"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/api/platform/users/{ownerId}/memberships/{Guid.NewGuid()}", new UpdateUserMembershipRequest(Taboor_Domain.Entities.TenantRole.Staff, null))).StatusCode);
    }

    private async Task<string> SeedUserAsync(string email, string fullName, string password, string[]? roles = null)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            FullName = fullName,
            Email = email,
            UserName = email,
            IsActivated = true,
            EmailConfirmed = true
        };
        var res = await userManager.CreateAsync(user, password);
        Assert.True(res.Succeeded, string.Join(", ", res.Errors.Select(e => e.Description)));
        if (roles is { Length: > 0 })
        {
            await userManager.AddToRolesAsync(user, roles);
        }
        return user.Id;
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var user = await userManager.FindByEmailAsync(email)
            ?? throw new InvalidOperationException($"Test user '{email}' not found.");
        var jwt = await tokenService.GenerateAccessToken(user);

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    private sealed class CapturingEmailService : IEmailSender
    {
        public ConcurrentQueue<(string To, string Subject, string Body)> SentEmails { get; } = new();

        public Task SendEmailAsync(string email, string subject, string htmlMessage, string? textMessage = null)
        {
            if (email.StartsWith("smtp-fail-", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Simulated SMTP transport failure");
            }
            SentEmails.Enqueue((email, subject, htmlMessage));
            return Task.CompletedTask;
        }

        public string ExtractLastTokenFor(string email, string paramPrefix)
        {
            var match = SentEmails
                .Reverse()
                .FirstOrDefault(e => string.Equals(e.To, email, StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrEmpty(match.Body))
                return string.Empty;

            var regex = new Regex($"{Regex.Escape(paramPrefix)}([^\"'&\\s<]+)", RegexOptions.IgnoreCase);
            var m = regex.Match(match.Body);
            return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value) : string.Empty;
        }
    }
}
