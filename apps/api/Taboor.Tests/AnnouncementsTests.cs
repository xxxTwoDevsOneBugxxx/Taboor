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
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.Announcements;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Settings;
using Xunit;

namespace Taboor.Tests;

public class AnnouncementsTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public AnnouncementsTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    private static async Task<string> EnsureUserWithPermissionsAsync(
        WebApplicationFactory<Program> factory,
        string email,
        params string[] permissions)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var roleName = $"AnnRole_{Guid.NewGuid():N}";
        var role = ApplicationRole.CreateCustom(roleName, "Announcement test role");
        await roleManager.CreateAsync(role);
        foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
        }

        var existing = await userManager.FindByEmailAsync(email);
        if (existing is null)
        {
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Announcement User",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            await userManager.CreateAsync(user, "Test@1234");
            await userManager.AddToRoleAsync(user, roleName);
            return user.Id;
        }

        await userManager.AddToRoleAsync(existing, roleName);
        return existing.Id;
    }

    private async Task<HttpClient> CreateClientAsync(string email)
    {
        var client = _factory.CreateClient();
        var jwt = await _factory.GenerateJwtForEmailAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    [Fact]
    public async Task Announcements_Lifecycle_Estimate_Concurrency_IdempotentPublish_Schedule_And_Cancel_Work()
    {
        var viewerEmail = $"ann-view-{Guid.NewGuid():N}@taboor.local";
        var adminEmail = $"ann-admin-{Guid.NewGuid():N}@taboor.local";
        var customerEmail = $"ann-cust-{Guid.NewGuid():N}@taboor.local";

        await EnsureUserWithPermissionsAsync(_factory, viewerEmail, Permissions.Settings.Announcements.View);
        await EnsureUserWithPermissionsAsync(
            _factory,
            adminEmail,
            Permissions.Settings.Announcements.View,
            Permissions.Settings.Announcements.Manage,
            Permissions.Settings.Announcements.Publish,
            Permissions.Settings.Announcements.Schedule,
            Permissions.Settings.Announcements.ViewDeliveries);
        var customerId = await EnsureUserWithPermissionsAsync(_factory, customerEmail);

        var viewerClient = await CreateClientAsync(viewerEmail);
        var adminClient = await CreateClientAsync(adminEmail);

        // 1. Viewer cannot create draft (403)
        var forbiddenCreate = await viewerClient.PostAsJsonAsync("/api/platform/settings/announcements", new
        {
            titleEn = "Test",
            titleAr = "تجربة",
            contentEn = "Body",
            contentAr = "نص",
            targetAudience = "AllUsers",
            sendInApp = true,
            sendEmail = false
        });
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenCreate.StatusCode);

        // 2. Estimate audience (returns count + isEstimate=true, no PII)
        var estRes = await adminClient.PostAsJsonAsync("/api/platform/settings/announcements/estimate", new
        {
            targetAudience = "Customers"
        });
        Assert.Equal(HttpStatusCode.OK, estRes.StatusCode);
        var estBody = await estRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain(customerEmail, estBody);
        var est = JsonSerializer.Deserialize<ApiResponse<AnnouncementAudienceEstimateDto>>(estBody, JsonOptions)!.Data!;
        Assert.True(est.IsEstimate);
        Assert.True(est.EstimatedCount >= 1);

        // 3. Create draft, update draft, and verify 409 Conflict on stale stamp
        var createRes = await adminClient.PostAsJsonAsync("/api/platform/settings/announcements", new
        {
            titleEn = "System Update",
            titleAr = "تحديث النظام",
            contentEn = "New improvements are live.",
            contentAr = "تحسينات جديدة متاحة الآن.",
            targetAudience = "Customers",
            sendInApp = true,
            sendEmail = false
        });
        Assert.Equal(HttpStatusCode.OK, createRes.StatusCode);
        var created = (await createRes.Content.ReadFromJsonAsync<ApiResponse<AnnouncementDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(AnnouncementStatus.Draft, created.Status);

        var conflictRes = await adminClient.PutAsJsonAsync($"/api/platform/settings/announcements/{created.Id}", new
        {
            titleEn = "System Update 2",
            titleAr = "تحديث 2",
            contentEn = "Body",
            contentAr = "نص",
            targetAudience = "Customers",
            sendInApp = true,
            sendEmail = false,
            expectedConcurrencyStamp = "stale-stamp"
        });
        Assert.Equal(HttpStatusCode.Conflict, conflictRes.StatusCode);

        // 4. Idempotent publish
        var pub1 = await adminClient.PostAsJsonAsync($"/api/platform/settings/announcements/{created.Id}/publish", new
        {
            expectedConcurrencyStamp = created.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, pub1.StatusCode);
        var pubDetail = (await pub1.Content.ReadFromJsonAsync<ApiResponse<AnnouncementDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(AnnouncementStatus.Published, pubDetail.Status);
        Assert.True(pubDetail.InAppDeliveredCount >= 1);

        // Second publish is idempotent and does not duplicate notifications
        var pub2 = await adminClient.PostAsJsonAsync($"/api/platform/settings/announcements/{created.Id}/publish", new
        {
            expectedConcurrencyStamp = pubDetail.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, pub2.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var countForCustomer = await db.PlatformNotifications.CountAsync(n =>
                n.RecipientUserId == customerId &&
                n.EntityType == "PlatformAnnouncement" &&
                n.EntityId == created.Id.ToString());
            Assert.Equal(1, countForCustomer);
        }

        // 5. Schedule and cancel another draft
        var schedDraftRes = await adminClient.PostAsJsonAsync("/api/platform/settings/announcements", new
        {
            titleEn = "Scheduled Notice",
            titleAr = "إشعار مجدول",
            contentEn = "Scheduled body",
            contentAr = "نص مجدول",
            targetAudience = "PlatformEmployees",
            sendInApp = true,
            sendEmail = false
        });
        var schedDraft = (await schedDraftRes.Content.ReadFromJsonAsync<ApiResponse<AnnouncementDetailDto>>(JsonOptions))!.Data!;
        var schedRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/announcements/{schedDraft.Id}/schedule", new
        {
            scheduledAtUtc = DateTime.UtcNow.AddHours(2),
            expectedConcurrencyStamp = schedDraft.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, schedRes.StatusCode);
        var scheduled = (await schedRes.Content.ReadFromJsonAsync<ApiResponse<AnnouncementDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(AnnouncementStatus.Scheduled, scheduled.Status);

        var cancelRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/announcements/{schedDraft.Id}/cancel", new
        {
            expectedConcurrencyStamp = scheduled.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, cancelRes.StatusCode);
        var canceled = (await cancelRes.Content.ReadFromJsonAsync<ApiResponse<AnnouncementDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(AnnouncementStatus.Canceled, canceled.Status);
    }

    [Fact]
    public async Task Announcements_Validation_AllAudiences_ListFilter_And_BackgroundProcessing_Work()
    {
        var adminEmail = $"ann-adv-{Guid.NewGuid():N}@taboor.local";
        await EnsureUserWithPermissionsAsync(
            _factory,
            adminEmail,
            Permissions.Settings.Announcements.View,
            Permissions.Settings.Announcements.Manage,
            Permissions.Settings.Announcements.Publish,
            Permissions.Settings.Announcements.Schedule,
            Permissions.Settings.Announcements.ViewDeliveries);
        var adminClient = await CreateClientAsync(adminEmail);

        // Validation rejections
        var badEmptyTitle = await adminClient.PostAsJsonAsync("/api/platform/settings/announcements", new
        {
            titleEn = "",
            titleAr = "عنوان",
            contentEn = "Body",
            contentAr = "نص",
            targetAudience = "AllUsers",
            sendInApp = true,
            sendEmail = false
        });
        Assert.Equal(HttpStatusCode.BadRequest, badEmptyTitle.StatusCode);

        var badNoChannel = await adminClient.PostAsJsonAsync("/api/platform/settings/announcements", new
        {
            titleEn = "Title",
            titleAr = "عنوان",
            contentEn = "Body",
            contentAr = "نص",
            targetAudience = "AllUsers",
            sendInApp = false,
            sendEmail = false
        });
        Assert.Equal(HttpStatusCode.BadRequest, badNoChannel.StatusCode);

        var badSpecificCompanies = await adminClient.PostAsJsonAsync("/api/platform/settings/announcements", new
        {
            titleEn = "Title",
            titleAr = "عنوان",
            contentEn = "Body",
            contentAr = "نص",
            targetAudience = "SpecificCompanies",
            targetCompanyIds = Array.Empty<Guid>(),
            sendInApp = true,
            sendEmail = false
        });
        Assert.Equal(HttpStatusCode.BadRequest, badSpecificCompanies.StatusCode);

        var badPlanSubs = await adminClient.PostAsJsonAsync("/api/platform/settings/announcements", new
        {
            titleEn = "Title",
            titleAr = "عنوان",
            contentEn = "Body",
            contentAr = "نص",
            targetAudience = "PlanSubscribers",
            targetPlanIds = Array.Empty<int>(),
            sendInApp = true,
            sendEmail = false
        });
        Assert.Equal(HttpStatusCode.BadRequest, badPlanSubs.StatusCode);

        // Estimate across remaining audience types
        foreach (var audience in new[] { "AllUsers", "Companies", "PlatformEmployees" })
        {
            var est = await adminClient.PostAsJsonAsync("/api/platform/settings/announcements/estimate", new
            {
                targetAudience = audience
            });
            Assert.Equal(HttpStatusCode.OK, est.StatusCode);
        }

        var estSpec = await adminClient.PostAsJsonAsync("/api/platform/settings/announcements/estimate", new
        {
            targetAudience = "SpecificCompanies",
            targetCompanyIds = new[] { Guid.NewGuid() }
        });
        Assert.Equal(HttpStatusCode.OK, estSpec.StatusCode);

        var estPlan = await adminClient.PostAsJsonAsync("/api/platform/settings/announcements/estimate", new
        {
            targetAudience = "PlanSubscribers",
            targetPlanIds = new[] { 99999 }
        });
        Assert.Equal(HttpStatusCode.OK, estPlan.StatusCode);

        // Create, UpdateDraft, Schedule validation (past date), GetById 404, List filter
        var createRes = await adminClient.PostAsJsonAsync("/api/platform/settings/announcements", new
        {
            titleEn = "Draft One",
            titleAr = "مسودة 1",
            contentEn = "Content EN",
            contentAr = "محتوى",
            targetAudience = "AllUsers",
            sendInApp = true,
            sendEmail = true
        });
        Assert.Equal(HttpStatusCode.OK, createRes.StatusCode);
        var draft = (await createRes.Content.ReadFromJsonAsync<ApiResponse<AnnouncementDetailDto>>(JsonOptions))!.Data!;

        var updRes = await adminClient.PutAsJsonAsync($"/api/platform/settings/announcements/{draft.Id}", new
        {
            titleEn = "Draft Updated",
            titleAr = "مسودة محدثة",
            contentEn = "Content Updated",
            contentAr = "محتوى محدث",
            targetAudience = "AllUsers",
            sendInApp = true,
            sendEmail = false,
            expectedConcurrencyStamp = draft.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, updRes.StatusCode);
        var updated = (await updRes.Content.ReadFromJsonAsync<ApiResponse<AnnouncementDetailDto>>(JsonOptions))!.Data!;

        var pastSchedRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/announcements/{draft.Id}/schedule", new
        {
            scheduledAtUtc = DateTime.UtcNow.AddMinutes(-5),
            expectedConcurrencyStamp = updated.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.BadRequest, pastSchedRes.StatusCode);

        var notFoundGet = await adminClient.GetAsync($"/api/platform/settings/announcements/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, notFoundGet.StatusCode);

        var listRes = await adminClient.GetAsync("/api/platform/settings/announcements?status=Draft&pageNumber=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);

        // Background processing of due scheduled announcement
        using (var scope = _factory.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IAnnouncementService>();
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var due = PlatformAnnouncement.CreateDraft(
                "Due Scheduled",
                "مجدول مستحق",
                "Due body",
                "نص مستحق",
                AnnouncementAudienceType.AllUsers,
                "[]",
                "[]",
                true,
                false,
                null,
                1,
                null,
                "Admin");
            due.Schedule(DateTime.UtcNow.AddMinutes(-1), 1, null, "Admin");
            db.PlatformAnnouncements.Add(due);
            await db.SaveChangesAsync();

            var processed = await svc.ProcessScheduledAnnouncementsAsync();
            Assert.True(processed >= 1);

            // Cannot update non-draft
            await Assert.ThrowsAsync<AppException>(() =>
                svc.UpdateDraftAsync(
                    due.Id,
                    new UpsertAnnouncementRequest("x", "ي", "x", "ي", AnnouncementAudienceType.AllUsers, null, null, true, false, null, due.ConcurrencyStamp),
                    null,
                    "Admin"));

            // Cancel published announcement, then verify cannot publish a canceled announcement
            var canceledDue = await svc.CancelAsync(due.Id, due.ConcurrencyStamp, null, "Admin");
            Assert.Equal(AnnouncementStatus.Canceled, canceledDue.Status);
            await Assert.ThrowsAsync<AppException>(() =>
                svc.PublishNowAsync(due.Id, canceledDue.ConcurrencyStamp, null, "Admin"));

            // Create and publish with SendEmail = true
            var emailAnn = await svc.CreateDraftAsync(
                new UpsertAnnouncementRequest("Email Ann", "إعلان بريد", "Email body", "نص بريد", AnnouncementAudienceType.AllUsers, null, null, false, true, DateTime.UtcNow.AddDays(1), null),
                null,
                "Admin");
            var emailPub = await svc.PublishNowAsync(emailAnn.Id, emailAnn.ConcurrencyStamp, null, "Admin");
            Assert.Equal(AnnouncementStatus.Published, emailPub.Status);

            // List Published filter
            var pubList = await svc.GetListAsync(AnnouncementStatus.Published, 1, 10);
            Assert.NotEmpty(pubList.Items);
        }
    }
}
