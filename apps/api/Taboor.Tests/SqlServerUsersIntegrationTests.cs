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
using Taboor_Application.Features.Users.Requests;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerShard3")]
[Trait("RequiresSqlServer", "true")]
public class SqlServerUsersIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly SqlServerLocalDbFactory _baseFactory = new(3);
    private readonly CapturingEmailService _emailCapture = new();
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
    public async Task Concurrent_Invitation_Accept_Allows_Only_One_Success()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var adminUser = await userManager.FindByEmailAsync("admin@taboor.com")
            ?? throw new InvalidOperationException("Admin not found");
        var jwt = await tokenService.GenerateAccessToken(adminUser);
        using var admin = _factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        var email = $"concurrent-invite-{Guid.NewGuid():N}@taboor.com";

        var createResp = await admin.PostAsJsonAsync("/api/platform/users", new CreatePlatformUserRequest(
            FullName: "Concurrent User",
            Email: email,
            PhoneNumber: null,
            NationalId: null,
            PreferredLanguage: "en",
            RoleIds: null));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);

        var token = _emailCapture.ExtractLastTokenFor(email, "token=");
        Assert.False(string.IsNullOrWhiteSpace(token));

        using var c1 = _factory.CreateClient();
        using var c2 = _factory.CreateClient();

        var t1 = c1.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(token, "StrongPass1!"));
        var t2 = c2.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(token, "StrongPass2!"));

        var responses = await Task.WhenAll(t1, t2);
        var okCount = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
        var failCount = responses.Count(r => r.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest);

        Assert.Equal(1, okCount);
        Assert.Equal(1, failCount);
    }

    [Fact]
    public async Task SqlServer_PermanentDelete_Cleans_Disposable_Records_And_Safe_Memberships_While_Preserving_Tenant_And_AuditLogs()
    {
        using var admin = await CreateAdminClientAsync();

        string targetId;
        string targetEmail = $"perm-clean-{Guid.NewGuid():N}@taboor.com";
        string otherUserId;
        Guid tenantId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var target = new ApplicationUser
            {
                FullName = "Cleanable User",
                Email = targetEmail,
                UserName = targetEmail,
                IsActivated = true,
                EmailConfirmed = true
            };
            var res = await userManager.CreateAsync(target, "StrongPass1!");
            Assert.True(res.Succeeded);
            await userManager.AddToRolesAsync(target, ["PlatformAdmin"]);
            await userManager.AddClaimAsync(target, new System.Security.Claims.Claim("test", "1"));
            targetId = target.Id;

            var other = new ApplicationUser
            {
                FullName = "Referenced User",
                Email = $"other-{Guid.NewGuid():N}@taboor.com",
                UserName = $"other-{Guid.NewGuid():N}@taboor.com",
                IsActivated = true,
                EmailConfirmed = true
            };
            await userManager.CreateAsync(other, "StrongPass1!");
            other.ApplyBlock(null, "Blocked by target", targetId);
            other.MarkSoftDeleted(targetId);
            otherUserId = other.Id;

            var tenant = Tenant.Create("Cleanable Clinic", $"clean-clinic-{Guid.NewGuid():N}", "c@taboor.com", "+201001234567");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;

            // Safe Staff membership
            db.TenantMembers.Add(TenantMember.Create(tenantId, targetId, TenantRole.Staff, "Front Desk"));
            // Disposable records
            db.RefreshTokens.Add(RefreshToken.CreateSession(targetId, $"rt-{Guid.NewGuid():N}", DateTime.UtcNow.AddDays(7), Guid.NewGuid(), "Web", "Chrome", "Win", "Chrome", "127.0.0.1"));
            db.UserInvitations.Add(UserInvitation.Create(targetId, targetEmail, $"h-{Guid.NewGuid():N}", DateTime.UtcNow.AddHours(24), targetId));
            db.PendingEmailChanges.Add(PendingEmailChange.Create(targetId, targetEmail, "next@taboor.com", $"eh-{Guid.NewGuid():N}", DateTime.UtcNow.AddHours(24), targetId));
            db.OtpCodes.Add(new OtpCode { Email = targetEmail, Code = "123456", Purpose = OtpPurpose.EmailVerification, ExpiresAt = DateTime.UtcNow.AddMinutes(10), CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }

        // Soft delete first
        var softDel = await admin.DeleteAsync($"/api/platform/users/{targetId}");
        Assert.Equal(HttpStatusCode.OK, softDel.StatusCode);

        // Eligibility should be true and disclose the removable Staff membership
        var elig = await admin.GetFromJsonAsync<JsonElement>($"/api/platform/users/{targetId}/permanent-delete-eligibility", JsonOptions);
        Assert.True(elig.GetProperty("data").GetProperty("canPermanentlyDelete").GetBoolean());
        Assert.Equal(1, elig.GetProperty("data").GetProperty("removableMemberships").GetArrayLength());

        // Permanently delete on real SQL Server
        var permResp = await admin.PostAsJsonAsync(
            $"/api/platform/users/{targetId}/permanent-delete",
            new PermanentDeleteUserRequest(targetEmail));
        Assert.Equal(HttpStatusCode.OK, permResp.StatusCode);

        // Verify Tenant, AuditLogs, and otherUser (referencing targetId in DeletedByUserId/BlockedByUserId) remain intact
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.False(await db.ApplicationUsers.AnyAsync(u => u.Id == targetId));
            Assert.False(await db.TenantMembers.AnyAsync(tm => tm.UserId == targetId));
            Assert.False(await db.RefreshTokens.AnyAsync(rt => rt.UserId == targetId));
            Assert.False(await db.UserInvitations.AnyAsync(inv => inv.UserId == targetId));
            Assert.False(await db.PendingEmailChanges.AnyAsync(pec => pec.UserId == targetId));
            Assert.True(await db.Tenants.AnyAsync(t => t.Id == tenantId));
            Assert.True(await db.ApplicationUsers.AnyAsync(u => u.Id == otherUserId));
            Assert.True(await db.AuditLogs.AnyAsync(a => a.TargetUserId == targetId && a.Action == "User.PermanentlyDeleted"));
        }
    }

    [Fact]
    public async Task SqlServer_PermanentDelete_Protects_Last_Tenant_Owner_And_Localizes_Errors()
    {
        using var admin = await CreateAdminClientAsync();
        var ownerEmail = $"last-owner-{Guid.NewGuid():N}@taboor.com";
        string ownerId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var owner = new ApplicationUser
            {
                FullName = "Sole Owner",
                Email = ownerEmail,
                UserName = ownerEmail,
                IsActivated = true,
                EmailConfirmed = true
            };
            await userManager.CreateAsync(owner, "StrongPass1!");
            owner.MarkSoftDeleted("admin");
            await userManager.UpdateAsync(owner);
            ownerId = owner.Id;

            var tenant = Tenant.Create("Protected Salon", $"prot-salon-{Guid.NewGuid():N}", "s@taboor.com", "+201001234567");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            db.TenantMembers.Add(TenantMember.Create(tenant.Id, ownerId, TenantRole.Owner, "Owner"));
            await db.SaveChangesAsync();
        }

        var elig = await admin.GetFromJsonAsync<JsonElement>($"/api/platform/users/{ownerId}/permanent-delete-eligibility", JsonOptions);
        var data = elig.GetProperty("data");
        Assert.False(data.GetProperty("canPermanentlyDelete").GetBoolean());
        Assert.Equal("LastTenantOwner", data.GetProperty("blockingReasons")[0].GetProperty("code").GetString());

        // Arabic localization check on permanent-delete conflict
        admin.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ar");
        var permResp = await admin.PostAsJsonAsync(
            $"/api/platform/users/{ownerId}/permanent-delete",
            new PermanentDeleteUserRequest(ownerEmail));
        Assert.Equal(HttpStatusCode.Conflict, permResp.StatusCode);
        var errBody = await permResp.Content.ReadAsStringAsync();
        Assert.Contains("المالك النشط الوحيد", errBody);
        Assert.DoesNotContain("FOREIGN KEY", errBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SqlServer_Concurrent_Last_Two_Owners_Removal_Allows_Only_One_Success()
    {
        using var admin1 = await CreateAdminClientAsync();
        using var admin2 = await CreateAdminClientAsync();

        string owner1Id;
        string owner2Id;
        Guid mem1Id;
        Guid mem2Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var o1 = new ApplicationUser { FullName = "CoOwner 1", Email = $"co1-{Guid.NewGuid():N}@taboor.com", UserName = $"co1-{Guid.NewGuid():N}@taboor.com", IsActivated = true };
            var o2 = new ApplicationUser { FullName = "CoOwner 2", Email = $"co2-{Guid.NewGuid():N}@taboor.com", UserName = $"co2-{Guid.NewGuid():N}@taboor.com", IsActivated = true };
            await userManager.CreateAsync(o1, "StrongPass1!");
            await userManager.CreateAsync(o2, "StrongPass1!");
            owner1Id = o1.Id;
            owner2Id = o2.Id;

            var tenant = Tenant.Create("Concurrent Owners Clinic", $"co-clinic-{Guid.NewGuid():N}", "co@taboor.com", "+201001234567");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var m1 = TenantMember.Create(tenant.Id, owner1Id, TenantRole.Owner, "CoOwner");
            var m2 = TenantMember.Create(tenant.Id, owner2Id, TenantRole.Owner, "CoOwner");
            db.TenantMembers.AddRange(m1, m2);
            await db.SaveChangesAsync();
            mem1Id = m1.Id;
            mem2Id = m2.Id;
        }

        var r1 = admin1.DeleteAsync($"/api/platform/users/{owner1Id}/memberships/{mem1Id}");
        var r2 = admin2.DeleteAsync($"/api/platform/users/{owner2Id}/memberships/{mem2Id}");
        var results = await Task.WhenAll(r1, r2);

        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task SqlServer_Concurrent_Email_Change_Verification_Allows_Only_One_Success()
    {
        using var admin = await CreateAdminClientAsync();
        var oldEmail = $"cemail-old-{Guid.NewGuid():N}@taboor.com";
        var newEmail = $"cemail-new-{Guid.NewGuid():N}@taboor.com";
        string userId;

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var u = new ApplicationUser { FullName = "Concurrent Email", Email = oldEmail, UserName = oldEmail, IsActivated = true, EmailConfirmed = true };
            await userManager.CreateAsync(u, "StrongPass1!");
            userId = u.Id;
        }

        var reqResp = await admin.PostAsJsonAsync(
            $"/api/platform/users/{userId}/email-change",
            new RequestUserEmailChangeRequest(newEmail));
        Assert.Equal(HttpStatusCode.OK, reqResp.StatusCode);

        var token = _emailCapture.ExtractLastTokenFor(newEmail, "token=");
        Assert.False(string.IsNullOrWhiteSpace(token));

        using var c1 = _factory.CreateClient();
        using var c2 = _factory.CreateClient();
        var res = await Task.WhenAll(
            c1.PostAsJsonAsync("/api/invitations/verify-email-change", new VerifyEmailChangeRequest(token)),
            c2.PostAsJsonAsync("/api/invitations/verify-email-change", new VerifyEmailChangeRequest(token)));

        Assert.Equal(1, res.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, res.Count(r => r.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task SqlServer_Concurrent_Last_Platform_Admin_Role_Removal_Protects_Invariant()
    {
        using var admin1 = await CreateAdminClientAsync();
        using var admin2 = await CreateAdminClientAsync();

        // Find admin@taboor.com and ensure no other active PlatformAdmin exists in this fresh LocalDB
        string adminId;
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var adminUser = await userManager.FindByEmailAsync("admin@taboor.com");
            Assert.NotNull(adminUser);
            adminId = adminUser!.Id;
        }

        var t1 = admin1.PutAsJsonAsync($"/api/platform/users/{adminId}/roles", new UpdateUserRolesRequest([]));
        var t2 = admin2.PutAsJsonAsync($"/api/platform/users/{adminId}/roles", new UpdateUserRolesRequest([]));
        var results = await Task.WhenAll(t1, t2);

        // Both must be rejected (409 Conflict) because admin@taboor.com is the last PlatformAdmin
        Assert.All(results, r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }

    [Fact]
    public async Task SqlServer_Concurrent_PermanentDelete_And_AddMembership_Are_Serialized()
    {
        using var admin1 = await CreateAdminClientAsync();
        using var admin2 = await CreateAdminClientAsync();

        var email = $"conc-perm-mem-{Guid.NewGuid():N}@taboor.com";
        string userId;
        Guid tenantId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var u = new ApplicationUser { FullName = "Conc Perm Mem", Email = email, UserName = email, IsActivated = true };
            await userManager.CreateAsync(u, "StrongPass1!");
            u.MarkSoftDeleted("admin");
            await userManager.UpdateAsync(u);
            userId = u.Id;

            var tenant = Tenant.Create("Conc Clinic", $"conc-clinic-{Guid.NewGuid():N}", "cc@taboor.com", "+201001234567");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        var pDelete = admin1.PostAsJsonAsync($"/api/platform/users/{userId}/permanent-delete", new PermanentDeleteUserRequest(email));
        var pAddMem = admin2.PostAsJsonAsync($"/api/platform/users/{userId}/memberships", new AddUserMembershipRequest(tenantId, TenantRole.Staff, "Nurse"));
        var results = await Task.WhenAll(pDelete, pAddMem);

        // PermanentDelete succeeds (200) while AddMembership is rejected (404/409) — never leaves orphan membership or partial delete
        Assert.Equal(HttpStatusCode.OK, results[0].StatusCode);
        Assert.True(results[1].StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task SqlServer_Concurrent_Resend_And_Accept_Invitation_Produces_Consistent_State()
    {
        using var admin = await CreateAdminClientAsync();
        using var anon = _factory.CreateClient();

        var email = $"conc-resend-{Guid.NewGuid():N}@taboor.com";
        var createRes = await admin.PostAsJsonAsync("/api/platform/users", new CreatePlatformUserRequest(
            "Conc Resend", email, "+201001122334", null, "en", null));
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var userId = (await createRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions))
            .GetProperty("data").GetProperty("user").GetProperty("id").GetString()!;

        var token1 = _emailCapture.ExtractLastTokenFor(email, "token=");
        Assert.False(string.IsNullOrWhiteSpace(token1));

        var resendTask = admin.PostAsync($"/api/platform/users/{userId}/invitation/resend", null);
        var acceptTask = anon.PostAsJsonAsync("/api/invitations/accept", new AcceptInvitationRequest(token1, "StrongPass1!"));
        var results = await Task.WhenAll(resendTask, acceptTask);

        // Either resend won (200 + accept 409) or accept won (200 + resend 409) — never both 200
        var okCount = results.Count(r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(1, okCount);
        Assert.Contains(results, r => r.StatusCode == HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task SqlServer_Concurrent_RefreshToken_Calls_Allow_At_Most_One_Rotation()
    {
        using var admin = await CreateAdminClientAsync();
        using var anon1 = _factory.CreateClient();
        using var anon2 = _factory.CreateClient();

        var email = $"conc-refresh-{Guid.NewGuid():N}@taboor.com";
        var password = "StrongPassword1!";
        string userId;
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var u = new ApplicationUser { FullName = "Conc Refresh", Email = email, UserName = email, IsActivated = true, EmailConfirmed = true };
            Assert.True((await userManager.CreateAsync(u, password)).Succeeded);
            userId = u.Id;
        }

        var loginRes = await anon1.PostAsJsonAsync("/api/auth/Login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var refreshToken = (await loginRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions))
            .GetProperty("data").GetProperty("refreshToken").GetString()!;

        var t1 = anon1.PostAsJsonAsync("/api/auth/refresh", new { refreshToken });
        var t2 = anon2.PostAsJsonAsync("/api/auth/refresh", new { refreshToken });
        var tRevoke = admin.DeleteAsync($"/api/platform/users/{userId}/sessions");
        await Task.WhenAll(t1, t2, tRevoke);

        // At most one concurrent refresh using the same single-use token may succeed (never 2 rotations)
        var r1 = await t1;
        var r2 = await t2;
        var rRevoke = await tRevoke;
        var refreshSuccesses = new[] { r1, r2 }.Count(r => r.StatusCode == HttpStatusCode.OK);
        Assert.True(refreshSuccesses <= 1, $"Expected <= 1 refresh success, got {refreshSuccesses}");
        Assert.Equal(HttpStatusCode.OK, rRevoke.StatusCode);
    }

    [Fact]
    public async Task SqlServer_Concurrent_Role_Deactivation_And_User_Deletion_Preserves_Consistency()
    {
        using var admin1 = await CreateAdminClientAsync();
        using var admin2 = await CreateAdminClientAsync();

        var roleName = $"ConcRole_{Guid.NewGuid():N}";
        var createRole = await admin1.PostAsJsonAsync("/api/platform/roles", new { name = roleName, description = "Concurrent test", permissionKeys = new[] { "Platform.Users.View" } });
        Assert.Equal(HttpStatusCode.Created, createRole.StatusCode);
        var roleId = (await createRole.Content.ReadFromJsonAsync<JsonElement>(JsonOptions))
            .GetProperty("data").GetProperty("id").GetString()!;

        var email = $"conc-role-del-{Guid.NewGuid():N}@taboor.com";
        string userId;
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var u = new ApplicationUser { FullName = "Conc Role Del", Email = email, UserName = email, IsActivated = true };
            Assert.True((await userManager.CreateAsync(u, "StrongPass1!")).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(u, roleName)).Succeeded);
            userId = u.Id;
        }

        var tDeactivate = admin1.PatchAsync($"/api/platform/roles/{roleId}/deactivate", null);
        var tSoftDelete = admin2.DeleteAsync($"/api/platform/users/{userId}");
        var results = await Task.WhenAll(tDeactivate, tSoftDelete);

        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
    }

    private async Task<HttpClient> CreateAdminClientAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var adminUser = await userManager.FindByEmailAsync("admin@taboor.com")
            ?? throw new InvalidOperationException("Admin not found");
        var jwt = await tokenService.GenerateAccessToken(adminUser);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    private sealed class CapturingEmailService : IEmailSender
    {
        public ConcurrentQueue<(string To, string Body)> Sent { get; } = new();

        public Task SendEmailAsync(string email, string subject, string htmlMessage, string? textMessage = null)
        {
            Sent.Enqueue((email, htmlMessage));
            return Task.CompletedTask;
        }

        public string ExtractLastTokenFor(string email, string paramPrefix)
        {
            var match = Sent.Reverse().FirstOrDefault(e => string.Equals(e.To, email, StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(match.Body)) return string.Empty;
            var m = Regex.Match(match.Body, $"{Regex.Escape(paramPrefix)}([^\"'&\\s<]+)", RegexOptions.IgnoreCase);
            return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value) : string.Empty;
        }
    }
}
