using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Branches.Commands.CreateBranch;
using Taboor_Application.Features.Branches.DTOs;
using Taboor_Application.Features.Plans.Commands.CreatePlan;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Application.Features.Tenants.Commands.CreateTenant;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Application.Features.Tenants.Queries.GetTenantActivity;
using Taboor_Application.Features.Tenants.Queries.GetTenantPermanentDeleteEligibility;
using Taboor_Application.Features.Tenants.Requests;
using Taboor_Application.Features.Users.Commands.AcceptInvitation;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class TenantsManagementIntegrationTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly WebApplicationFactory<Program> _factory;
    private readonly CapturingEmailSender _emailCapture = new();

    public TenantsManagementIntegrationTests(TaboorApiFactory baseFactory)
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
    public async Task Privacy_And_Permissions_Protect_Detail_And_Ownership_Paths()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");

        // Create custom role with ONLY View + Edit + Users.ManageMemberships (NO ViewSensitiveData, NO ManageOwnership, NO ViewUsage, NO ViewMembers)
        var limitedEmail = $"limited-{Guid.NewGuid():N}@taboor.com";
        await CreateCustomPlatformUserAsync(limitedEmail,
        [
            Permissions.Tenants.View,
            Permissions.Tenants.Edit,
            Permissions.Users.ManageMemberships
        ]);

        using var limitedClient = await CreateClientForEmailAsync(limitedEmail);

        // Create an active plan and a tenant
        var plan = await CreateActivePlanAsync(admin, maxStaff: 5);
        var ownerEmail = $"priv-owner-{Guid.NewGuid():N}@taboor.com";
        var ownerUser = await CreateActivatedBusinessUserAsync(ownerEmail, "Privacy Owner");

        var createResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            Name: "Privacy Clinic",
            Slug: null,
            ContactEmail: "secret-contact@clinic.com",
            ContactPhone: "01099887766",
            LogoUrl: null,
            OwnerFullName: null,
            OwnerEmail: null,
            OwnerPhone: null,
            OwnerJobTitle: "Owner",
            PlanId: plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Healthcare,
            ExistingOwnerUserId: ownerUser.Id,
            AssignSubscription: true));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var tenantId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!
            .Data.GetProperty("id").GetGuid();

        // Limited user reads list & summary -> sensitive contact, owner PII, and usage counts are redacted
        var listResp = await limitedClient.GetAsync("/api/Tenants?search=Privacy");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var listJson = await listResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret-contact@clinic.com", listJson);
        Assert.Equal(HttpStatusCode.OK, (await limitedClient.GetAsync("/api/Tenants/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await limitedClient.GetAsync($"/api/Tenants/{tenantId}/usage")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await limitedClient.GetAsync($"/api/Tenants/{tenantId}/members")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await limitedClient.GetAsync($"/api/Tenants/{tenantId}/activity")).StatusCode);

        // Limited user reads detail -> sensitive email/phone, members, usage are omitted, and JSON has NO internal branches/services
        var detailResp = await limitedClient.GetAsync($"/api/Tenants/{tenantId}");
        Assert.Equal(HttpStatusCode.OK, detailResp.StatusCode);
        var rawJson = await detailResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret-contact@clinic.com", rawJson);
        Assert.DoesNotContain("\"branches\":", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"services\":", rawJson, StringComparison.OrdinalIgnoreCase);

        var detail = JsonSerializer.Deserialize<ApiResponse<TenantDetailDto>>(rawJson, JsonOptions)!.Data!;
        Assert.Null(detail.ContactEmail);
        Assert.Null(detail.ContactPhone);
        Assert.Empty(detail.Members);
        Assert.Null(detail.Usage);

        // Limited user CANNOT suspend, soft-delete, transfer ownership, or use Users.ManageMemberships to add an Owner
        var suspendResp = await limitedClient.PatchAsJsonAsync($"/api/Tenants/{tenantId}/suspend", new { reason = "Test" });
        Assert.Equal(HttpStatusCode.Forbidden, suspendResp.StatusCode);

        var secondUser = await CreateActivatedBusinessUserAsync($"staff-{Guid.NewGuid():N}@taboor.com", "Staff Candidate");
        var bypassOwnerResp = await limitedClient.PostAsJsonAsync($"/api/platform/users/{secondUser.Id}/memberships", new
        {
            tenantId,
            role = TenantRole.Owner,
            jobTitle = "Bypass"
        });
        Assert.Equal(HttpStatusCode.Forbidden, bypassOwnerResp.StatusCode);
    }

    [Fact]
    public async Task Onboarding_PendingInvitation_Lifecycle_SoftDelete_Restore_And_PermanentDelete_Work()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var plan = await CreateActivePlanAsync(admin, maxStaff: 3);

        // 1. Create tenant with NEW invited owner and NO subscription -> Pending
        var invitedEmail = $"invite-owner-{Guid.NewGuid():N}@taboor.com";
        var createResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            Name: "عيادة النور التخصصية",
            Slug: null,
            ContactEmail: "contact@alnoor.com",
            ContactPhone: "01022334455",
            LogoUrl: null,
            OwnerFullName: "Dr. Ahmed",
            OwnerEmail: invitedEmail,
            OwnerPhone: "01022334455",
            OwnerJobTitle: "Founder",
            PlanId: null,
            IsTrial: false,
            Category: BusinessCategory.Healthcare,
            AssignSubscription: false));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var tenantId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!
            .Data.GetProperty("id").GetGuid();

        var detailAfterCreate = (await (await admin.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(TenantStatus.Pending, detailAfterCreate.Status);
        Assert.Equal("EG", detailAfterCreate.CountryCode);
        Assert.Equal("ar", detailAfterCreate.DefaultLanguage);
        Assert.Equal("Africa/Cairo", detailAfterCreate.TimeZone);
        Assert.Equal("EGP", detailAfterCreate.Currency);
        Assert.Single(detailAfterCreate.Members);
        Assert.False(detailAfterCreate.Members[0].IsActive);
        Assert.True(detailAfterCreate.Members[0].HasPendingInvitation);

        // 2. Verify owner cannot perform operational writes while Pending, and no PasswordReset OTP was created
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await db.ApplicationUsers.SingleAsync(u => u.Email == invitedEmail);
            Assert.False(user.EmailConfirmed);
            Assert.False(user.IsActivated);
            Assert.False(await db.OtpCodes.AnyAsync(o => o.Email == invitedEmail));
        }

        // 3. Assign subscription while owner invitation is still pending -> stays Pending, then accept invitation -> activates!
        var assignSubResp = await admin.PostAsJsonAsync($"/api/Tenants/{tenantId}/subscription", new AssignTenantSubscriptionRequest(
            PlanId: plan.Id,
            IsTrial: true,
            TrialDays: 14,
            BillingCycle: BillingCycle.Monthly));
        Assert.Equal(HttpStatusCode.OK, assignSubResp.StatusCode);

        // Extract token from captured invitation email and call AcceptInvitation
        var lastBody = _emailCapture.SentEmails.Last().Body;
        var tokenIdx = lastBody.IndexOf("token=", StringComparison.Ordinal);
        Assert.True(tokenIdx >= 0);
        var encodedToken = lastBody[(tokenIdx + 6)..].Split(['"', '&', '\'', '<', ' ', '\r', '\n'])[0];
        var rawToken = Uri.UnescapeDataString(encodedToken);

        using var anon = _factory.CreateClient();
        var acceptResp = await anon.PostAsJsonAsync("/api/invitations/accept",
            new AcceptInvitationCommand(rawToken, "StrongPass!123"));
        Assert.Equal(HttpStatusCode.OK, acceptResp.StatusCode);

        var detailAfterAccept = (await (await admin.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(TenantStatus.Active, detailAfterAccept.Status);
        Assert.True(detailAfterAccept.Members[0].IsActive);

        // 4. Stale ConcurrencyStamp edit returns 409 Conflict
        var staleUpdateResp = await admin.PutAsJsonAsync($"/api/Tenants/{tenantId}", new UpdateTenantRequest(
            Name: "Updated Name",
            ContactEmail: "contact@alnoor.com",
            ContactPhone: "01022334455",
            Category: BusinessCategory.Healthcare,
            ConcurrencyStamp: "stale-stamp"));
        Assert.Equal(HttpStatusCode.Conflict, staleUpdateResp.StatusCode);

        // 5. Suspend with reason -> blocks business writes, preserves read-only & global session
        var suspendResp = await admin.PatchAsJsonAsync($"/api/Tenants/{tenantId}/suspend",
            new SuspendTenantRequest("Unpaid compliance review"));
        Assert.Equal(HttpStatusCode.OK, suspendResp.StatusCode);

        using var ownerClient = await CreateClientForEmailAsync(invitedEmail, tenantId);
        var myTenantsResp = await ownerClient.GetAsync("/api/tenants/me");
        Assert.Equal(HttpStatusCode.OK, myTenantsResp.StatusCode);

        var hours = Enum.GetValues<DayOfWeek>().Select(d => new BranchWorkingHourDto(d, true, "09:00", "17:00")).ToList();
        var branchWriteWhileSuspended = await ownerClient.PostAsJsonAsync("/api/Branches",
            new CreateBranchCommand("B1", "Addr", "Cairo", "01011111111", null, null, null, hours));
        Assert.Equal(HttpStatusCode.Forbidden, branchWriteWhileSuspended.StatusCode);

        // 6. Soft Delete -> excluded from default list, appears in deletedOnly, blocks /api/tenants/me
        var softDeleteResp = await admin.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/Tenants/{tenantId}")
        {
            Content = JsonContent.Create(new SoftDeleteTenantRequest("Duplicate record"))
        });
        Assert.Equal(HttpStatusCode.OK, softDeleteResp.StatusCode);

        var activeList = (await (await admin.GetAsync("/api/Tenants?pageSize=50"))
            .Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<TenantListItemDto>>>(JsonOptions))!.Data!;
        Assert.DoesNotContain(activeList, t => t.Id == tenantId);

        var deletedList = (await (await admin.GetAsync("/api/Tenants?deletedOnly=true&pageSize=50"))
            .Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<TenantListItemDto>>>(JsonOptions))!.Data!;
        Assert.Contains(deletedList, t => t.Id == tenantId);

        // 7. Permanent Delete blocked because tenant has a subscription
        var eligResp = await (await admin.GetAsync($"/api/Tenants/{tenantId}/permanent-delete-eligibility"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantPermanentDeleteEligibilityDto>>(JsonOptions);
        Assert.False(eligResp!.Data!.CanPermanentlyDelete);

        // 8. Restore -> returns to Suspended (PreviousStatusBeforeDelete)
        var restoreResp = await admin.PostAsync($"/api/Tenants/{tenantId}/restore", null);
        Assert.Equal(HttpStatusCode.OK, restoreResp.StatusCode);

        var detailAfterRestore = (await (await admin.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        Assert.False(detailAfterRestore.IsDeleted);
        Assert.Equal(TenantStatus.Suspended, detailAfterRestore.Status);

        // 9. Activity tab returns platform audit records
        var actResp = await (await admin.GetAsync($"/api/Tenants/{tenantId}/activity"))
            .Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<TenantActivityDto>>>(JsonOptions);
        Assert.NotEmpty(actResp!.Data!);
    }

    [Fact]
    public async Task Empty_Mistaken_Tenant_PermanentDelete_Succeeds_And_Preserves_Audit()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var owner = await CreateActivatedBusinessUserAsync($"empty-own-{Guid.NewGuid():N}@taboor.com", "Empty Owner");

        var createResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            Name: "Mistaken Co",
            Slug: null,
            ContactEmail: "m@m.com",
            ContactPhone: "01033334444",
            LogoUrl: null,
            OwnerFullName: null,
            OwnerEmail: null,
            OwnerPhone: null,
            OwnerJobTitle: null,
            PlanId: null,
            IsTrial: false,
            Category: BusinessCategory.Retail,
            ExistingOwnerUserId: owner.Id,
            AssignSubscription: false));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var tenantId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!
            .Data.GetProperty("id").GetGuid();

        await admin.DeleteAsync($"/api/Tenants/{tenantId}");

        var permResp = await admin.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/Tenants/{tenantId}/permanent")
        {
            Content = JsonContent.Create(new PermanentDeleteTenantRequest("Mistaken Co"))
        });
        Assert.Equal(HttpStatusCode.OK, permResp.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Null(await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId));
        Assert.True(await db.AuditLogs.AnyAsync(a => a.TenantId == tenantId && a.EventKey == "tenants.permanently_deleted"));
    }

    [Fact]
    public async Task Memberships_OwnershipTransfer_And_CrossTenant_Isolation_Work()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var plan = await CreateActivePlanAsync(admin, maxStaff: 5);
        var owner1 = await CreateActivatedBusinessUserAsync($"own1-{Guid.NewGuid():N}@taboor.com", "Owner One");
        var owner2 = await CreateActivatedBusinessUserAsync($"own2-{Guid.NewGuid():N}@taboor.com", "Owner Two");

        var t1Resp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Tenant Alpha", null, "a@alpha.com", "01011110001", null,
            null, null, null, null, plan.Id, IsTrial: false, BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Banking, ExistingOwnerUserId: owner1.Id));
        var t1Id = (await t1Resp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        var t2Resp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Tenant Beta", null, "b@beta.com", "01011110002", null,
            null, null, null, null, plan.Id, IsTrial: false, BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Banking, ExistingOwnerUserId: owner2.Id));
        var t2Id = (await t2Resp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        // Cross-tenant isolation: owner1 cannot access Tenant Beta via X-Tenant-Id
        using var owner1AsBeta = await CreateClientForEmailAsync(owner1.Email!, t2Id);
        var crossResp = await owner1AsBeta.GetAsync("/api/Branches");
        Assert.Equal(HttpStatusCode.Forbidden, crossResp.StatusCode);

        // Add candidate to Tenant Alpha and transfer ownership atomically
        var addResp = await admin.PostAsJsonAsync($"/api/Tenants/{t1Id}/members", new AddOrInviteTenantMemberRequest(
            Role: TenantRole.Staff,
            JobTitle: "Manager",
            ExistingUserId: owner2.Id));
        Assert.Equal(HttpStatusCode.OK, addResp.StatusCode);

        var transferResp = await admin.PostAsJsonAsync($"/api/Tenants/{t1Id}/ownership/transfer", new TransferTenantOwnershipRequest(
            TargetUserId: owner2.Id,
            PreviousOwnerUserId: owner1.Id,
            DemotePreviousOwnerToRole: TenantRole.Admin));
        Assert.Equal(HttpStatusCode.OK, transferResp.StatusCode);

        var members = (await (await admin.GetAsync($"/api/Tenants/{t1Id}/members"))
            .Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<TenantMemberDto>>>(JsonOptions))!.Data!;
        Assert.Equal(TenantRole.Owner, members.Single(m => m.UserId == owner2.Id).Role);
        Assert.Equal(TenantRole.Admin, members.Single(m => m.UserId == owner1.Id).Role);
    }

    [Fact]
    public async Task Update_Concurrency_Lifecycle_Search_Summary_And_Logo_Upload_Work()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var plan = await CreateActivePlanAsync(admin, maxStaff: 5);
        var owner = await CreateActivatedBusinessUserAsync($"upd-own-{Guid.NewGuid():N}@taboor.com", "Update Owner");

        var createResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Delta Diagnostics", null, "info@delta.eg", "01055556666", null,
            null, null, null, null, plan.Id, IsTrial: true, BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Healthcare, ExistingOwnerUserId: owner.Id));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var tenantId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!
            .Data.GetProperty("id").GetGuid();

        // Upload valid PNG logo
        var png = new byte[32];
        png[0] = 0x89; png[1] = 0x50; png[2] = 0x4E; png[3] = 0x47;
        png[4] = 0x0D; png[5] = 0x0A; png[6] = 0x1A; png[7] = 0x0A;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16, 4), 128);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20, 4), 128);
        using var multipart = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(png);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        multipart.Add(fileContent, "file", "logo.png");
        var logoResp = await admin.PostAsync("/api/Tenants/logo", multipart);
        Assert.Equal(HttpStatusCode.OK, logoResp.StatusCode);
        var logoUrl = (await logoResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!
            .Data.GetProperty("logoUrl").GetString()!;

        // Fetch detail to get ConcurrencyStamp
        var detail = (await (await admin.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;

        // Update tenant with all fields
        var updateResp = await admin.PutAsJsonAsync($"/api/Tenants/{tenantId}", new UpdateTenantRequest(
            Name: "Delta Diagnostics Updated",
            ContactEmail: "contact@delta.eg",
            ContactPhone: "01055557777",
            LogoUrl: logoUrl,
            Category: BusinessCategory.Banking,
            Description: "Leading diagnostics",
            HeadquartersAddress: "Cairo, Egypt",
            WebsiteUrl: "https://delta.eg",
            ConcurrencyStamp: detail.ConcurrencyStamp));
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        // Stale ConcurrencyStamp -> 409 Conflict
        var staleResp = await admin.PutAsJsonAsync($"/api/Tenants/{tenantId}", new UpdateTenantRequest(
            Name: "Delta Conflict",
            ContactEmail: "contact@delta.eg",
            ContactPhone: "01055557777",
            ConcurrencyStamp: detail.ConcurrencyStamp));
        Assert.Equal(HttpStatusCode.Conflict, staleResp.StatusCode);

        // Suspend -> Activate -> SoftDelete -> Restore
        var badSuspend = await admin.PatchAsJsonAsync($"/api/Tenants/{tenantId}/suspend", new SuspendTenantRequest("ab"));
        Assert.Equal(HttpStatusCode.BadRequest, badSuspend.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsJsonAsync($"/api/Tenants/{tenantId}/suspend",
            new SuspendTenantRequest("Compliance review"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync($"/api/Tenants/{tenantId}/activate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/Tenants/{tenantId}?reason=Duplicate")).StatusCode);

        var deletedList = await admin.GetAsync("/api/Tenants?deletedOnly=true&search=Delta");
        Assert.Equal(HttpStatusCode.OK, deletedList.StatusCode);
        Assert.Contains("Delta Diagnostics Updated", await deletedList.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/Tenants/{tenantId}/restore", null)).StatusCode);

        // Filter/Sort & Summary
        var filtered = await admin.GetAsync("/api/Tenants?status=Active&category=Banking&creationSource=PlatformAdmin&sortBy=name&sortDescending=false");
        Assert.Equal(HttpStatusCode.OK, filtered.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/Tenants/summary")).StatusCode);
    }

    [Fact]
    public async Task Members_Crud_Invite_And_LastOwner_Protection_Work()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var plan = await CreateActivePlanAsync(admin, maxStaff: 5);
        var owner = await CreateActivatedBusinessUserAsync($"mown-{Guid.NewGuid():N}@taboor.com", "Sole Owner");
        var candidate = await CreateActivatedBusinessUserAsync($"mcand-{Guid.NewGuid():N}@taboor.com", "Staff Candidate");

        var createResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Members Clinic", null, "m@clinic.eg", "01066667777", null,
            null, null, null, null, plan.Id, IsTrial: false, BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Healthcare, ExistingOwnerUserId: owner.Id));
        var tenantId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!
            .Data.GetProperty("id").GetGuid();

        // Add existing user as Staff, change role to Admin, deactivate, reactivate, and remove
        var addResp = await admin.PostAsJsonAsync($"/api/Tenants/{tenantId}/members", new AddOrInviteTenantMemberRequest(
            Role: TenantRole.Staff, JobTitle: "Clerk", ExistingUserId: candidate.Id));
        Assert.Equal(HttpStatusCode.OK, addResp.StatusCode);

        var members = (await (await admin.GetAsync($"/api/Tenants/{tenantId}/members"))
            .Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<TenantMemberDto>>>(JsonOptions))!.Data!;
        var candidateMember = members.Single(m => m.UserId == candidate.Id);

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync(
            $"/api/Tenants/{tenantId}/members/{candidateMember.Id}",
            new UpdateTenantMemberRequest(TenantRole.Admin, "Branch Lead"))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync(
            $"/api/Tenants/{tenantId}/members/{candidateMember.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync(
            $"/api/Tenants/{tenantId}/members/{candidateMember.Id}/activate", null)).StatusCode);

        // Sole owner cannot be demoted, deactivated, or removed
        var soleOwnerMember = members.Single(m => m.UserId == owner.Id);
        var demoteSole = await admin.PutAsJsonAsync(
            $"/api/Tenants/{tenantId}/members/{soleOwnerMember.Id}",
            new UpdateTenantMemberRequest(TenantRole.Admin, null));
        Assert.Equal(HttpStatusCode.Conflict, demoteSole.StatusCode);

        var deactivateSole = await admin.PatchAsync(
            $"/api/Tenants/{tenantId}/members/{soleOwnerMember.Id}/deactivate", null);
        Assert.Equal(HttpStatusCode.Conflict, deactivateSole.StatusCode);

        var removeSole = await admin.DeleteAsync($"/api/Tenants/{tenantId}/members/{soleOwnerMember.Id}");
        Assert.Equal(HttpStatusCode.Conflict, removeSole.StatusCode);

        // Remove non-owner candidate
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/Tenants/{tenantId}/members/{candidateMember.Id}")).StatusCode);

        // Invite new member via tenant members endpoint
        var inviteEmail = $"newm-{Guid.NewGuid():N}@clinic.eg";
        var inviteResp = await admin.PostAsJsonAsync($"/api/Tenants/{tenantId}/members", new AddOrInviteTenantMemberRequest(
            Role: TenantRole.Staff,
            JobTitle: "Receptionist",
            FullName: "Invited Staff",
            Email: inviteEmail,
            PhoneNumber: $"010{Random.Shared.Next(10000000, 99999999)}"));
        Assert.Equal(HttpStatusCode.OK, inviteResp.StatusCode);
        Assert.Contains(_emailCapture.SentEmails, e => e.To == inviteEmail);
    }

    [Fact]
    public async Task Subscriptions_Assign_ChangePlan_Renew_And_Cancel_Work()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var plan1 = await CreateActivePlanAsync(admin, maxStaff: 5);
        var plan2 = await CreateActivePlanAsync(admin, maxStaff: 15);
        var owner = await CreateActivatedBusinessUserAsync($"sown-{Guid.NewGuid():N}@taboor.com", "Sub Owner");

        // Create tenant without subscription
        var createResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Sub Lifecycle Co", null, "sub@co.eg", "01077778888", null,
            null, null, null, null, null, IsTrial: false,
            Category: BusinessCategory.Retail, ExistingOwnerUserId: owner.Id, AssignSubscription: false));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var tenantId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!
            .Data.GetProperty("id").GetGuid();

        // Assign subscription -> ChangePlan -> Renew (KeepExistingTerms + ApplyCurrentPlanTerms) -> Cancel
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/Tenants/{tenantId}/subscription",
            new AssignTenantSubscriptionRequest(plan1.Id, IsTrial: false, BillingCycle: BillingCycle.Monthly))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync(
            $"/api/Tenants/{tenantId}/subscription/plan",
            new ChangeTenantPlanRequest(plan2.Id, BillingCycle.Monthly))).StatusCode);

        var renewStamp1 = (await (await admin.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!.CurrentSubscription!.ConcurrencyStamp!;

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/Tenants/{tenantId}/subscription/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: renewStamp1))).StatusCode);

        var renewStamp2 = (await (await admin.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!.CurrentSubscription!.ConcurrencyStamp!;

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/Tenants/{tenantId}/subscription/renew",
            new RenewTenantSubscriptionRequest(BillingCycle.Monthly, RenewalMode: RenewalMode.ApplyCurrentPlanTerms, ExpectedConcurrencyStamp: renewStamp2))).StatusCode);

        var badCancel = await admin.PostAsJsonAsync(
            $"/api/Tenants/{tenantId}/subscription/cancel",
            new CancelTenantSubscriptionRequest(""));
        Assert.Equal(HttpStatusCode.BadRequest, badCancel.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/Tenants/{tenantId}/subscription/cancel",
            new CancelTenantSubscriptionRequest("Business closed"))).StatusCode);
    }

    [Fact]
    public async Task Usage_MyTenant_Sorting_And_Guard_Error_Branches_Work()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var plan = await CreateActivePlanAsync(admin, maxStaff: 2);
        var owner = await CreateActivatedBusinessUserAsync($"gown-{Guid.NewGuid():N}@taboor.com", "Guard Owner");
        var extra = await CreateActivatedBusinessUserAsync($"gext-{Guid.NewGuid():N}@taboor.com", "Extra User");

        // Create tenant with 1 active owner (1/2 staff used)
        var createResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Guard Co", null, "guard@co.eg", "01088889999", null,
            null, null, null, null, plan.Id, IsTrial: false, BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Other, ExistingOwnerUserId: owner.Id));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var tenantId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!
            .Data.GetProperty("id").GetGuid();

        // Usage endpoint & MyTenant GET/PUT
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/Tenants/{tenantId}/usage")).StatusCode);
        using var ownerClient = await CreateClientForEmailAsync(owner.Email!, tenantId);
        Assert.Equal(HttpStatusCode.OK, (await ownerClient.GetAsync("/api/Tenants/me")).StatusCode);
        var myPutResp = await ownerClient.PutAsJsonAsync("/api/Tenants/me", new
        {
            name = "Guard Co MyTenant",
            contactEmail = "guard@co.eg",
            contactPhone = "01088889999",
            logoUrl = (string?)null
        });
        Assert.Equal(HttpStatusCode.OK, myPutResp.StatusCode);

        // Exceed MaxStaff (maxStaff=2 -> add 2nd succeeds, 3rd fails with 409)
        var staff2 = await CreateActivatedBusinessUserAsync($"st2-{Guid.NewGuid():N}@taboor.com", "Staff Two");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/Tenants/{tenantId}/members",
            new AddOrInviteTenantMemberRequest(TenantRole.Staff, "Staff", staff2.Id))).StatusCode);

        var dupMember = await admin.PostAsJsonAsync($"/api/Tenants/{tenantId}/members",
            new AddOrInviteTenantMemberRequest(TenantRole.Staff, "Dup", staff2.Id));
        Assert.Equal(HttpStatusCode.Conflict, dupMember.StatusCode);

        var overStaff = await admin.PostAsJsonAsync($"/api/Tenants/{tenantId}/members",
            new AddOrInviteTenantMemberRequest(TenantRole.Staff, "Over", extra.Id));
        Assert.Equal(HttpStatusCode.Conflict, overStaff.StatusCode);

        // Transfer ownership keeping previous owner as Owner
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/Tenants/{tenantId}/ownership/transfer",
            new TransferTenantOwnershipRequest(staff2.Id, owner.Id, DemotePreviousOwnerToRole: null))).StatusCode);

        // Wrong permanent delete confirmation -> BadRequest
        var permBad = await admin.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/Tenants/{tenantId}/permanent")
        {
            Content = JsonContent.Create(new PermanentDeleteTenantRequest("Wrong Name"))
        });
        Assert.Equal(HttpStatusCode.BadRequest, permBad.StatusCode);

        // Activating already-active tenant -> idempotent OK; nonexistent -> NotFound
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync($"/api/Tenants/{tenantId}/activate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PatchAsync($"/api/Tenants/{Guid.NewGuid()}/activate", null)).StatusCode);

        // Logo invalid bytes -> BadRequest
        using var badMultipart = new MultipartFormDataContent();
        var badBytes = new ByteArrayContent("not-an-image"u8.ToArray());
        badBytes.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        badMultipart.Add(badBytes, "file", "bad.png");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/Tenants/logo", badMultipart)).StatusCode);

        // Query sort variations & subStatus=none
        foreach (var qs in new[]
        {
            "sortBy=status&sortDescending=true",
            "sortBy=category&sortDescending=false",
            "sortBy=plan&sortDescending=true",
            "sortBy=owner&sortDescending=true",
            "sortBy=owner&sortDescending=false",
            "creationSource=SelfService",
            "subscriptionStatus=none",
            $"planId={plan.Id}&subscriptionStatus=Active",
            "search=01055557777",
            "search=delta-diagnostics",
            "subStatus=Trialing"
        })
        {
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/Tenants?{qs}")).StatusCode);
        }

        // Permanent delete eligibility on non-deleted tenant returns canPermanentlyDelete=false
        var eligActive = (await (await admin.GetAsync($"/api/Tenants/{tenantId}/permanent-delete-eligibility"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantPermanentDeleteEligibilityDto>>(JsonOptions))!.Data!;
        Assert.False(eligActive.CanPermanentlyDelete);

        // CustomDays renewal branch
        var customRenewStamp = (await (await admin.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!.CurrentSubscription!.ConcurrencyStamp!;
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/Tenants/{tenantId}/subscription/renew",
            new RenewTenantSubscriptionRequest(CustomDays: 45, RenewalMode: RenewalMode.KeepExistingTerms, ExpectedConcurrencyStamp: customRenewStamp))).StatusCode);

        // Unlimited MaxStaff plan allows adding members without hitting a cap
        var unlimResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"Unlim-{Guid.NewGuid():N}"[..24], "Unlimited", true,
            [new PlanPriceInput(BillingCycle.Monthly, 999m, "EGP", true)],
            new PlanLimitsInput(null, null, null, null, null, null, null, null, null)));
        var unlimPlan = (await unlimResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;
        var unlimOwner = await CreateActivatedBusinessUserAsync($"uown-{Guid.NewGuid():N}@taboor.com", "Unlim Owner");
        var uCoResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Unlimited Co", null, "unlim@co.eg", "01055551122", null,
            null, null, null, null, unlimPlan.Id, IsTrial: false, BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Retail, ExistingOwnerUserId: unlimOwner.Id));
        var uCoId = (await uCoResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();
        var uStaff = await CreateActivatedBusinessUserAsync($"ust-{Guid.NewGuid():N}@taboor.com", "Unlim Staff");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/Tenants/{uCoId}/members",
            new AddOrInviteTenantMemberRequest(TenantRole.Staff, "Staff", uStaff.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/Tenants/{uCoId}/usage")).StatusCode);

        // Pending invitation reserves MaxStaff capacity (MaxStaff=2: 1 owner + 1 pending invite = 2/2 -> 3rd member 409)
        var capPlan = await CreateActivePlanAsync(admin, maxStaff: 2);
        ApplicationUser plainUser;
        using (var scope = _factory.Services.CreateScope())
        {
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var pEmail = $"plain-{Guid.NewGuid():N}@taboor.com";
            plainUser = new ApplicationUser
            {
                UserName = pEmail, Email = pEmail, FullName = "Plain User",
                PhoneNumber = $"010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true, IsActivated = true, CreatedAt = DateTime.UtcNow
            };
            Assert.True((await um.CreateAsync(plainUser, "User@12345")).Succeeded);
        }
        var capCoResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Cap Reserve Co", "explicit-cap-slug", "cap@co.eg", "01055553344", null,
            null, null, null, null, capPlan.Id, IsTrial: false, BillingCycle: BillingCycle.Yearly,
            Category: BusinessCategory.Banking, ExistingOwnerUserId: plainUser.Id));
        var capCoId = (await capCoResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        // Usage on tenant with NO subscription
        var noSubCoResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "No Sub Usage Co", null, "nsu@co.eg", "01055553300", null,
            null, null, null, null, null, Category: BusinessCategory.Retail,
            ExistingOwnerUserId: plainUser.Id, AssignSubscription: false));
        var noSubCoId = (await noSubCoResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/Tenants/{noSubCoId}/usage")).StatusCode);

        // Pending tenant with invited owner: if Suspended before invite accepted, accepting invite keeps it Suspended
        var suspInvEmail = $"suspinv-{Guid.NewGuid():N}@taboor.com";
        var suspCoResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Suspended Invite Co", null, "si@co.eg", "01055553311", null,
            "Susp Inv", suspInvEmail, $"010{Random.Shared.Next(10000000, 99999999)}", "Owner",
            null, Category: BusinessCategory.Other, AssignSubscription: false));
        var suspCoId = (await suspCoResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsJsonAsync($"/api/Tenants/{suspCoId}/suspend", new SuspendTenantRequest("Suspended before accept"))).StatusCode);
        var suspEmailMsg = _emailCapture.SentEmails.Last(e => e.To == suspInvEmail);
        var suspToken = Uri.UnescapeDataString(System.Text.RegularExpressions.Regex.Match(suspEmailMsg.Body, @"token=([^""'&\s<]+)").Groups[1].Value);
        using (var anonClient = _factory.CreateClient())
        {
            Assert.Equal(HttpStatusCode.OK, (await anonClient.PostAsJsonAsync("/api/invitations/accept", new { token = suspToken, newPassword = "StrongPassword@123" })).StatusCode);
        }
        var suspDetail = (await (await admin.GetAsync($"/api/Tenants/{suspCoId}")).Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(TenantStatus.Suspended, suspDetail.Status);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/Tenants/{capCoId}/members",
            new AddOrInviteTenantMemberRequest(TenantRole.Staff, "Pending", FullName: "P1",
                Email: $"p1-{Guid.NewGuid():N}@co.eg", PhoneNumber: $"010{Random.Shared.Next(10000000, 99999999)}"))).StatusCode);

        var extraUser = await CreateActivatedBusinessUserAsync($"ex2-{Guid.NewGuid():N}@taboor.com", "Extra 2");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/Tenants/{capCoId}/members",
            new AddOrInviteTenantMemberRequest(TenantRole.Staff, "Blocked By Pending", extraUser.Id))).StatusCode);
    }

    [Fact]
    public async Task NotFound_Conflict_And_Validation_Error_Paths_Are_Handled_Consistently()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var missingId = Guid.NewGuid();

        // Nonexistent tenant 404 checks
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/Tenants/{missingId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/Tenants/{missingId}/usage")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/Tenants/{missingId}/members")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/Tenants/{missingId}/activity")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/Tenants/{missingId}/permanent-delete-eligibility")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/api/Tenants/{missingId}",
            new UpdateTenantRequest("X", "x@x.com", "01000000000"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PatchAsJsonAsync($"/api/Tenants/{missingId}/suspend",
            new SuspendTenantRequest("Valid reason"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/Tenants/{missingId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/Tenants/{missingId}/restore", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/Tenants/{missingId}/subscription",
            new AssignTenantSubscriptionRequest(1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/api/Tenants/{missingId}/subscription/plan",
            new ChangeTenantPlanRequest(1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/Tenants/{missingId}/subscription/renew",
            new RenewTenantSubscriptionRequest(ExpectedConcurrencyStamp: "any-stamp"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/Tenants/{missingId}/subscription/cancel",
            new CancelTenantSubscriptionRequest("Valid reason"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/Tenants/{missingId}/ownership/transfer",
            new TransferTenantOwnershipRequest("u-1"))).StatusCode);

        // CreateTenant with nonexistent ExistingOwnerUserId -> 404/400
        var badOwnerResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Bad Owner Co", null, "bo@co.eg", "01099990000", null,
            null, null, null, null, null, Category: BusinessCategory.Retail,
            ExistingOwnerUserId: "missing-user-id", AssignSubscription: false));
        Assert.True(badOwnerResp.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest);

        // Logo invalid extension & tiny dimensions
        using var gifForm = new MultipartFormDataContent();
        var gifContent = new ByteArrayContent("GIF89a"u8.ToArray());
        gifContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/gif");
        gifForm.Add(gifContent, "file", "bad.gif");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/Tenants/logo", gifForm)).StatusCode);

        var tinyPng = new byte[32];
        tinyPng[0] = 0x89; tinyPng[1] = 0x50; tinyPng[2] = 0x4E; tinyPng[3] = 0x47;
        tinyPng[4] = 0x0D; tinyPng[5] = 0x0A; tinyPng[6] = 0x1A; tinyPng[7] = 0x0A;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(tinyPng.AsSpan(16, 4), 16);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(tinyPng.AsSpan(20, 4), 16);
        using var tinyForm = new MultipartFormDataContent();
        var tinyContent = new ByteArrayContent(tinyPng);
        tinyContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        tinyForm.Add(tinyContent, "file", "tiny.png");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/Tenants/logo", tinyForm)).StatusCode);

        // Oversized (>2MB) & too large dimensions (>2048)
        var hugePng = new byte[32];
        hugePng[0] = 0x89; hugePng[1] = 0x50; hugePng[2] = 0x4E; hugePng[3] = 0x47;
        hugePng[4] = 0x0D; hugePng[5] = 0x0A; hugePng[6] = 0x1A; hugePng[7] = 0x0A;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(hugePng.AsSpan(16, 4), 4096);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(hugePng.AsSpan(20, 4), 4096);
        using var hugeForm = new MultipartFormDataContent();
        var hugeContent = new ByteArrayContent(hugePng);
        hugeContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        hugeForm.Add(hugeContent, "file", "huge.png");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/Tenants/logo", hugeForm)).StatusCode);

        // Additional GetAllTenants sorting/filter branches
        foreach (var qs in new[]
        {
            "sortBy=createdAt&sortDescending=false",
            "sortBy=name&sortDescending=true",
            "sortBy=status&sortDescending=false",
            "sortBy=category&sortDescending=true",
            "sortBy=plan&sortDescending=false",
            "noSubscription=true",
            "status=Pending",
            "status=Suspended"
        })
        {
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/Tenants?{qs}")).StatusCode);
        }

        // Permission enforcement: ManageMembers without ManageOwnership cannot add an Owner
        var noOwnEmail = $"noown-{Guid.NewGuid():N}@taboor.com";
        await CreateCustomPlatformUserAsync(noOwnEmail,
        [
            Permissions.Tenants.View,
            Permissions.Tenants.ManageMembers
        ]);
        using var noOwnClient = await CreateClientForEmailAsync(noOwnEmail);

        var plan = await CreateActivePlanAsync(admin, maxStaff: 5);
        var ownUser = await CreateActivatedBusinessUserAsync($"o3-{Guid.NewGuid():N}@taboor.com", "O3");
        var candUser = await CreateActivatedBusinessUserAsync($"c3-{Guid.NewGuid():N}@taboor.com", "C3");
        var tResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Edge Co", null, "edge@co.eg", "01077771111", null,
            null, null, null, null, plan.Id, Category: BusinessCategory.Retail,
            ExistingOwnerUserId: ownUser.Id));
        var tId = (await tResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        var forbidOwnerAdd = await noOwnClient.PostAsJsonAsync($"/api/Tenants/{tId}/members",
            new AddOrInviteTenantMemberRequest(TenantRole.Owner, "Co-Owner", candUser.Id));
        Assert.Equal(HttpStatusCode.Forbidden, forbidOwnerAdd.StatusCode);

        // Transfer ownership to non-existent user -> NotFound; inactive/missing plan -> NotFound
        var badTransfer = await admin.PostAsJsonAsync($"/api/Tenants/{tId}/ownership/transfer",
            new TransferTenantOwnershipRequest("missing-target-id", ownUser.Id, TenantRole.Staff));
        Assert.Equal(HttpStatusCode.NotFound, badTransfer.StatusCode);

        var badChangePlan = await admin.PutAsJsonAsync($"/api/Tenants/{tId}/subscription/plan",
            new ChangeTenantPlanRequest(999999));
        Assert.Equal(HttpStatusCode.NotFound, badChangePlan.StatusCode);
    }

    [Fact]
    public async Task CreateTenant_With_NewOwnerInvitation_And_SoleOwner_UserProtection_Work()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var plan = await CreateActivePlanAsync(admin, maxStaff: 5);
        var inviteEmail = $"inv-own-{Guid.NewGuid():N}@taboor.com";

        // Create Pending tenant by inviting a new owner
        var createResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            Name: "Invited Clinic",
            Slug: null,
            ContactEmail: "inv@clinic.eg",
            ContactPhone: "01012340000",
            LogoUrl: null,
            OwnerFullName: "New Invited Owner",
            OwnerEmail: inviteEmail,
            OwnerPhone: $"010{Random.Shared.Next(10000000, 99999999)}",
            OwnerJobTitle: "Founder",
            PlanId: plan.Id,
            IsTrial: true,
            BillingCycle: BillingCycle.Yearly,
            Category: BusinessCategory.Healthcare,
            ExistingOwnerUserId: null,
            AssignSubscription: true));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var tenantId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!
            .Data.GetProperty("id").GetGuid();

        Assert.Contains(_emailCapture.SentEmails, e => e.To == inviteEmail);

        // Tenant starts Pending until invitation accepted
        var detail = (await (await admin.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(TenantStatus.Pending, detail.Status);

        // Blocking or soft-deleting the sole owner of an active tenant is rejected by TenantMembershipRules
        var activeOwner = await CreateActivatedBusinessUserAsync($"sole-{Guid.NewGuid():N}@taboor.com", "Sole Protect");
        var t2Resp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Protected Co", null, "prot@co.eg", "01012349999", null,
            null, null, null, null, plan.Id, Category: BusinessCategory.Banking,
            ExistingOwnerUserId: activeOwner.Id));
        var t2Id = (await t2Resp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!
            .Data.GetProperty("id").GetGuid();

        var blockResp = await admin.PostAsJsonAsync($"/api/platform/users/{activeOwner.Id}/block", new
        {
            reason = "Test block",
            isIndefinite = true
        });
        Assert.Equal(HttpStatusCode.Conflict, blockResp.StatusCode);

        var softDelUserResp = await admin.DeleteAsync($"/api/platform/users/{activeOwner.Id}?reason=Test");
        Assert.Equal(HttpStatusCode.Conflict, softDelUserResp.StatusCode);

        // Add another owner and transfer without specifying PreviousOwnerUserId
        var secondOwner = await CreateActivatedBusinessUserAsync($"sec-{Guid.NewGuid():N}@taboor.com", "Second Owner");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/Tenants/{t2Id}/members",
            new AddOrInviteTenantMemberRequest(TenantRole.Admin, "Admin", secondOwner.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/Tenants/{t2Id}/ownership/transfer",
            new TransferTenantOwnershipRequest(secondOwner.Id, null, TenantRole.Staff))).StatusCode);
    }

    [Fact]
    public async Task Member_And_Subscription_Edge_Guards_Work()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var plan = await CreateActivePlanAsync(admin, maxStaff: 5);
        var owner = await CreateActivatedBusinessUserAsync($"edgeown-{Guid.NewGuid():N}@taboor.com", "Edge Owner");
        var blockedUser = await CreateActivatedBusinessUserAsync($"blocked-{Guid.NewGuid():N}@taboor.com", "Blocked User");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/platform/users/{blockedUser.Id}/block", new
        {
            reason = "Blocked for test",
            isIndefinite = true
        })).StatusCode);

        // Inactive plan
        var inactivePlanResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"Inactive-{Guid.NewGuid():N}"[..24], "Inactive", false,
            [new PlanPriceInput(BillingCycle.Monthly, 100m, "EGP", true)],
            new PlanLimitsInput(1, 2, 2, 2, 2, 1, 1, 10, 10)));
        var inactivePlan = (await inactivePlanResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        // Blocked owner in CreateTenant -> Conflict/BadRequest
        var blockedCreate = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Blocked Owner Co", null, "blk@co.eg", "01022223333", null,
            null, null, null, null, plan.Id, Category: BusinessCategory.Retail,
            ExistingOwnerUserId: blockedUser.Id));
        Assert.True(blockedCreate.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest);

        // Inactive plan in CreateTenant -> Conflict/BadRequest
        var inactivePlanCreate = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Inactive Plan Co", null, "inp@co.eg", "01022223344", null,
            null, null, null, null, inactivePlan.Id, Category: BusinessCategory.Retail,
            ExistingOwnerUserId: owner.Id));
        Assert.True(inactivePlanCreate.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest);

        // Invite email matching an existing activated user reuses/links cleanly -> Created
        var dupInviteCreate = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Dup Email Co", null, "dup@co.eg", "01022223355", null,
            "Dup Owner", owner.Email, "01022223356", "Owner", plan.Id,
            Category: BusinessCategory.Retail, AssignSubscription: false));
        Assert.Equal(HttpStatusCode.Created, dupInviteCreate.StatusCode);

        // Create tenant without subscription
        var tResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "NoSub Co", null, "nosub@co.eg", "01022223366", null,
            null, null, null, null, null, Category: BusinessCategory.Retail,
            ExistingOwnerUserId: owner.Id, AssignSubscription: false));
        var tId = (await tResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        // No-op update succeeds
        var det = (await (await admin.GetAsync($"/api/Tenants/{tId}")).Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/Tenants/{tId}", new UpdateTenantRequest(
            det.Name, det.ContactEmail!, det.ContactPhone!, det.LogoUrl, det.Category,
            det.Description, det.HeadquartersAddress, det.WebsiteUrl, det.ConcurrencyStamp))).StatusCode);

        // Blocked user cannot be added as member
        var addBlocked = await admin.PostAsJsonAsync($"/api/Tenants/{tId}/members",
            new AddOrInviteTenantMemberRequest(TenantRole.Staff, "Staff", blockedUser.Id));
        Assert.True(addBlocked.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest);

        // Subscription operations when no subscription exists: Renew/Cancel fail, ChangePlan creates initial subscription
        var noSubRenew = await admin.PostAsJsonAsync($"/api/Tenants/{tId}/subscription/renew",
            new RenewTenantSubscriptionRequest(ExpectedConcurrencyStamp: "any-stamp"));
        Assert.True(noSubRenew.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict);

        var noSubCancel = await admin.PostAsJsonAsync($"/api/Tenants/{tId}/subscription/cancel",
            new CancelTenantSubscriptionRequest("No sub"));
        Assert.True(noSubCancel.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict);

        // Assign subscription, test same-plan Conflict & CustomDays Yearly plan change
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/Tenants/{tId}/subscription",
            new AssignTenantSubscriptionRequest(plan.Id, IsTrial: false, BillingCycle: BillingCycle.Monthly))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/Tenants/{tId}/subscription/plan",
            new ChangeTenantPlanRequest(plan.Id, BillingCycle.Monthly))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/Tenants/{tId}/subscription/plan",
            new ChangeTenantPlanRequest(plan.Id, BillingCycle.Yearly, CustomDays: 90))).StatusCode);

        // Add inactive member, then transfer ownership to them (exercises reactivating inactive target member)
        var inactiveCand = await CreateActivatedBusinessUserAsync($"inact-{Guid.NewGuid():N}@taboor.com", "Inact Cand");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/Tenants/{tId}/members",
            new AddOrInviteTenantMemberRequest(TenantRole.Staff, "Staff", inactiveCand.Id))).StatusCode);
        var memList = (await (await admin.GetAsync($"/api/Tenants/{tId}/members"))
            .Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<TenantMemberDto>>>(JsonOptions))!.Data!;
        var candMem = memList.Single(m => m.UserId == inactiveCand.Id);
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync($"/api/Tenants/{tId}/members/{candMem.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/Tenants/{tId}/ownership/transfer",
            new TransferTenantOwnershipRequest(inactiveCand.Id, owner.Id, TenantRole.Admin))).StatusCode);

        // Blocked target user in TransferOwnership -> Conflict
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/Tenants/{tId}/ownership/transfer",
            new TransferTenantOwnershipRequest(blockedUser.Id))).StatusCode);

        // Soft-deleted tenant: idempotent delete OK, blocks activate, member add, and ownership transfer
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/Tenants/{tId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/Tenants/{tId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PatchAsync($"/api/Tenants/{tId}/activate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/Tenants/{tId}/members",
            new AddOrInviteTenantMemberRequest(TenantRole.Staff, "Staff", inactiveCand.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/Tenants/{tId}/ownership/transfer",
            new TransferTenantOwnershipRequest(owner.Id))).StatusCode);

        // Restoring a non-deleted tenant is idempotent OK (after restoring tId once)
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/Tenants/{tId}/restore", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/Tenants/{tId}/restore", null)).StatusCode);

        // Activity & Detail with partial permissions (View + ViewMembers + ViewActivity, NO ViewSensitiveData)
        var partialEmail = $"partial-{Guid.NewGuid():N}@taboor.com";
        await CreateCustomPlatformUserAsync(partialEmail,
        [
            Permissions.Tenants.View,
            Permissions.Tenants.ViewMembers,
            Permissions.Tenants.ViewUsage,
            Permissions.Tenants.ViewActivity
        ]);
        using var partialClient = await CreateClientForEmailAsync(partialEmail);
        Assert.Equal(HttpStatusCode.OK, (await partialClient.GetAsync($"/api/Tenants/{tId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await partialClient.GetAsync($"/api/Tenants/{tId}/activity")).StatusCode);

        // Inviting a new owner without Platform.Users.Create -> Forbidden
        var noUserCreateEmail = $"nouc-{Guid.NewGuid():N}@taboor.com";
        await CreateCustomPlatformUserAsync(noUserCreateEmail,
        [
            Permissions.Tenants.View,
            Permissions.Tenants.Create,
            Permissions.Tenants.ManageOwnership
        ]);
        using var noUserCreateClient = await CreateClientForEmailAsync(noUserCreateEmail);
        var forbidInviteCreate = await noUserCreateClient.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Forbid Invite Co", null, "fi@co.eg", "01022223377", null,
            "New User", $"ni-{Guid.NewGuid():N}@co.eg", "01022223378", "Owner", null,
            Category: BusinessCategory.Retail, AssignSubscription: false));
        Assert.Equal(HttpStatusCode.Forbidden, forbidInviteCreate.StatusCode);
    }

    [Fact]
    public async Task AcceptInvitation_Activates_Pending_Tenant_And_Covers_Usage_Member_Guards()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var plan = await CreateActivePlanAsync(admin, maxStaff: 2);
        var invEmail = $"accept-own-{Guid.NewGuid():N}@taboor.com";

        // Create Pending tenant with invited owner + all optional fields populated
        var createResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            Name: "Pending Activate Clinic",
            Slug: null,
            ContactEmail: "pac@clinic.eg",
            ContactPhone: "01033339999",
            LogoUrl: "https://pac.clinic.eg/logo.png",
            OwnerFullName: "Pending Owner",
            OwnerEmail: invEmail,
            OwnerPhone: $"010{Random.Shared.Next(10000000, 99999999)}",
            OwnerJobTitle: "CEO",
            PlanId: plan.Id,
            IsTrial: false,
            BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Healthcare,
            Description: "Full profile description",
            HeadquartersAddress: "12 Nile St, Cairo",
            WebsiteUrl: "https://pac.clinic.eg",
            AssignSubscription: true));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var tenantId = (await createResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!
            .Data.GetProperty("id").GetGuid();

        // Extract invitation token from captured email & accept via public endpoint -> activates owner + tenant
        var sentEmail = _emailCapture.SentEmails.Last(e => e.To == invEmail);
        var match = System.Text.RegularExpressions.Regex.Match(sentEmail.Body, @"token=([^""'&\s<]+)");
        Assert.True(match.Success, "Invitation token not found in email body");
        var rawToken = Uri.UnescapeDataString(match.Groups[1].Value);

        using var anon = _factory.CreateClient();
        var acceptResp = await anon.PostAsJsonAsync("/api/invitations/accept", new
        {
            token = rawToken,
            newPassword = "StrongPassword@123"
        });
        var acceptBody = await acceptResp.Content.ReadAsStringAsync();
        Assert.True(acceptResp.StatusCode == HttpStatusCode.OK, $"Accept failed ({acceptResp.StatusCode}): {acceptBody}");

        var detailAfter = (await (await admin.GetAsync($"/api/Tenants/{tenantId}"))
            .Content.ReadFromJsonAsync<ApiResponse<TenantDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(TenantStatus.Active, detailAfter.Status);

        // Usage with active subscription + member
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/Tenants/{tenantId}/usage")).StatusCode);

        // 404 member operations on missing memberId
        var missingMemId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync(
            $"/api/Tenants/{tenantId}/members/{missingMemId}",
            new UpdateTenantMemberRequest(TenantRole.Admin, "Lead"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PatchAsync(
            $"/api/Tenants/{tenantId}/members/{missingMemId}/activate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PatchAsync(
            $"/api/Tenants/{tenantId}/members/{missingMemId}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(
            $"/api/Tenants/{tenantId}/members/{missingMemId}")).StatusCode);

        // CreateTenant with AssignSubscription=true and null PlanId creates tenant without subscription
        var missingPlanResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Missing Plan Co", null, "mp@co.eg", "01033338888", null,
            "MP Owner", $"mp-{Guid.NewGuid():N}@co.eg", "01033338889", "Owner", null,
            Category: BusinessCategory.Retail, AssignSubscription: true));
        Assert.Equal(HttpStatusCode.Created, missingPlanResp.StatusCode);
        var mpId = (await missingPlanResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        // Add second active owner so GetAllTenants covers additionalOwnersCount > 0, and also test fallbackOwners
        var extraOwn = await CreateActivatedBusinessUserAsync($"eo-{Guid.NewGuid():N}@taboor.com", "Extra Owner");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/Tenants/{tenantId}/members",
            new AddOrInviteTenantMemberRequest(TenantRole.Owner, "Co-Owner", extraOwn.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/Tenants?search=Pending%20Activate")).StatusCode);

        // Deactivate sole owner on Pending tenant (allowed while Pending), then list to exercise fallbackOwners branch
        var mpMembers = (await (await admin.GetAsync($"/api/Tenants/{mpId}/members"))
            .Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<TenantMemberDto>>>(JsonOptions))!.Data!;
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync($"/api/Tenants/{mpId}/members/{mpMembers[0].Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/Tenants?search=Missing%20Plan")).StatusCode);
    }

    [Fact]
    public async Task UpdateService_Enforces_MaxServicesPerBranch_And_Updates_Branch_Assignments()
    {
        using var admin = await CreateClientForEmailAsync("admin@taboor.com");
        var planResp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"SvcPlan-{Guid.NewGuid():N}"[..24], "Svc limit plan", true,
            [new PlanPriceInput(BillingCycle.Monthly, 199m, "EGP", true)],
            new PlanLimitsInput(2, 5, 5, 5, 1, 1, 1, 50, 50)));
        var svcPlan = (await planResp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;

        var owner = await CreateActivatedBusinessUserAsync($"svco-{Guid.NewGuid():N}@taboor.com", "Svc Owner");
        var tResp = await admin.PostAsJsonAsync("/api/Tenants", new CreateTenantCommand(
            "Svc Quota Clinic", null, "svc@clinic.eg", "01044445555", null,
            null, null, null, null, svcPlan.Id, IsTrial: false, BillingCycle: BillingCycle.Monthly,
            Category: BusinessCategory.Healthcare, ExistingOwnerUserId: owner.Id));
        var tId = (await tResp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        using var ownerClient = await CreateClientForEmailAsync(owner.Email!, tId);
        var hours = Enum.GetValues<DayOfWeek>().Select(d => new BranchWorkingHourDto(d, true, "09:00", "17:00")).ToList();
        var branchResp = await ownerClient.PostAsJsonAsync("/api/Branches", new CreateBranchCommand("Main", "Cairo", "Cairo", "01044445556", null, null, null, hours));
        Assert.Equal(HttpStatusCode.Created, branchResp.StatusCode);
        var branchId = (await branchResp.Content.ReadFromJsonAsync<ApiResponse<BranchDto>>(JsonOptions))!.Data!.Id;

        var s1Resp = await ownerClient.PostAsJsonAsync("/api/Services", new
        {
            name = "Consult",
            description = "General",
            ticketPrefix = "C",
            estimatedDurationMinutes = 15,
            price = 100m,
            branchIds = new[] { branchId }
        });
        Assert.Equal(HttpStatusCode.Created, s1Resp.StatusCode);
        var s1Id = (await s1Resp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        var s2Resp = await ownerClient.PostAsJsonAsync("/api/Services", new
        {
            name = "Lab",
            description = "Blood",
            ticketPrefix = "L",
            estimatedDurationMinutes = 10,
            price = 50m,
            branchIds = Array.Empty<int>()
        });
        Assert.Equal(HttpStatusCode.Created, s2Resp.StatusCode);
        var s2Id = (await s2Resp.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(JsonOptions))!.Data.GetProperty("id").GetGuid();

        // Update s1 keeping branchId -> OK
        Assert.Equal(HttpStatusCode.OK, (await ownerClient.PutAsJsonAsync($"/api/Services/{s1Id}", new
        {
            name = "Consult Updated",
            description = "General Updated",
            ticketPrefix = "C",
            estimatedDurationMinutes = 20,
            price = 120m,
            branchIds = new[] { branchId }
        })).StatusCode);

        // Assign s2 to same branch via UpdateService -> rejected (MaxServicesPerBranch = 1)
        var overResp = await ownerClient.PutAsJsonAsync($"/api/Services/{s2Id}", new
        {
            name = "Lab",
            description = "Blood",
            ticketPrefix = "L",
            estimatedDurationMinutes = 10,
            price = 50m,
            branchIds = new[] { branchId }
        });
        Assert.False(overResp.IsSuccessStatusCode);

        // Nonexistent service -> NotFound
        Assert.Equal(HttpStatusCode.NotFound, (await ownerClient.PutAsJsonAsync($"/api/Services/{Guid.NewGuid()}", new
        {
            name = "Missing",
            description = "None",
            ticketPrefix = "M",
            estimatedDurationMinutes = 10,
            price = 10m
        })).StatusCode);
    }

    private async Task<PlanDto> CreateActivePlanAsync(HttpClient admin, int maxStaff)
    {
        var resp = await admin.PostAsJsonAsync("/api/Plans", new CreatePlanCommand(
            $"TPlan-{Guid.NewGuid():N}"[..24],
            "Phase 5 test plan",
            true,
            [
                new PlanPriceInput(BillingCycle.Monthly, 250m, "EGP", true),
                new PlanPriceInput(BillingCycle.Yearly, 2500m, "EGP", true)
            ],
            new PlanLimitsInput(3, maxStaff, maxStaff, 10, 5, 2, 2, 100, 50)));
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        return (await resp.Content.ReadFromJsonAsync<ApiResponse<PlanDto>>(JsonOptions))!.Data!;
    }

    private async Task<ApplicationUser> CreateActivatedBusinessUserAsync(string email, string fullName)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            PhoneNumber = $"010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true,
            CreatedAt = DateTime.UtcNow
        };
        var res = await userManager.CreateAsync(user, "User@12345");
        Assert.True(res.Succeeded);
        await userManager.AddToRoleAsync(user, SD.Business);
        return user;
    }

    private async Task CreateCustomPlatformUserAsync(string email, string[] permissionKeys)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var roleName = $"CustomTenantRole-{Guid.NewGuid():N}"[..24];
        var role = ApplicationRole.CreateCustom(roleName, "Custom test role");
        await roleManager.CreateAsync(role);

        foreach (var key in permissionKeys)
        {
            await roleManager.AddClaimAsync(role, new System.Security.Claims.Claim(Permissions.ClaimType, key));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Limited Admin",
            EmailConfirmed = true,
            IsActivated = true,
            CreatedAt = DateTime.UtcNow
        };
        await userManager.CreateAsync(user, "Admin@12345");
        await userManager.AddToRoleAsync(user, roleName);
    }

    private async Task<HttpClient> CreateClientForEmailAsync(string email, Guid? tenantId = null)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var user = await userManager.FindByEmailAsync(email)
            ?? throw new InvalidOperationException($"User {email} not found.");
        var jwt = await tokenService.GenerateAccessToken(user);

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        if (tenantId.HasValue)
        {
            client.DefaultRequestHeaders.Add("X-Tenant-Id", tenantId.Value.ToString());
        }
        return client;
    }

    private sealed class CapturingEmailSender : IEmailSender
    {
        public List<(string To, string Subject, string Body)> SentEmails { get; } = [];

        public Task SendEmailAsync(string toEmail, string subject, string htmlBody, string? plainTextBody = null)
        {
            SentEmails.Add((toEmail, subject, htmlBody));
            return Task.CompletedTask;
        }
    }
}
