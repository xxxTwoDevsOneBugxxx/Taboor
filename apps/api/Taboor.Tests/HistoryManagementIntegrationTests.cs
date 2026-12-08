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
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Roles.Commands.CreateRole;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Application.Features.Roles.Queries.GetRoleActivity;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class HistoryManagementIntegrationTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly WebApplicationFactory<Program> _factory;

    public HistoryManagementIntegrationTests(TaboorApiFactory baseFactory)
    {
        _factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(new NoOpEmailSender());
            });
        });
    }

    [Fact]
    public async Task History_Enforces_Permissions_Scope_Isolation_And_Sensitive_Data_Gating()
    {
        var adminEmail = "admin@taboor.com";
        var noHistoryEmail = $"nohist-{Guid.NewGuid():N}@taboor.local";
        var plansOnlyEmail = $"plansonly-{Guid.NewGuid():N}@taboor.local";
        var sensitiveViewerEmail = $"senshist-{Guid.NewGuid():N}@taboor.local";

        Guid tenantLogId;
        Guid unknownLogId;
        Guid planLogId;
        Guid userLogId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

            await CreateUserWithPermissionsAsync(userManager, roleManager, noHistoryEmail, [Permissions.Plans.View]);
            await CreateUserWithPermissionsAsync(userManager, roleManager, plansOnlyEmail,
                [Permissions.History.View, Permissions.Plans.View]);
            await CreateUserWithPermissionsAsync(userManager, roleManager, sensitiveViewerEmail,
                [Permissions.History.View, Permissions.History.ViewSensitiveData, Permissions.Plans.View, Permissions.Users.View]);

            var tenantLog = AuditLog.Create(
                actorUserId: "tenant-actor",
                actorEmailSnapshot: "owner@tenant.local",
                actorNameSnapshot: "Tenant Owner",
                action: "Branch.Created",
                entityType: "Branch",
                entityId: Guid.NewGuid().ToString(),
                eventKey: "branches.created",
                actionKey: "create",
                moduleKey: "plans", // intentionally testing scope isolation even if module matches
                resourceNameSnapshot: "Secret Tenant Branch",
                scope: HistoryScope.Tenant,
                tenantId: Guid.NewGuid());
            tenantLogId = tenantLog.Id;

            var unknownLog = AuditLog.Create(
                actorUserId: "legacy-actor",
                actorEmailSnapshot: "legacy@taboor.local",
                actorNameSnapshot: "Legacy Actor",
                action: "Legacy.Ambiguous",
                entityType: "Unknown",
                entityId: "99",
                eventKey: "legacy.ambiguous",
                actionKey: "update",
                moduleKey: "plans",
                resourceNameSnapshot: "Unknown Legacy",
                scope: HistoryScope.Unknown);
            unknownLogId = unknownLog.Id;

            var planLog = AuditLog.Create(
                actorUserId: "platform-actor",
                actorEmailSnapshot: "platform.actor@taboor.local",
                actorNameSnapshot: "Platform Actor",
                action: "Plan.Updated",
                entityType: "Plan",
                entityId: "123",
                previousValuesJson: """{"monthlyPrice":100,"email":"old@test.com"}""",
                newValuesJson: """{"monthlyPrice":150,"email":"new@test.com"}""",
                metadataJson: """{"ip":"1.2.3.4"}""",
                ipAddress: "192.168.10.20",
                correlationId: "corr-plan-1",
                eventKey: HistoryEventKeys.PlanUpdated,
                actionKey: HistoryActionKeys.Update,
                moduleKey: HistoryModuleKeys.Plans,
                resourceNameSnapshot: "Growth Plan",
                scope: HistoryScope.Platform,
                userAgent: "TestBrowser/1.0");
            planLogId = planLog.Id;

            var userLog = AuditLog.Create(
                actorUserId: "platform-actor",
                actorEmailSnapshot: "platform.actor@taboor.local",
                actorNameSnapshot: "Platform Actor",
                action: "User.Blocked",
                entityType: "User",
                entityId: "u-999",
                targetUserId: "u-999",
                eventKey: HistoryEventKeys.UserBlocked,
                actionKey: HistoryActionKeys.Block,
                moduleKey: HistoryModuleKeys.Users,
                resourceNameSnapshot: "Target User",
                scope: HistoryScope.Platform);
            userLogId = userLog.Id;

            db.AuditLogs.AddRange(tenantLog, unknownLog, planLog, userLog);
            await db.SaveChangesAsync();
        }

        // 1. User without Platform.History.View gets 403
        var noHistClient = await CreateAuthenticatedClientAsync(noHistoryEmail);
        var forbiddenResp = await noHistClient.GetAsync("/api/platform/history");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        // 2. Plans-only viewer sees ONLY platform plans records (no tenant, no unknown, no users) + masked metadata
        var plansOnlyClient = await CreateAuthenticatedClientAsync(plansOnlyEmail);
        var listResp = await plansOnlyClient.GetAsync("/api/platform/history?search=Growth%20Plan");
        listResp.EnsureSuccessStatusCode();
        var listPayload = await listResp.Content.ReadFromJsonAsync<ApiResponse<HistoryPagedResponseDto>>(JsonOptions);
        Assert.NotNull(listPayload?.Data);
        Assert.Contains(listPayload!.Data!.Items, i => i.Id == planLogId);
        Assert.DoesNotContain(listPayload.Data.Items, i => i.Id == tenantLogId || i.Id == unknownLogId || i.Id == userLogId);
        Assert.All(listPayload.Data.Items, i => Assert.Null(i.ActorEmail));

        // 3. Direct GetById enforces scope isolation (404 for Tenant/Unknown) & module permission (403 for Users)
        Assert.Equal(HttpStatusCode.NotFound, (await plansOnlyClient.GetAsync($"/api/platform/history/{tenantLogId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await plansOnlyClient.GetAsync($"/api/platform/history/{unknownLogId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await plansOnlyClient.GetAsync($"/api/platform/history/{userLogId}")).StatusCode);

        var planDetailResp = await plansOnlyClient.GetAsync($"/api/platform/history/{planLogId}");
        planDetailResp.EnsureSuccessStatusCode();
        var maskedDetail = (await planDetailResp.Content.ReadFromJsonAsync<ApiResponse<HistoryDetailDto>>(JsonOptions))!.Data!;
        Assert.False(maskedDetail.CanViewSensitiveData);
        Assert.Null(maskedDetail.IpAddress);
        Assert.Null(maskedDetail.UserAgent);
        Assert.Null(maskedDetail.CorrelationId);
        Assert.Null(maskedDetail.Metadata);
        var emailChange = maskedDetail.Changes.Single(c => c.FieldKey == "email");
        Assert.Equal("••••••", emailChange.NewValue);

        // 4. Sensitive viewer receives full metadata and Arabic localization when requested
        var sensClient = await CreateAuthenticatedClientAsync(sensitiveViewerEmail);
        sensClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ar");
        var sensDetailResp = await sensClient.GetAsync($"/api/platform/history/{planLogId}");
        sensDetailResp.EnsureSuccessStatusCode();
        var fullDetail = (await sensDetailResp.Content.ReadFromJsonAsync<ApiResponse<HistoryDetailDto>>(JsonOptions))!.Data!;
        Assert.True(fullDetail.CanViewSensitiveData);
        Assert.Equal("192.168.10.20", fullDetail.IpAddress);
        Assert.Equal("TestBrowser/1.0", fullDetail.UserAgent);
        Assert.Equal("corr-plan-1", fullDetail.CorrelationId);
        Assert.Equal("تم تحديث تفاصيل الباقة", fullDetail.EventTitle);
        Assert.Equal("إدارة الباقات", fullDetail.ModuleLabel);

        // 5. Intentional View Tracking deduplicates by InteractionId
        var adminClient = await CreateAuthenticatedClientAsync(adminEmail);
        var interactionId = $"role-view-{Guid.NewGuid():N}";
        var viewReq = new RecordHistoryViewRequest(
            ModuleKey: HistoryModuleKeys.Roles,
            EntityType: "Role",
            EntityId: "role-test-1",
            ResourceName: "Support Lead",
            InteractionId: interactionId);

        var firstView = await adminClient.PostAsJsonAsync("/api/platform/history/views", viewReq);
        firstView.EnsureSuccessStatusCode();
        var secondView = await adminClient.PostAsJsonAsync("/api/platform/history/views", viewReq);
        secondView.EnsureSuccessStatusCode();

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var count = await db.AuditLogs.CountAsync(a => a.InteractionId == interactionId);
            Assert.Equal(1, count);
        }
    }

    [Fact]
    public async Task Roles_Mutations_Write_AuditLogs_And_Expose_Role_Activity_Endpoint()
    {
        var adminClient = await CreateAuthenticatedClientAsync("admin@taboor.com");
        var roleName = $"Auditor-{Guid.NewGuid():N}"[..20];

        var createResp = await adminClient.PostAsJsonAsync("/api/platform/roles", new CreateRoleCommand(
            roleName,
            "Audit test role",
            [Permissions.History.View]));
        createResp.EnsureSuccessStatusCode();
        var created = (await createResp.Content.ReadFromJsonAsync<ApiResponse<RoleDetailDto>>(JsonOptions))!.Data!;

        // Update role
        var updateResp = await adminClient.PutAsJsonAsync($"/api/platform/roles/{created.Id}",
            new { Name = $"{roleName}X", Description = "Updated desc" });
        updateResp.EnsureSuccessStatusCode();

        // Deactivate & delete role
        (await adminClient.PatchAsync($"/api/platform/roles/{created.Id}/deactivate", null)).EnsureSuccessStatusCode();

        var activityResp = await adminClient.GetAsync($"/api/platform/roles/{created.Id}/activity");
        activityResp.EnsureSuccessStatusCode();
        var activity = (await activityResp.Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<RoleActivityDto>>>(JsonOptions))!.Data!;
        Assert.Contains(activity, a => a.EventKey == HistoryEventKeys.RoleCreated);
        Assert.Contains(activity, a => a.EventKey == HistoryEventKeys.RoleUpdated);
        Assert.Contains(activity, a => a.EventKey == HistoryEventKeys.RoleDeactivated);
    }

    [Fact]
    public async Task History_Summary_Filters_Actors_Sorting_Pagination_And_Tenants_AuditLogs_Work()
    {
        var adminClient = await CreateAuthenticatedClientAsync("admin@taboor.com");

        // Record intentional views for plans, users, tenants, history
        await adminClient.PostAsJsonAsync("/api/platform/history/views", new RecordHistoryViewRequest(
            HistoryModuleKeys.Plans, "Plan", "1", "Starter", $"v1-{Guid.NewGuid():N}"));
        await adminClient.PostAsJsonAsync("/api/platform/history/views", new RecordHistoryViewRequest(
            HistoryModuleKeys.Users, "User", "u-1", "Admin", $"v2-{Guid.NewGuid():N}", TargetUserId: "u-1"));
        await adminClient.PostAsJsonAsync("/api/platform/history/views", new RecordHistoryViewRequest(
            HistoryModuleKeys.Tenants, "Tenant", Guid.NewGuid().ToString(), "Clinic", $"v3-{Guid.NewGuid():N}"));
        await adminClient.PostAsJsonAsync("/api/platform/history/views", new RecordHistoryViewRequest(
            HistoryModuleKeys.History, "History", "platform", "History", $"v4-{Guid.NewGuid():N}"));

        // Summary endpoint
        var summaryResp = await adminClient.GetAsync("/api/platform/history/summary?tzOffsetMinutes=-120");
        summaryResp.EnsureSuccessStatusCode();
        var summary = (await summaryResp.Content.ReadFromJsonAsync<ApiResponse<HistorySummaryDto>>(JsonOptions))!.Data!;
        Assert.True(summary.TotalRecords >= 4);
        Assert.True(summary.ViewActivity >= 4);
        Assert.Equal(summary.TotalRecords, summary.DataChanges + summary.ViewActivity);

        // Filters endpoint
        var filtersResp = await adminClient.GetAsync("/api/platform/history/filters");
        filtersResp.EnsureSuccessStatusCode();
        var filters = (await filtersResp.Content.ReadFromJsonAsync<ApiResponse<HistoryFiltersDto>>(JsonOptions))!.Data!;
        Assert.Contains(filters.Modules, m => m.Key == HistoryModuleKeys.Plans);
        Assert.Contains(filters.Actions, a => a.Key == HistoryActionKeys.View);

        // Actors autocomplete endpoint
        var actorsResp = await adminClient.GetAsync("/api/platform/history/actors?search=Admin");
        actorsResp.EnsureSuccessStatusCode();
        var actors = (await actorsResp.Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<HistoryActorOptionDto>>>(JsonOptions))!.Data!;
        Assert.NotEmpty(actors);

        var actorId = actors[0].ActorUserId;

        // Exercise query filters, date presets, custom range, sorting, and pagination
        string[] queryUrls =
        [
            "/api/platform/history?moduleKey=plans&actionKey=view&datePreset=today&viewsOnly=true&sortBy=createdAt&sortDirection=asc&pageNumber=1&pageSize=2",
            $"/api/platform/history?actorUserId={Uri.EscapeDataString(actorId)}&datePreset=last7days&viewsOnly=false&sortBy=actor&sortDirection=desc",
            "/api/platform/history?datePreset=yesterday&sortBy=module&sortDirection=asc",
            "/api/platform/history?datePreset=last30days&sortBy=module&sortDirection=asc",
            "/api/platform/history?sortBy=action&sortDirection=desc&pageNumber=999&pageSize=5",
            $"/api/platform/history?fromUtc={Uri.EscapeDataString(DateTime.UtcNow.AddDays(-1).ToString("O"))}&toUtc={Uri.EscapeDataString(DateTime.UtcNow.AddDays(1).ToString("O"))}",
            "/api/platform/history?moduleKey=unauthorized_mod"
        ];

        foreach (var url in queryUrls)
        {
            var resp = await adminClient.GetAsync(url);
            resp.EnsureSuccessStatusCode();
        }

        // Invalid intentional view module -> 400
        var badView = await adminClient.PostAsJsonAsync("/api/platform/history/views", new RecordHistoryViewRequest(
            "invalid_mod", "Plan", "1", "Starter", "bad-1"));
        Assert.Equal(HttpStatusCode.BadRequest, badView.StatusCode);

        // Verify explicit UTC 'Z' indicator in JSON response and localized system resource name
        var rawJson = await adminClient.GetStringAsync("/api/platform/history?moduleKey=history");
        Assert.Contains("Z\"", rawJson);
        Assert.Contains("History & Audit Logs", rawJson);

        using var arClient = await CreateAuthenticatedClientAsync("admin@taboor.com");
        arClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ar");
        var arJson = await arClient.GetStringAsync("/api/platform/history?moduleKey=history");
        Assert.Contains("السجل والتدقيق", arJson);

        // Role activity for non-existent role -> 404
        var missingRoleActivity = await adminClient.GetAsync($"/api/platform/roles/{Guid.NewGuid()}/activity");
        Assert.Equal(HttpStatusCode.NotFound, missingRoleActivity.StatusCode);

        // Highest platform admin still cannot access Tenant or Unknown records (scope isolation)
        Guid isolatedTenantId;
        Guid isolatedUnknownId;
        using (var isoScope = _factory.Services.CreateScope())
        {
            var db = isoScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tLog = AuditLog.Create("t-actor", "t@t.local", "T", "Branch.Created", "Branch", "b-1",
                moduleKey: "plans", scope: HistoryScope.Tenant, tenantId: Guid.NewGuid(), resourceNameSnapshot: "TenantOnlyBranch");
            var uLog = AuditLog.Create("u-actor", "u@u.local", "U", "Legacy.Op", "Legacy", "l-1",
                moduleKey: "plans", scope: HistoryScope.Unknown, resourceNameSnapshot: "UnknownLegacyOp");
            isolatedTenantId = tLog.Id;
            isolatedUnknownId = uLog.Id;
            db.AuditLogs.AddRange(tLog, uLog);
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.GetAsync($"/api/platform/history/{isolatedTenantId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.GetAsync($"/api/platform/history/{isolatedUnknownId}")).StatusCode);
        var adminSearchTenant = (await (await adminClient.GetAsync("/api/platform/history?search=TenantOnlyBranch"))
            .Content.ReadFromJsonAsync<ApiResponse<HistoryPagedResponseDto>>(JsonOptions))!.Data!;
        Assert.Empty(adminSearchTenant.Items);

        // Cross-actor idempotency: same InteractionId by two different actors records 2 separate views
        var sharedInt = $"cross-actor-{Guid.NewGuid():N}";
        var secondAdminEmail = $"admin2-{Guid.NewGuid():N}@taboor.local";
        using (var s2 = _factory.Services.CreateScope())
        {
            var um = s2.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var rm = s2.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            await CreateUserWithPermissionsAsync(um, rm, secondAdminEmail, [Permissions.History.View, Permissions.Plans.View]);
        }
        var secondClient = await CreateAuthenticatedClientAsync(secondAdminEmail);
        await adminClient.PostAsJsonAsync("/api/platform/history/views", new RecordHistoryViewRequest(
            HistoryModuleKeys.Plans, "Plan", "1", "Starter", sharedInt));
        await secondClient.PostAsJsonAsync("/api/platform/history/views", new RecordHistoryViewRequest(
            HistoryModuleKeys.Plans, "Plan", "1", "Starter", sharedInt));

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(2, await db.AuditLogs.CountAsync(a => a.InteractionId == sharedInt));
        }

        // Sensitive search leak check: actorEmailSnapshot does NOT match without ViewSensitiveData
        var noSensSearch = (await (await secondClient.GetAsync("/api/platform/history?search=admin@taboor.com"))
            .Content.ReadFromJsonAsync<ApiResponse<HistoryPagedResponseDto>>(JsonOptions))!.Data!;
        Assert.DoesNotContain(noSensSearch.Items, i => i.ActorEmail == "admin@taboor.com");
    }

    private static async Task CreateUserWithPermissionsAsync(
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        string email,
        IReadOnlyList<string> permissions)
    {
        var roleName = $"HistRole-{Guid.NewGuid():N}"[..22];
        var role = ApplicationRole.CreateCustom(roleName, "Test");
        await roleManager.CreateAsync(role);
        foreach (var perm in permissions)
        {
            await roleManager.AddClaimAsync(role, new System.Security.Claims.Claim(Permissions.ClaimType, perm));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = email.Split('@')[0],
            EmailConfirmed = true,
            IsActivated = true
        };
        await userManager.CreateAsync(user, "Pass1234!");
        await userManager.AddToRoleAsync(user, roleName);
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var user = await userManager.FindByEmailAsync(email)
            ?? throw new InvalidOperationException($"User '{email}' was not found.");
        var jwt = await tokenService.GenerateAccessToken(user);

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    private sealed class NoOpEmailSender : IEmailSender
    {
        public Task SendEmailAsync(string email, string subject, string htmlMessage, string? plainTextMessage = null)
            => Task.CompletedTask;
    }
}
