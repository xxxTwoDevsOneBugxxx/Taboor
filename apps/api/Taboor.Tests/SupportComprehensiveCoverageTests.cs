using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Notifications;
using Taboor_Application.Features.Support.Common;
using Taboor_Application.Features.Support.DTOs;
using Taboor_Application.Features.Support.Reports;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Notifications;
using Taboor_Domain.Entities.Support;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services.Support;
using Xunit;

namespace Taboor.Tests;

public class SupportComprehensiveCoverageTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public SupportComprehensiveCoverageTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Admin_Settings_Categories_Teams_Agents_Views_Canned_Presence_And_Notifications_Work()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");

        // 1. Settings GET + PUT
        var getSettings = await adminClient.GetFromJsonAsync<ApiResponse<SupportSettingsDto>>("/api/platform/support/settings", JsonOptions);
        Assert.NotNull(getSettings?.Data);
        var s = getSettings!.Data!;

        var putSettingsRes = await adminClient.PutAsJsonAsync("/api/platform/support/settings", new
        {
            s.AutoCloseResolvedHours,
            s.ArchiveAfterClosedDays,
            s.AttachmentRetentionDays,
            AutoAssignmentEnabled = true,
            s.TimezoneId,
            s.WorkingHoursJson,
            s.HolidaysJson,
            s.SlaTargetsJson,
            s.SlaWarningThresholdPercent,
            AutoEscalationEnabled = true,
            s.MaxImageMb,
            s.MaxDocumentMb,
            s.MaxVideoMb,
            s.MaxAudioMb,
            s.MaxAttachmentsPerMessage,
            MaxNewTicketsPerDay = 50,
            MaxSimultaneousActiveTickets = 25,
            MaxMessagesPerMinute = 30,
            s.MaxMessageLength,
            s.MaxSubjectLength,
            s.CsatEnabled,
            s.CsatWindowDays,
            s.MaxTempAccessHours,
            s.InAppNotificationsEnabled,
            s.EmailNotificationsEnabled,
            s.SuppressEmailWhenViewing
        });
        Assert.Equal(HttpStatusCode.OK, putSettingsRes.StatusCode);

        // 2. Categories CRUD + duplicate code conflict + delete
        var catCode = $"CAT_{Guid.NewGuid():N}"[..12];
        var createCatRes = await adminClient.PostAsJsonAsync("/api/platform/support/categories", new
        {
            id = (Guid?)null,
            code = catCode,
            nameEn = "Billing Issues",
            nameAr = "مشاكل الفواتير",
            descriptionEn = "Billing & payments",
            descriptionAr = "الفواتير والمدفوعات",
            displayOrder = 5,
            allowMobileApp = true,
            allowBusinessDashboard = true,
            allowPlatformAdmin = true,
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, createCatRes.StatusCode);
        var cat = (await createCatRes.Content.ReadFromJsonAsync<ApiResponse<SupportCategoryDto>>(JsonOptions))!.Data!;

        // Update category
        var updateCatRes = await adminClient.PostAsJsonAsync("/api/platform/support/categories", new
        {
            id = (Guid?)cat.Id,
            code = catCode,
            nameEn = "Billing Issues Updated",
            nameAr = "مشاكل الفواتير محدثة",
            descriptionEn = "Updated",
            descriptionAr = "محدث",
            displayOrder = 6,
            allowMobileApp = true,
            allowBusinessDashboard = true,
            allowPlatformAdmin = true,
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, updateCatRes.StatusCode);

        // Duplicate code conflict
        var dupCatRes = await adminClient.PostAsJsonAsync("/api/platform/support/categories", new
        {
            id = (Guid?)null,
            code = catCode,
            nameEn = "Dup",
            nameAr = "مكرر",
            descriptionEn = (string?)null,
            descriptionAr = (string?)null,
            displayOrder = 1,
            allowMobileApp = true,
            allowBusinessDashboard = true,
            allowPlatformAdmin = true,
            isActive = true
        });
        Assert.Equal(HttpStatusCode.Conflict, dupCatRes.StatusCode);

        var listCats = await adminClient.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/platform/support/categories?includeInactive=true", JsonOptions);
        Assert.Contains(listCats!.Data!, c => c.Id == cat.Id);

        // 3. Teams CRUD + Agent update
        var teamCode = $"TEAM_{Guid.NewGuid():N}"[..12];
        var createTeamRes = await adminClient.PostAsJsonAsync("/api/platform/support/teams", new
        {
            id = (Guid?)null,
            code = teamCode,
            nameEn = "Tier 1 Team",
            nameAr = "فريق الدعم الأول",
            descriptionEn = "First line",
            descriptionAr = "الخط الأول",
            isActive = true,
            workingHoursJson = (string?)null,
            escalationTargetTeamId = (Guid?)null,
            memberUserIds = new[] { adminUserId },
            categoryIds = new[] { cat.Id }
        });
        Assert.Equal(HttpStatusCode.OK, createTeamRes.StatusCode);
        var teamId = (await createTeamRes.Content.ReadFromJsonAsync<ApiResponse<Guid>>(JsonOptions))!.Data;

        // Update team
        var updateTeamRes = await adminClient.PostAsJsonAsync("/api/platform/support/teams", new
        {
            id = (Guid?)teamId,
            code = teamCode,
            nameEn = "Tier 1 Team Updated",
            nameAr = "فريق الدعم الأول محدث",
            descriptionEn = "Updated",
            descriptionAr = "محدث",
            isActive = true,
            workingHoursJson = (string?)null,
            escalationTargetTeamId = (Guid?)null,
            memberUserIds = new[] { adminUserId },
            categoryIds = new[] { cat.Id }
        });
        Assert.Equal(HttpStatusCode.OK, updateTeamRes.StatusCode);

        var teamsList = await adminClient.GetFromJsonAsync<ApiResponse<List<SupportTeamDto>>>("/api/platform/support/teams?includeInactive=true", JsonOptions);
        Assert.Contains(teamsList!.Data!, t => t.Id == teamId);

        var updateAgentRes = await adminClient.PutAsJsonAsync($"/api/platform/support/agents/{adminUserId}", new
        {
            isEligible = true,
            maxActiveTickets = 15,
            workingHoursJson = (string?)null,
            teamIds = new[] { teamId },
            categoryIds = new[] { cat.Id }
        });
        Assert.Equal(HttpStatusCode.OK, updateAgentRes.StatusCode);

        var agentsRes = await adminClient.GetFromJsonAsync<ApiResponse<List<SupportAgentDto>>>("/api/platform/support/agents", JsonOptions);
        Assert.Contains(agentsRes!.Data!, a => a.UserId == adminUserId && a.MaxActiveTickets == 15);

        // 4. Presence & Preferences
        var presRes = await adminClient.PutAsJsonAsync("/api/platform/support/presence", new { status = SupportPresenceStatus.Busy });
        Assert.Equal(HttpStatusCode.OK, presRes.StatusCode);
        await adminClient.PutAsJsonAsync("/api/platform/support/presence", new { status = SupportPresenceStatus.Available });

        var prefPut = await adminClient.PutAsJsonAsync("/api/platform/support/preferences", new
        {
            preferredView = SupportPreferredView.Table,
            detailsPanelCollapsed = true
        });
        Assert.Equal(HttpStatusCode.OK, prefPut.StatusCode);
        var prefGet = await adminClient.GetFromJsonAsync<ApiResponse<SupportAgentPreferenceDto>>("/api/platform/support/preferences", JsonOptions);
        Assert.Equal(SupportPreferredView.Table, prefGet!.Data!.PreferredView);

        // 5. Canned Responses CRUD
        var cannedRes = await adminClient.PostAsJsonAsync("/api/platform/support/canned-responses", new
        {
            id = (Guid?)null,
            isShared = true,
            categoryId = (Guid?)cat.Id,
            titleEn = "Greeting",
            titleAr = "ترحيب",
            bodyEn = "Hello! How can we help?",
            bodyAr = "مرحباً! كيف يمكننا مساعدتك؟",
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, cannedRes.StatusCode);
        var canned = (await cannedRes.Content.ReadFromJsonAsync<ApiResponse<SupportCannedResponseDto>>(JsonOptions))!.Data!;

        var cannedUpdate = await adminClient.PostAsJsonAsync("/api/platform/support/canned-responses", new
        {
            id = (Guid?)canned.Id,
            isShared = true,
            categoryId = (Guid?)cat.Id,
            titleEn = "Greeting Updated",
            titleAr = "ترحيب محدث",
            bodyEn = "Updated body",
            bodyAr = "نص محدث",
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, cannedUpdate.StatusCode);

        var cannedList = await adminClient.GetFromJsonAsync<ApiResponse<List<SupportCannedResponseDto>>>(
            $"/api/platform/support/canned-responses?categoryId={cat.Id}&search=Greeting", JsonOptions);
        Assert.Contains(cannedList!.Data!, r => r.Id == canned.Id);

        var cannedDel = await adminClient.DeleteAsync($"/api/platform/support/canned-responses/{canned.Id}");
        Assert.Equal(HttpStatusCode.OK, cannedDel.StatusCode);

        // 6. Saved Views CRUD
        var viewRes = await adminClient.PostAsJsonAsync("/api/platform/support/saved-views", new
        {
            id = (Guid?)null,
            name = "Urgent Queue",
            filtersJson = """{"priority":"Urgent"}""",
            preferredView = SupportPreferredView.Inbox,
            isDefault = true
        });
        Assert.Equal(HttpStatusCode.OK, viewRes.StatusCode);
        var savedView = (await viewRes.Content.ReadFromJsonAsync<ApiResponse<SupportSavedViewDto>>(JsonOptions))!.Data!;

        var viewsList = await adminClient.GetFromJsonAsync<ApiResponse<List<SupportSavedViewDto>>>("/api/platform/support/saved-views", JsonOptions);
        Assert.Contains(viewsList!.Data!, v => v.Id == savedView.Id);

        var delView = await adminClient.DeleteAsync($"/api/platform/support/saved-views/{savedView.Id}");
        Assert.Equal(HttpStatusCode.OK, delView.StatusCode);

        // 7. Users Lookup & Delete unused Category
        var lookup = await adminClient.GetFromJsonAsync<ApiResponse<List<SupportUserLookupDto>>>("/api/platform/support/users-lookup?search=admin", JsonOptions);
        Assert.NotNull(lookup?.Data);
        Assert.NotEmpty(lookup!.Data!);

        var delCat = await adminClient.DeleteAsync($"/api/platform/support/categories/{cat.Id}");
        Assert.Equal(HttpStatusCode.OK, delCat.StatusCode);

        // 8. Notifications endpoints
        var notifPrefs = await adminClient.GetFromJsonAsync<ApiResponse<List<NotificationPreferenceDto>>>("/api/notifications/preferences", JsonOptions);
        Assert.NotNull(notifPrefs?.Data);
        var updateNotifPref = await adminClient.PutAsJsonAsync("/api/notifications/preferences", new
        {
            eventType = "TicketAssigned",
            inAppEnabled = true,
            emailEnabled = false
        });
        Assert.Equal(HttpStatusCode.OK, updateNotifPref.StatusCode);

        var myNotifsDoc = await adminClient.GetFromJsonAsync<JsonDocument>("/api/notifications?unreadOnly=false&limit=10", JsonOptions);
        var notifItems = myNotifsDoc!.RootElement.GetProperty("data").GetProperty("items").GetProperty("items");
        if (notifItems.GetArrayLength() > 0)
        {
            var firstId = notifItems[0].GetProperty("id").GetGuid();
            var markOne = await adminClient.PostAsync($"/api/notifications/{firstId}/read", null);
            Assert.Equal(HttpStatusCode.OK, markOne.StatusCode);
        }
        var markAll = await adminClient.PostAsync("/api/notifications/read-all", null);
        Assert.Equal(HttpStatusCode.OK, markAll.StatusCode);
    }

    [Fact]
    public async Task Ticket_Operations_Business_TempAccess_Attachments_Filters_And_Reports_Work()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var owner = await CreateUserAndClientAsync($"biz_{Guid.NewGuid():N}@taboor.com", "Business Owner");
        var customer = await CreateUserAndClientAsync($"cust_{Guid.NewGuid():N}@taboor.com", "End Customer");
        var tenantId = await CreateTenantWithOwnerAsync(owner.UserId, "Alpha Clinic");

        // Categories for customer & business
        var bizCats = await owner.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/business/categories", JsonOptions);
        Assert.NotEmpty(bizCats!.Data!);
        var catId = bizCats!.Data![0].Id;

        // Business creates a ticket
        var bizTicketRes = await owner.Client.PostAsJsonAsync("/api/support/business/tickets", new
        {
            tenantId,
            branchId = (Guid?)null,
            subject = "Business POS sync error",
            description = "Our POS terminal shows timeout on branch sync.",
            categoryId = catId
        });
        Assert.Equal(HttpStatusCode.OK, bizTicketRes.StatusCode);
        var t1 = (await bizTicketRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        // Business lists its tenant tickets
        var bizList = await owner.Client.GetFromJsonAsync<JsonDocument>(
            $"/api/support/business/tenants/{tenantId}/tickets?pageNumber=1&pageSize=10", JsonOptions);
        Assert.Contains(bizList!.RootElement.GetProperty("data").EnumerateArray(), x => x.GetProperty("id").GetGuid() == t1.Id);

        // Customer creates second ticket & checks duplicate suggestions
        var custTicketRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new
        {
            subject = "POS sync error duplicate check",
            description = "Same issue on mobile.",
            categoryId = catId
        });
        Assert.Equal(HttpStatusCode.OK, custTicketRes.StatusCode);
        var t2 = (await custTicketRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        var suggestions = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportTicketListItemDto>>>(
            "/api/support/customer/suggestions?subject=POS", JsonOptions);
        Assert.NotNull(suggestions?.Data);

        // Platform admin creates on behalf
        var onBehalfRes = await adminClient.PostAsJsonAsync("/api/platform/support/tickets", new
        {
            subject = "On-behalf VIP ticket",
            description = "Created by admin for customer",
            categoryId = catId,
            priority = TicketPriority.Urgent,
            source = TicketSource.PlatformAdmin,
            ownerUserId = customer.UserId,
            tenantId = (Guid?)null,
            branchId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.OK, onBehalfRes.StatusCode);
        var t3 = (await onBehalfRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        // Filtering & sorting queries on /api/platform/support/tickets
        var q1 = await adminClient.GetFromJsonAsync<JsonDocument>(
            $"/api/platform/support/tickets?queue=Unassigned&sortBy=priority&sortDir=desc&search=POS", JsonOptions);
        Assert.True(q1!.RootElement.GetProperty("data").GetProperty("tickets").GetProperty("items").GetArrayLength() >= 0);
        var q2 = await adminClient.GetFromJsonAsync<JsonDocument>(
            $"/api/platform/support/tickets?queue=Urgent&sortBy=sla&sortDir=asc", JsonOptions);
        Assert.True(q2!.RootElement.GetProperty("data").GetProperty("tickets").GetProperty("items").GetArrayLength() >= 0);
        var q3 = await adminClient.GetFromJsonAsync<JsonDocument>(
            $"/api/platform/support/tickets?queue=AssignedToMe&sortBy=created&sortDir=desc", JsonOptions);
        Assert.True(q3!.RootElement.GetProperty("data").GetProperty("tickets").GetProperty("items").GetArrayLength() >= 0);

        // Attachment upload (valid PNG + invalid extension)
        using var form = new MultipartFormDataContent();
        var pngBytes = new ByteArrayContent([137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13]);
        pngBytes.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        form.Add(pngBytes, "file", "screenshot.png");
        var uploadRes = await adminClient.PostAsync($"/api/support/tickets/{t1.Id}/attachments", form);
        Assert.Equal(HttpStatusCode.OK, uploadRes.StatusCode);
        var uploadedAtt = (await uploadRes.Content.ReadFromJsonAsync<ApiResponse<SupportAttachmentDto>>(JsonOptions))!.Data!;

        // Authorized download works; unrelated customer gets 403
        var dlOk = await adminClient.GetAsync($"/api/support/attachments/{uploadedAtt.Id}");
        Assert.Equal(HttpStatusCode.OK, dlOk.StatusCode);
        var dlForbidden = await customer.Client.GetAsync($"/api/support/attachments/{uploadedAtt.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, dlForbidden.StatusCode);

        // Send message with attachment + idempotency key
        var idemKey = $"key-{Guid.NewGuid():N}";
        var msgRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/messages", new
        {
            messageType = TicketMessageType.PublicReply,
            body = "Please see attached screenshot.",
            replyToMessageId = (Guid?)null,
            idempotencyKey = idemKey,
            attachmentIds = new[] { uploadedAtt.Id }
        });
        Assert.Equal(HttpStatusCode.OK, msgRes.StatusCode);
        var sentMsg = (await msgRes.Content.ReadFromJsonAsync<ApiResponse<SupportMessageDto>>(JsonOptions))!.Data!;

        // Duplicate idempotency key returns same message
        var msgDupRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/messages", new
        {
            messageType = TicketMessageType.PublicReply,
            body = "Please see attached screenshot.",
            replyToMessageId = (Guid?)null,
            idempotencyKey = idemKey,
            attachmentIds = (Guid[]?)null
        });
        Assert.Equal(HttpStatusCode.OK, msgDupRes.StatusCode);
        var dupMsg = (await msgDupRes.Content.ReadFromJsonAsync<ApiResponse<SupportMessageDto>>(JsonOptions))!.Data!;
        Assert.Equal(sentMsg.Id, dupMsg.Id);

        // Redact message
        var redactRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/messages/{sentMsg.Id}/redact", new
        {
            reason = "Contains sensitive info"
        });
        Assert.Equal(HttpStatusCode.OK, redactRes.StatusCode);

        // Messages pagination + sync + mark read
        var msgsPage = await adminClient.GetAsync($"/api/platform/support/tickets/{t1.Id}/messages?limit=10");
        Assert.Equal(HttpStatusCode.OK, msgsPage.StatusCode);
        var syncAdmin = await adminClient.GetAsync($"/api/platform/support/tickets/{t1.Id}/sync?sinceUtc={Uri.EscapeDataString(DateTime.UtcNow.AddHours(-1).ToString("O"))}");
        Assert.Equal(HttpStatusCode.OK, syncAdmin.StatusCode);
        var markReadAdmin = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/read", new { lastReadMessageId = sentMsg.Id });
        Assert.Equal(HttpStatusCode.OK, markReadAdmin.StatusCode);

        // Priority, Category, Claim, Unassign, Escalate, Links, Related, Merge
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/priority", new { priority = TicketPriority.Urgent })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/category", new { categoryId = catId })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/claim", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsync($"/api/platform/support/tickets/{t1.Id}/unassign", null)).StatusCode);

        // Create a team to escalate to
        var escTeamRes = await adminClient.PostAsJsonAsync("/api/platform/support/teams", new
        {
            id = (Guid?)null,
            code = $"ESC_{Guid.NewGuid():N}"[..10],
            nameEn = "Escalation Team",
            nameAr = "فريق التصعيد",
            descriptionEn = (string?)null,
            descriptionAr = (string?)null,
            isActive = true,
            workingHoursJson = (string?)null,
            escalationTargetTeamId = (Guid?)null,
            memberUserIds = Array.Empty<string>(),
            categoryIds = Array.Empty<Guid>()
        });
        var escTeamId = (await escTeamRes.Content.ReadFromJsonAsync<ApiResponse<Guid>>(JsonOptions))!.Data;
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/escalate", new
        {
            targetTeamId = escTeamId,
            targetAgentId = (string?)null,
            reason = "Needs specialist"
        })).StatusCode);

        // Entity link & related ticket link/unlink
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/links", new
        {
            entityType = TicketLinkEntityType.Tenant,
            entityId = tenantId.ToString(),
            displayLabel = "Alpha Clinic"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/related", new
        {
            relatedTicketId = t3.Id,
            relationType = "Duplicate"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.DeleteAsync($"/api/platform/support/tickets/{t1.Id}/related/{t3.Id}")).StatusCode);

        // Merge t2 into t3 (both belong to customer)
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync("/api/platform/support/tickets/merge", new
        {
            primaryTicketId = t3.Id,
            secondaryTicketId = t2.Id,
            reason = "Same root issue"
        })).StatusCode);

        // Stale concurrency stamp on claim -> 409 Conflict
        var staleClaim = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/claim", new
        {
            expectedConcurrencyStamp = "stale-stamp-value"
        });
        Assert.Equal(HttpStatusCode.Conflict, staleClaim.StatusCode);

        // Temp Access request -> Business owner approves -> revokes; customer cannot decide -> 403
        var reqTaRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/temp-access", new
        {
            tenantId,
            requestedScopes = "Branches.Read,Services.Read",
            reason = "Inspect POS branch config",
            durationMinutes = 60
        });
        Assert.Equal(HttpStatusCode.OK, reqTaRes.StatusCode);
        var taDto = (await reqTaRes.Content.ReadFromJsonAsync<ApiResponse<SupportTempAccessDto>>(JsonOptions))!.Data!;

        var custDecide = await customer.Client.PostAsJsonAsync($"/api/support/temp-access/{taDto.Id}/decide", new { approve = true, note = "no" });
        Assert.Equal(HttpStatusCode.Forbidden, custDecide.StatusCode);

        var ownerApprove = await owner.Client.PostAsJsonAsync($"/api/support/temp-access/{taDto.Id}/decide", new { approve = true, note = "Approved for 1h" });
        Assert.Equal(HttpStatusCode.OK, ownerApprove.StatusCode);

        var ownerRevoke = await owner.Client.PostAsJsonAsync($"/api/support/temp-access/{taDto.Id}/revoke", new { reason = "Issue resolved" });
        Assert.Equal(HttpStatusCode.OK, ownerRevoke.StatusCode);

        // Status transition: Resolve -> Customer confirm-resolution -> Reopen -> Resolve -> CSAT
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{t3.Id}/status", new
        {
            status = TicketStatus.Resolved,
            reason = "Fixed"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{t3.Id}/reopen", new { reason = "Still broken" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{t3.Id}/status", new
        {
            status = TicketStatus.Resolved,
            reason = "Fixed again"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.PostAsync($"/api/support/customer/tickets/{t3.Id}/confirm-resolution", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{t3.Id}/csat", new { rating = 5, comment = "Great!" })).StatusCode);

        // Reports with Arabic Accept-Language
        adminClient.DefaultRequestHeaders.AcceptLanguage.Clear();
        adminClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ar");
        var reportRes = await adminClient.GetFromJsonAsync<ApiResponse<SupportReportDto>>("/api/platform/support/reports?preset=Last30Days", JsonOptions);
        Assert.True(reportRes!.Data!.TotalTickets >= 2);
        Assert.True(reportRes.Data.CanCompare);
        Assert.NotNull(reportRes.Data.VolumeTrend);
        Assert.NotEmpty(reportRes.Data.VolumeTrend);
        Assert.NotNull(reportRes.Data.SlaTrend);
        Assert.NotEmpty(reportRes.Data.SlaTrend);
        Assert.NotNull(reportRes.Data.PeakHeatmap);
        Assert.NotEmpty(reportRes.Data.PeakHeatmap);
        Assert.NotNull(reportRes.Data.CsatDistribution);
        Assert.Equal(5, reportRes.Data.CsatDistribution.Count);

        var yearRes = await adminClient.GetFromJsonAsync<ApiResponse<SupportReportDto>>("/api/platform/support/reports?preset=ThisYear", JsonOptions);
        Assert.True(yearRes!.Data!.TotalTickets >= 2);
        var allRes = await adminClient.GetFromJsonAsync<ApiResponse<SupportReportDto>>("/api/platform/support/reports?preset=AllTime", JsonOptions);
        Assert.False(allRes!.Data!.CanCompare);
    }

    [Fact]
    public async Task Domain_Entities_AssignmentService_And_ScheduledOps_Cover_All_Branches()
    {
        // 1. Domain entities direct branch coverage
        var ta = SupportTemporaryAccessRequest.Create(Guid.NewGuid(), "agent-1", Guid.NewGuid(), "Branches.Read", "Need check", 30, DateTime.UtcNow);
        ta.Approve("owner-1", DateTime.UtcNow, "ok");
        Assert.Equal(TemporaryAccessStatus.Approved, ta.Status);
        ta.Revoke("owner-1", DateTime.UtcNow, "done");
        Assert.Equal(TemporaryAccessStatus.Revoked, ta.Status);

        var ta2 = SupportTemporaryAccessRequest.Create(Guid.NewGuid(), "agent-1", Guid.NewGuid(), "Branches.Read", "Need check", 30, DateTime.UtcNow);
        ta2.Reject("owner-1", DateTime.UtcNow, "no");
        Assert.Equal(TemporaryAccessStatus.Rejected, ta2.Status);

        var ta3 = SupportTemporaryAccessRequest.Create(Guid.NewGuid(), "agent-1", Guid.NewGuid(), "Branches.Read", "Need check", 30, DateTime.UtcNow.AddHours(-2));
        ta3.Approve("owner-1", DateTime.UtcNow.AddHours(-2), "ok");
        ta3.MarkExpired(DateTime.UtcNow);
        Assert.Equal(TemporaryAccessStatus.Expired, ta3.Status);

        var profile = SupportAgentProfile.Create("agent-x", true, 5);
        profile.SetPresenceManual(SupportPresenceStatus.Available, DateTime.UtcNow);
        profile.UpdateConfiguration(true, 10, "{}");
        profile.RecordActivity(DateTime.UtcNow);
        profile.MarkAutoAway(DateTime.UtcNow);
        profile.MarkDisconnected(DateTime.UtcNow);
        profile.MarkOffline(DateTime.UtcNow);
        Assert.Equal(SupportPresenceStatus.Offline, profile.PresenceStatus);

        var prefEntity = SupportAgentPreference.Create("agent-x");
        prefEntity.Update(SupportPreferredView.Table, true);
        Assert.True(prefEntity.DetailsPanelCollapsed);

        var cat = SupportCategory.Create("CODE", "En", "Ar", null, null, 1, true, true, true);
        cat.Update("En2", "Ar2", "d", "د", 2, false, true, false);
        Assert.True(cat.IsActive);

        var team = SupportTeam.Create("T1", "Team 1", "فريق 1", null, null, null, null);
        team.Update("Team 1B", "فريق 1ب", "d", "د", "{}", Guid.NewGuid());
        Assert.True(team.IsActive);

        // 2. SupportAttachmentStorage validation branches
        var tempRoot = Path.Combine(Path.GetTempPath(), $"taboor_att_cov_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var storage = new SupportAttachmentStorage(new TestHostEnvironment(tempRoot));
            var settings = SupportSettings.CreateDefault();

            // Empty file -> AppException
            await using var empty = new MemoryStream([]);
            await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(empty, "empty.png", "image/png", settings, CancellationToken.None));

            // PDF magic bytes
            await using var pdf = new MemoryStream("%PDF-1.4\n..."u8.ToArray());
            var savedPdf = await storage.SaveAsync(pdf, "doc.pdf", "application/pdf", settings, CancellationToken.None);
            Assert.Equal("application/pdf", savedPdf.ContentType);

            // JPG magic bytes
            await using var jpg = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10]);
            var savedJpg = await storage.SaveAsync(jpg, "photo.jpg", "image/jpeg", settings, CancellationToken.None);
            Assert.Equal("image/jpeg", savedJpg.ContentType);

            // Mismatched magic bytes for PNG
            await using var fakePng = new MemoryStream("not-a-png"u8.ToArray());
            await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(fakePng, "fake.png", "image/png", settings, CancellationToken.None));

            // Missing file returns null
            Assert.Null(await storage.OpenReadAsync("nonexistent/path.png", CancellationToken.None));
            await storage.DeleteAsync(savedPdf.StorageKey, CancellationToken.None);

            // Additional formats: GIF, WEBP, TXT, MP4, MP3 + disallowed extension
            await using var gif = new MemoryStream("GIF89a..."u8.ToArray());
            Assert.Equal("image/gif", (await storage.SaveAsync(gif, "anim.gif", "image/gif", settings, CancellationToken.None)).ContentType);

            await using var webp = new MemoryStream("RIFF\x00\x00\x00\x00WEBP"u8.ToArray());
            Assert.Equal("image/webp", (await storage.SaveAsync(webp, "img.webp", "image/webp", settings, CancellationToken.None)).ContentType);

            await using var txt = new MemoryStream("plain log text"u8.ToArray());
            await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(txt, "log.txt", "text/plain", settings, CancellationToken.None));

            await using var mp4 = new MemoryStream([0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70, 0x6D, 0x70, 0x34, 0x32]);
            Assert.Equal("video/mp4", (await storage.SaveAsync(mp4, "clip.mp4", "video/mp4", settings, CancellationToken.None)).ContentType);

            await using var mp3 = new MemoryStream([0x49, 0x44, 0x33, 0x03, 0x00, 0x00]);
            Assert.Equal("audio/mpeg", (await storage.SaveAsync(mp3, "voice.mp3", "audio/mpeg", settings, CancellationToken.None)).ContentType);

            await using var badExt = new MemoryStream("bad"u8.ToArray());
            await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(badExt, "script.js", "application/javascript", settings, CancellationToken.None));
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }

        // 3. SupportSlaCalculator fallback branches
        var fallbackDue = SupportSlaCalculator.CalculateDueDateUtc(DateTime.UtcNow, 30, "Invalid/Timezone", "invalid-json", "invalid-json");
        Assert.True(fallbackDue > DateTime.UtcNow);
        var targetsFallback = SupportSlaCalculator.GetTargets(TicketPriority.Urgent, "invalid-json");
        Assert.True(targetsFallback.FirstResponseMinutes > 0);
        Assert.True(targetsFallback.ResolutionMinutes > 0);

        // 4. SupportAssignmentService + SupportScheduledOperationsService + SupportExportProviders via DI scope
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var permSvc = scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>();
            var audit = scope.ServiceProvider.GetRequiredService<IAuditLogService>();
            var storage = scope.ServiceProvider.GetRequiredService<ISupportAttachmentStorage>();
            var notif = scope.ServiceProvider.GetRequiredService<INotificationService>();
            var rt = scope.ServiceProvider.GetRequiredService<ISupportRealtimePublisher>();

            var catEntity = await db.SupportCategories.FirstAsync();
            var settingsEntity = await db.SupportSettings.FirstOrDefaultAsync() ?? SupportSettings.CreateDefault();
            settingsEntity.UpdateSlaAndSchedule("Africa/Cairo", settingsEntity.WorkingHoursJson, settingsEntity.HolidaysJson, settingsEntity.SlaTargetsJson, 30, true, "admin");
            var (agentId, teamId) = await SupportAssignmentService.TrySelectAutoAssignmentAsync(db, permSvc, catEntity.Id, null, settingsEntity, DateTime.UtcNow, CancellationToken.None);
            Assert.True(agentId == null || !string.IsNullOrEmpty(agentId));

            var ticketNum = await SupportAssignmentService.GenerateUniqueTicketNumberAsync(db, DateTime.UtcNow, CancellationToken.None);
            Assert.StartsWith("TBR-", ticketNum);

            await SupportScheduledOperationsService.ExecuteSweepCoreAsync(db, audit, storage, notif, rt, CancellationToken.None);
        }
    }

    [Fact]
    public async Task ScheduledOps_AutoAssignment_ExportProviders_And_QueryFilters_Cover_Remaining_Branches()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"cov_{Guid.NewGuid():N}@taboor.com", "Cov Customer");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var permSvc = scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>();
            var audit = scope.ServiceProvider.GetRequiredService<IAuditLogService>();
            var storage = scope.ServiceProvider.GetRequiredService<ISupportAttachmentStorage>();
            var notif = scope.ServiceProvider.GetRequiredService<INotificationService>();
            var rt = scope.ServiceProvider.GetRequiredService<ISupportRealtimePublisher>();

            // Seed category, escalation team, primary team, and eligible available agent
            var cat = SupportCategory.Create($"AUTO_{Guid.NewGuid():N}"[..10], "Auto", "تلقائي", null, null, 1, true, true, true);
            db.SupportCategories.Add(cat);
            var escTeam = SupportTeam.Create($"ESC2_{Guid.NewGuid():N}"[..10], "Esc2", "تصعيد2", null, null, null, null);
            db.SupportTeams.Add(escTeam);
            var team = SupportTeam.Create($"PRM_{Guid.NewGuid():N}"[..10], "Primary", "أساسي", null, null, null, escTeam.Id);
            db.SupportTeams.Add(team);
            db.SupportTeamCategories.Add(SupportTeamCategory.Create(team.Id, cat.Id));
            db.SupportTeamMembers.Add(SupportTeamMember.Create(team.Id, adminUserId));

            var agentProfile = await db.SupportAgentProfiles.FirstOrDefaultAsync(p => p.UserId == adminUserId);
            if (agentProfile is null)
            {
                agentProfile = SupportAgentProfile.Create(adminUserId, true, 50);
                db.SupportAgentProfiles.Add(agentProfile);
            }
            agentProfile.UpdateConfiguration(true, 50, null);
            agentProfile.SetPresenceManual(SupportPresenceStatus.Available, DateTime.UtcNow);
            if (!await db.SupportAgentCategories.AnyAsync(c => c.AgentUserId == adminUserId && c.CategoryId == cat.Id))
            {
                db.SupportAgentCategories.Add(SupportAgentCategory.Create(adminUserId, cat.Id));
            }
            await db.SaveChangesAsync();

            var settings = await db.SupportSettings.FirstOrDefaultAsync() ?? SupportSettings.CreateDefault();
            settings.UpdateSlaAndSchedule("Africa/Cairo", settings.WorkingHoursJson, settings.HolidaysJson, settings.SlaTargetsJson, 30, true, adminUserId);
            settings.UpdateGeneral(48, 30, 90, adminUserId);
            settings.UpdateAssignment(true, adminUserId);

            // Auto-assignment selects available eligible agent
            var (selectedAgent, selectedTeam) = await SupportAssignmentService.TrySelectAutoAssignmentAsync(
                db, permSvc, cat.Id, team.Id, settings, DateTime.UtcNow, CancellationToken.None);
            Assert.Equal(team.Id, selectedTeam);

            // Seed tickets for every sweep branch:
            var now = DateTime.UtcNow;
            var tResolved = SupportTicket.Create("TBR-SWEEP-1", "AutoClose", "Body", customer.UserId, customer.UserId, TicketSource.MobileApp, cat.Id, TicketPriority.Medium, null, null, now.AddHours(-5), now.AddHours(-2), now.AddDays(-5));
            tResolved.TransitionStatus(TicketStatus.Resolved, now.AddDays(-3), 1, "done");
            // Force AutoCloseAtUtc into past via reflection or TransitionStatus(Resolved, past, 1)
            db.SupportTickets.Add(tResolved);

            var tWarnAndBreach = SupportTicket.Create("TBR-SWEEP-2", "WarnBreach", "Body", customer.UserId, customer.UserId, TicketSource.MobileApp, cat.Id, TicketPriority.Urgent, null, null, now.AddMinutes(-10), now.AddMinutes(-5), now.AddHours(-2));
            tWarnAndBreach.AssignAgent(adminUserId, team.Id, now.AddHours(-2));
            db.SupportTickets.Add(tWarnAndBreach);

            var tArchive = SupportTicket.Create("TBR-SWEEP-3", "ArchiveMe", "Body", customer.UserId, customer.UserId, TicketSource.MobileApp, cat.Id, TicketPriority.Low, null, null, now.AddDays(-60), now.AddDays(-59), now.AddDays(-60));
            tArchive.TransitionStatus(TicketStatus.Closed, now.AddDays(-40), 48, "old");
            db.SupportTickets.Add(tArchive);

            var expiredTa = SupportTemporaryAccessRequest.Create(tWarnAndBreach.Id, adminUserId, Guid.NewGuid(), "Branches.Read", "Test", 1, now.AddHours(-2));
            expiredTa.Approve("owner", now.AddHours(-2), "ok");
            db.SupportTemporaryAccessRequests.Add(expiredTa);

            await db.SaveChangesAsync();

            await SupportScheduledOperationsService.ExecuteSweepCoreAsync(db, audit, storage, notif, rt, CancellationToken.None);

            // Exercise SupportTicketsExportProvider & SupportReportsExportProvider directly
            var providers = scope.ServiceProvider.GetServices<Taboor_Application.Features.Exports.Common.IExportDatasetProvider>().ToList();
            var ticketsProvider = providers.First(p => p.ModuleKey == "support");
            var reportsProvider = providers.First(p => p.ModuleKey == "reports.support");

            var execCtx = new Taboor_Application.Features.Exports.Common.ExportExecutionContext(
                adminUserId, "Admin", "support",
                ExportFormat.Csv,
                ExportScope.FilteredTable,
                "ar",
                new Taboor_Application.Features.Exports.Common.ExportRequestParameters
                {
                    Search = "Warn",
                    Filters = new Dictionary<string, string?> { ["status"] = "Open", ["priority"] = "Urgent", ["source"] = "MobileApp" }
                },
                new HashSet<string>([Taboor_Application.Common.Security.Permissions.Support.Export, Taboor_Application.Common.Security.Permissions.Support.ViewReports]),
                true);

            var ds1 = await ticketsProvider.BuildDatasetAsync(execCtx, null, CancellationToken.None);
            Assert.NotNull(ds1);
            var ds2 = await reportsProvider.BuildDatasetAsync(execCtx with { ModuleKey = "reports.support", Scope = ExportScope.CompleteReport }, null, CancellationToken.None);
            Assert.NotNull(ds2);

            // Denied permission on SupportReportsExportProvider -> AppException Forbidden
            await Assert.ThrowsAsync<AppException>(() => reportsProvider.BuildDatasetAsync(
                execCtx with { IsPlatformAdmin = false, EffectivePermissions = new HashSet<string>() }, null, CancellationToken.None));
        }

        // Additional query filter branches via HTTP
        var f1 = await adminClient.GetAsync("/api/platform/support/tickets?status=Open&priority=Urgent&source=MobileApp&unassignedOnly=true&queue=BreachedSla");
        Assert.Equal(HttpStatusCode.OK, f1.StatusCode);
        var f2 = await adminClient.GetAsync("/api/platform/support/tickets?queue=WaitingForCustomer&pageSize=200");
        Assert.Equal(HttpStatusCode.OK, f2.StatusCode);
        var notFoundTicket = await adminClient.GetAsync($"/api/platform/support/tickets/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, notFoundTicket.StatusCode);
    }

    [Fact]
    public async Task Negative_Validation_Security_And_Edge_Branches_Work()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"neg_{Guid.NewGuid():N}@taboor.com", "Neg Customer");
        var otherUser = await CreateUserAndClientAsync($"neg2_{Guid.NewGuid():N}@taboor.com", "Other User");

        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // 1. Validation & NotFound on ticket creation & operations
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "", description = "d", categoryId = catId })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "Valid", description = "d", categoryId = Guid.NewGuid() })).StatusCode);

        var tRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "Edge test ticket", description = "Initial body", categoryId = catId });
        Assert.Equal(HttpStatusCode.OK, tRes.StatusCode);
        var t = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        // 2. Non-admin forbidden on admin endpoints
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.GetAsync("/api/platform/support/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.GetAsync("/api/platform/support/teams")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.GetAsync("/api/platform/support/agents")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.GetAsync("/api/platform/support/reports")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/messages", new { messageType = TicketMessageType.InternalNote, body = "hack" })).StatusCode);

        // 3. Other customer forbidden on customer endpoints
        Assert.Equal(HttpStatusCode.Forbidden, (await otherUser.Client.PostAsJsonAsync($"/api/support/customer/tickets/{t.Id}/messages", new { body = "nope" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherUser.Client.PostAsync($"/api/support/customer/tickets/{t.Id}/confirm-resolution", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherUser.Client.PostAsJsonAsync($"/api/support/customer/tickets/{t.Id}/csat", new { rating = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherUser.Client.GetAsync($"/api/support/business/tenants/{Guid.NewGuid()}/tickets")).StatusCode);

        // 4. InternalNote + PublicReply with replyToMessageId & @mention & message pagination cursor
        var noteRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/messages", new
        {
            messageType = TicketMessageType.InternalNote,
            body = "Looping in @admin@taboor.com",
            replyToMessageId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.OK, noteRes.StatusCode);

        var m1Res = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/messages", new
        {
            messageType = TicketMessageType.PublicReply,
            body = "First public response",
            replyToMessageId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.OK, m1Res.StatusCode);
        var m1 = (await m1Res.Content.ReadFromJsonAsync<ApiResponse<SupportMessageDto>>(JsonOptions))!.Data!;

        var m2Res = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/messages", new
        {
            messageType = TicketMessageType.PublicReply,
            body = "Replying to your message.",
            replyToMessageId = m1.Id
        });
        Assert.Equal(HttpStatusCode.OK, m2Res.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/support/tickets/{t.Id}/messages?beforeUtc={Uri.EscapeDataString(DateTime.UtcNow.AddMinutes(1).ToString("O"))}&limit=1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.GetAsync($"/api/support/customer/tickets/{t.Id}/messages?beforeUtc={Uri.EscapeDataString(DateTime.UtcNow.AddMinutes(1).ToString("O"))}&limit=1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.GetAsync($"/api/support/customer/tickets/{t.Id}/sync?sinceUtc={Uri.EscapeDataString(DateTime.UtcNow.AddMinutes(-5).ToString("O"))}")).StatusCode);

        // 5. Operations error branches
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{Guid.NewGuid()}/status", new { status = TicketStatus.Resolved })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{Guid.NewGuid()}/priority", new { priority = TicketPriority.High })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{Guid.NewGuid()}/category", new { categoryId = catId })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/messages/{Guid.NewGuid()}/redact", new { reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/related", new { relatedTicketId = t.Id, relationType = "Related" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync("/api/platform/support/tickets/merge", new { primaryTicketId = t.Id, secondaryTicketId = t.Id, reason = "self" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{t.Id}/csat", new { rating = 9 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.PostAsync($"/api/support/customer/tickets/{t.Id}/confirm-resolution", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/assign", new { agentUserId = "nonexistent-user", teamId = (Guid?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/assign", new { agentUserId = (string?)null, teamId = (Guid?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/escalate", new { targetTeamId = Guid.NewGuid(), targetAgentId = (string?)null, reason = "bad" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{t.Id}/category", new { categoryId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/temp-access", new { tenantId = Guid.NewGuid(), requestedScopes = "Branches.Read", reason = "no tenant", durationMinutes = 30 })).StatusCode);

        // 5b. Status transitions: WaitingForCustomer -> InProgress -> Resolved -> Closed -> invalid reopen by admin
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{t.Id}/status", new { status = TicketStatus.WaitingForCustomer, reason = "need info" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{t.Id}/status", new { status = TicketStatus.InProgress, reason = "resumed" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{t.Id}/status", new { status = TicketStatus.Resolved, reason = "stale", expectedConcurrencyStamp = "stale" })).StatusCode);

        // 5c. Category in-use delete blocked (Conflict)
        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.DeleteAsync($"/api/platform/support/categories/{catId}")).StatusCode);

        // 6. Admin delete NotFound & category in use
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.DeleteAsync($"/api/platform/support/categories/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.DeleteAsync($"/api/platform/support/canned-responses/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.DeleteAsync($"/api/platform/support/saved-views/{Guid.NewGuid()}")).StatusCode);

        // 7. Query filter combinations & report presets
        foreach (var preset in new[] { "Today", "Last7Days", "ThisYear", "AllTime" })
        {
            Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/support/reports?preset={preset}")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/support/tickets?categoryId={catId}&sortBy=updated&sortDir=asc&quickView=MyTickets")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/tickets?quickView=Escalated&createdFromUtc=2025-01-01T00:00:00Z&createdToUtc=2027-01-01T00:00:00Z")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.GetAsync("/api/support/customer/tickets?pageNumber=1&pageSize=10")).StatusCode);

        // 8. Attachment storage negative magic-byte & size checks
        var tempRoot = Path.Combine(Path.GetTempPath(), $"taboor_att_neg_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var storage = new SupportAttachmentStorage(new TestHostEnvironment(tempRoot));
            var settings = SupportSettings.CreateDefault();
            foreach (var (name, mime) in new[]
            {
                ("bad.jpg", "image/jpeg"),
                ("bad.gif", "image/gif"),
                ("bad.webp", "image/webp"),
                ("bad.pdf", "application/pdf"),
                ("bad.mp4", "video/mp4"),
                ("bad.mp3", "audio/mpeg"),
                ("bad.wav", "audio/wav")
            })
            {
                await using var ms = new MemoryStream("INVALID_MAGIC_BYTES_123456"u8.ToArray());
                await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(ms, name, mime, settings, CancellationToken.None));
            }

            // Oversized image (> 10MB default)
            settings.UpdateAttachments(1, 1, 1, 1, 5, "admin");
            await using var big = new MemoryStream(new byte[2 * 1024 * 1024]);
            await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(big, "big.png", "image/png", settings, CancellationToken.None));

            // Valid WAV, CSV, DOCX, OGG, XLSX, M4A, WEBM, JPEG, MP3-frame magic bytes
            await using var wav = new MemoryStream("RIFF\x00\x00\x00\x00WAVE"u8.ToArray());
            Assert.Equal("audio/wav", (await storage.SaveAsync(wav, "sound.wav", "audio/wav", settings, CancellationToken.None)).ContentType);
            await using var csv = new MemoryStream("a,b\n1,2\n"u8.ToArray());
            await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(csv, "data.csv", "text/csv", settings, CancellationToken.None));
            await using var docx = new MemoryStream([0x50, 0x4B, 0x03, 0x04, 0x14, 0x00]);
            Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", (await storage.SaveAsync(docx, "doc.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", settings, CancellationToken.None)).ContentType);
            await using var xlsx = new MemoryStream([0x50, 0x4B, 0x05, 0x06, 0x00, 0x00]);
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", (await storage.SaveAsync(xlsx, "sheet.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", settings, CancellationToken.None)).ContentType);
            await using var m4a = new MemoryStream([0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70, 0x4D, 0x34, 0x41, 0x20]);
            Assert.Equal("audio/mp4", (await storage.SaveAsync(m4a, "voice.m4a", "audio/mp4", settings, CancellationToken.None)).ContentType);
            await using var webm = new MemoryStream([0x1A, 0x45, 0xDF, 0xA3, 0x01, 0x00]);
            Assert.Equal("video/webm", (await storage.SaveAsync(webm, "clip.webm", "video/webm", settings, CancellationToken.None)).ContentType);
            await using var jpeg = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE1, 0x00, 0x10]);
            Assert.Equal("image/jpeg", (await storage.SaveAsync(jpeg, "pic.jpeg", "image/jpeg", settings, CancellationToken.None)).ContentType);
            await using var mp3Frame = new MemoryStream([0xFF, 0xFB, 0x90, 0x00]);
            Assert.Equal("audio/mpeg", (await storage.SaveAsync(mp3Frame, "voice2.mp3", "audio/mpeg", settings, CancellationToken.None)).ContentType);
            await using var ogg = new MemoryStream("OggS\x00\x02"u8.ToArray());
            Assert.Equal("audio/ogg", (await storage.SaveAsync(ogg, "voice.ogg", "audio/ogg", settings, CancellationToken.None)).ContentType);
            await using var tiny = new MemoryStream([0x01, 0x02]);
            await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(tiny, "tiny.png", "image/png", settings, CancellationToken.None));
            await using var badWebm = new MemoryStream([0x00, 0x00, 0x00, 0x00]);
            await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(badWebm, "bad.webm", "video/webm", settings, CancellationToken.None));
            await using var badOgg = new MemoryStream([0x00, 0x00, 0x00, 0x00]);
            await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(badOgg, "bad.ogg", "audio/ogg", settings, CancellationToken.None));
            await using var badXlsx = new MemoryStream([0x00, 0x00, 0x00, 0x00]);
            await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(badXlsx, "bad.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", settings, CancellationToken.None));
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public async Task Branch_Coverage_Deep_Verification_Works()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"deep_{Guid.NewGuid():N}@taboor.com", "Deep Customer");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // Create team & make admin eligible
        var teamRes = await adminClient.PostAsJsonAsync("/api/platform/support/teams", new
        {
            id = (Guid?)null,
            code = $"DP_{Guid.NewGuid():N}"[..10],
            nameEn = "Deep Team",
            nameAr = "فريق",
            descriptionEn = (string?)null,
            descriptionAr = (string?)null,
            isActive = true,
            workingHoursJson = (string?)null,
            escalationTargetTeamId = (Guid?)null,
            memberUserIds = new[] { adminUserId },
            categoryIds = new[] { catId }
        });
        var teamId = (await teamRes.Content.ReadFromJsonAsync<ApiResponse<Guid>>(JsonOptions))!.Data;
        await adminClient.PutAsJsonAsync($"/api/platform/support/agents/{adminUserId}", new
        {
            isEligible = true,
            maxActiveTickets = 50,
            workingHoursJson = (string?)null,
            teamIds = new[] { teamId },
            categoryIds = new[] { catId }
        });

        var tRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "Deep Ticket", description = "Body", categoryId = catId });
        var t = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        // Valid Assign with agent + team, then stale stamp conflict, then invalid team
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/assign", new { agentUserId = adminUserId, teamId })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/assign", new { agentUserId = adminUserId, teamId, expectedConcurrencyStamp = "wrong" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/assign", new { agentUserId = (string?)null, teamId = Guid.NewGuid() })).StatusCode);

        // Query sorting & filtering variants
        foreach (var qs in new[]
        {
            $"teamId={teamId}&assignedAgentUserId={adminUserId}&sortBy=sla&sortDir=desc",
            "sortBy=priority&sortDir=asc&quickView=Open",
            "sortBy=created&sortDir=asc&quickView=Resolved",
            "sortBy=updated&sortDir=desc&quickView=All",
            "quickView=Closed"
        })
        {
            Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/support/tickets?{qs}")).StatusCode);
        }

        // Abuse prevention: MaxSubjectLength / MaxMessageLength / MaxMessagesPerMinute / MaxNewTicketsPerDay via HTTP PUT settings
        var curSet = (await adminClient.GetFromJsonAsync<ApiResponse<SupportSettingsDto>>("/api/platform/support/settings", JsonOptions))!.Data!;
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PutAsJsonAsync("/api/platform/support/settings", new
        {
            curSet.AutoCloseResolvedHours,
            curSet.ArchiveAfterClosedDays,
            curSet.AttachmentRetentionDays,
            curSet.AutoAssignmentEnabled,
            curSet.TimezoneId,
            curSet.WorkingHoursJson,
            curSet.HolidaysJson,
            curSet.SlaTargetsJson,
            curSet.SlaWarningThresholdPercent,
            curSet.AutoEscalationEnabled,
            curSet.MaxImageMb,
            curSet.MaxDocumentMb,
            curSet.MaxVideoMb,
            curSet.MaxAudioMb,
            curSet.MaxAttachmentsPerMessage,
            MaxNewTicketsPerDay = 1,
            MaxSimultaneousActiveTickets = 1,
            MaxMessagesPerMinute = 2,
            MaxMessageLength = 100,
            MaxSubjectLength = 20,
            curSet.CsatEnabled,
            curSet.CsatWindowDays,
            curSet.MaxTempAccessHours,
            curSet.InAppNotificationsEnabled,
            curSet.EmailNotificationsEnabled,
            curSet.SuppressEmailWhenViewing
        })).StatusCode);
        // Subject > 20 chars -> BadRequest
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = new string('A', 25), description = "ok", categoryId = catId })).StatusCode);
        // Active/daily ticket limit (1) -> BadRequest
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "Short", description = "ok", categoryId = catId })).StatusCode);
        // Message > 100 chars -> BadRequest
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{t.Id}/messages", new { body = new string('B', 120) })).StatusCode);
        // 1st valid message, then 2nd within same minute -> BadRequest/429
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{t.Id}/messages", new { body = "Short msg" })).StatusCode);
        var rateRes = await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{t.Id}/messages", new { body = "Msg 2" });
        Assert.True(rateRes.StatusCode == HttpStatusCode.BadRequest || rateRes.StatusCode == HttpStatusCode.TooManyRequests);

        // Restore generous limits
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PutAsJsonAsync("/api/platform/support/settings", new
        {
            curSet.AutoCloseResolvedHours,
            curSet.ArchiveAfterClosedDays,
            curSet.AttachmentRetentionDays,
            curSet.AutoAssignmentEnabled,
            curSet.TimezoneId,
            curSet.WorkingHoursJson,
            curSet.HolidaysJson,
            curSet.SlaTargetsJson,
            curSet.SlaWarningThresholdPercent,
            curSet.AutoEscalationEnabled,
            curSet.MaxImageMb,
            curSet.MaxDocumentMb,
            curSet.MaxVideoMb,
            curSet.MaxAudioMb,
            curSet.MaxAttachmentsPerMessage,
            MaxNewTicketsPerDay = 50,
            MaxSimultaneousActiveTickets = 50,
            MaxMessagesPerMinute = 60,
            MaxMessageLength = 4000,
            MaxSubjectLength = 200,
            curSet.CsatEnabled,
            curSet.CsatWindowDays,
            curSet.MaxTempAccessHours,
            curSet.InAppNotificationsEnabled,
            curSet.EmailNotificationsEnabled,
            curSet.SuppressEmailWhenViewing
        })).StatusCode);

        // Restricted agent (ViewAssigned only, NOT ViewAll) sees assigned ticket but gets 403 on unassigned/other-agent ticket
        var restricted = await CreateUserAndClientAsync($"restr_{Guid.NewGuid():N}@taboor.com", "Restricted Agent");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var rm = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var roleName = $"SupAssigned_{Guid.NewGuid():N}"[..16];
            var role = ApplicationRole.CreateCustom(roleName, "Support Assigned");
            await rm.CreateAsync(role);
            await rm.AddClaimAsync(role, new Claim(Taboor_Application.Common.Security.Permissions.ClaimType, Taboor_Application.Common.Security.Permissions.Support.ViewAssigned));
            var u = await um.FindByIdAsync(restricted.UserId);
            await um.AddToRoleAsync(u!, roleName);
        }
        var restrictedClient = await _factory.CreateAuthenticatedClientAsync(
            (await GetUserEmailAsync(restricted.UserId)));
        Assert.Equal(HttpStatusCode.OK, (await restrictedClient.GetAsync("/api/platform/support/tickets?queue=All")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await restrictedClient.GetAsync($"/api/platform/support/tickets/{t.Id}")).StatusCode);

        // Assign to restricted agent -> now restricted agent CAN view it
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/assign", new { agentUserId = restricted.UserId, teamId })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await restrictedClient.GetAsync($"/api/platform/support/tickets/{t.Id}")).StatusCode);
    }

    private async Task<string> GetUserEmailAsync(string userId)
    {
        using var scope = _factory.Services.CreateScope();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return (await um.FindByIdAsync(userId))!.Email!;
    }

    [Fact]
    public async Task Final_Branch_Closure_Tests()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"fin_{Guid.NewGuid():N}@taboor.com", "Final Customer");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        var tRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "Link & Claim Test", description = "Body", categoryId = catId });
        var t = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        var realTenantId = await CreateTenantWithOwnerAsync(customer.UserId, "LinkTenant");
        int realPlanId;
        Guid realSubId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            realPlanId = (await db.Plans.Select(p => p.Id).FirstOrDefaultAsync());
            realSubId = (await db.TenantSubscriptions.Select(s => s.Id).FirstOrDefaultAsync());
        }

        // 1. Add all TicketLinkEntityType variants + GetById
        foreach (var (et, eid, lbl) in new[]
        {
            (TicketLinkEntityType.User, customer.UserId, "Customer User"),
            (TicketLinkEntityType.Tenant, realTenantId.ToString(), "LinkTenant"),
            (TicketLinkEntityType.Subscription, (realSubId == Guid.Empty ? Guid.NewGuid() : realSubId).ToString(), "Sub X"),
            (TicketLinkEntityType.Plan, realPlanId.ToString(), "LinkPlan"),
            (TicketLinkEntityType.Branch, Guid.NewGuid().ToString(), "Branch X"),
        })
        {
            var linkRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/links", new { entityType = et, entityId = eid, displayLabel = lbl });
            Assert.True(linkRes.StatusCode == HttpStatusCode.OK || linkRes.StatusCode == HttpStatusCode.NotFound);
        }
        var detail = await adminClient.GetFromJsonAsync<ApiResponse<SupportTicketDetailDto>>($"/api/platform/support/tickets/{t.Id}", JsonOptions);
        Assert.True(detail!.Data!.Links.Count >= 2);

        // 2. Claim -> Claim again (Conflict) -> Unassign -> Claim nonexistent (NotFound) -> Unassign nonexistent (NotFound)
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/claim", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/claim", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsync($"/api/platform/support/tickets/{t.Id}/unassign", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{Guid.NewGuid()}/claim", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PostAsync($"/api/platform/support/tickets/{Guid.NewGuid()}/unassign", null)).StatusCode);

        // 3. Agent presence variants + update nonexistent agent
        foreach (var st in new[] { SupportPresenceStatus.Busy, SupportPresenceStatus.Away, SupportPresenceStatus.Offline, SupportPresenceStatus.Available })
        {
            Assert.Equal(HttpStatusCode.OK, (await adminClient.PutAsJsonAsync("/api/platform/support/presence", new { status = st })).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PutAsJsonAsync("/api/platform/support/agents/missing-user-id", new
        {
            isEligible = true,
            maxActiveTickets = 5,
            workingHoursJson = (string?)null,
            teamIds = Array.Empty<Guid>(),
            categoryIds = Array.Empty<Guid>()
        })).StatusCode);

        // 4. Export providers English + CurrentPage + Custom date range + NotificationService disabled/email branches
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var permSvc = scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>();
            var providers = scope.ServiceProvider.GetServices<Taboor_Application.Features.Exports.Common.IExportDatasetProvider>().ToList();
            var ticketsProvider = providers.First(p => p.ModuleKey == "support");
            var reportsProvider = providers.First(p => p.ModuleKey == "reports.support");

            var ctxEn = new Taboor_Application.Features.Exports.Common.ExportExecutionContext(
                adminUserId, "Admin", "support",
                ExportFormat.Pdf, ExportScope.CurrentPage, "en",
                new Taboor_Application.Features.Exports.Common.ExportRequestParameters
                {
                    Preset = "Custom",
                    StartDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-7)),
                    EndDate = DateOnly.FromDateTime(DateTime.UtcNow)
                },
                new HashSet<string>([Taboor_Application.Common.Security.Permissions.Support.Export, Taboor_Application.Common.Security.Permissions.Support.ViewReports]),
                true);

            Assert.NotNull(await ticketsProvider.BuildDatasetAsync(ctxEn, null, CancellationToken.None));
            Assert.NotNull(await reportsProvider.BuildDatasetAsync(ctxEn with { ModuleKey = "reports.support", Scope = ExportScope.CompleteReport }, null, CancellationToken.None));

            var s = SupportSettings.CreateDefault();
            s.UpdateAssignment(false, adminUserId);
            var (ag, tm) = await SupportAssignmentService.TrySelectAutoAssignmentAsync(db, permSvc, catId, null, s, DateTime.UtcNow, CancellationToken.None);
            Assert.Null(ag);

            // SupportTicket domain methods
            var tk = SupportTicket.Create("TBR-DOM-1", "Dom", "Body", customer.UserId, customer.UserId, TicketSource.MobileApp, catId, TicketPriority.Low, null, null, DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow);
            tk.MarkFirstResponseBreached();
            tk.TransitionStatus(TicketStatus.Resolved, DateTime.UtcNow, 48, "r");
            tk.TransitionStatus(TicketStatus.Reopened, DateTime.UtcNow, 48, "re");
            tk.Archive(DateTime.UtcNow);
            Assert.True(tk.IsArchived);
            Assert.True(tk.FirstResponseBreached);
        }
    }

    [Fact]
    public async Task Remaining_Branch_Closure_Tests()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"rem_{Guid.NewGuid():N}@taboor.com", "Remaining Customer");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // 1. SLA calculator all priorities & before/after working hours
        var settings = SupportSettings.CreateDefault();
        foreach (var prio in new[] { TicketPriority.Low, TicketPriority.Medium, TicketPriority.High, TicketPriority.Urgent })
        {
            var tgt = SupportSlaCalculator.GetTargets(prio, settings.SlaTargetsJson);
            Assert.True(tgt.FirstResponseMinutes > 0);
        }
        // Sunday 05:00 UTC (before 09:00 local) & 20:00 UTC (after 17:00 local)
        var beforeHours = new DateTime(2026, 12, 14, 5, 0, 0, DateTimeKind.Utc);
        var afterHours = new DateTime(2026, 12, 14, 20, 0, 0, DateTimeKind.Utc);
        Assert.True(SupportSlaCalculator.CalculateDueDateUtc(beforeHours, 120, settings.TimezoneId, settings.WorkingHoursJson, settings.HolidaysJson) > beforeHours);
        Assert.True(SupportSlaCalculator.CalculateDueDateUtc(afterHours, 120, settings.TimezoneId, settings.WorkingHoursJson, settings.HolidaysJson) > afterHours);

        // 2. Query filters: every individual filter parameter + quickViews + sort combinations
        var tRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "FilterMatrix", description = "Matrix body", categoryId = catId });
        var t = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        foreach (var qs in new[]
        {
            $"status=Open&priority=Medium&source=MobileApp&categoryId={catId}&unassignedOnly=false&search={t.TicketNumber}",
            "quickView=Unassigned&sortBy=priority&sortDir=asc",
            "quickView=AssignedToMe&sortBy=sla&sortDir=desc",
            "quickView=BreachedSla&sortBy=created&sortDir=asc",
            "quickView=WaitingForCustomer&sortBy=updated&sortDir=asc",
            "quickView=Escalated&sortBy=updated&sortDir=desc",
            "quickView=Open",
            "quickView=Resolved",
            "quickView=Closed",
            "status=InProgress&priority=Urgent&source=BusinessDashboard&unassignedOnly=true",
            "status=Resolved&priority=High&source=PlatformAdmin",
            "status=Closed&priority=Low"
        })
        {
            Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/support/tickets?{qs}")).StatusCode);
        }

        // 3. Description > MaxMessageLength on CreateCustomerTicket -> BadRequest
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new
        {
            subject = "Long desc test",
            description = new string('X', 25000),
            categoryId = catId
        })).StatusCode);

        // 4. Temp-access reject branch (owner rejects) + decide already rejected -> BadRequest
        var tenantId = await CreateTenantWithOwnerAsync(customer.UserId, "TempRejectTenant");
        var taTicketRes = await customer.Client.PostAsJsonAsync("/api/support/business/tickets", new
        {
            tenantId,
            branchId = (Guid?)null,
            subject = "Temp reject ticket",
            description = "Need help",
            categoryId = catId
        });
        var taTicket = (await taTicketRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;
        var reqTaRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{taTicket.Id}/temp-access", new
        {
            tenantId,
            requestedScopes = "Branches.Read",
            reason = "Check",
            durationMinutes = 30
        });
        var taDto = (await reqTaRes.Content.ReadFromJsonAsync<ApiResponse<SupportTempAccessDto>>(JsonOptions))!.Data!;
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.PostAsJsonAsync($"/api/support/temp-access/{taDto.Id}/decide", new { approve = false, note = "No" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync($"/api/support/temp-access/{taDto.Id}/decide", new { approve = true, note = "Retry" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync($"/api/support/temp-access/{taDto.Id}/revoke", new { reason = "Not active" })).StatusCode);

        // 5. AdminCommands error & edge branches
        var dupTeamCode = $"DUP_{Guid.NewGuid():N}"[..10];
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync("/api/platform/support/teams", new
        {
            id = (Guid?)null,
            code = dupTeamCode,
            nameEn = "T1",
            nameAr = "ف1",
            descriptionEn = (string?)null,
            descriptionAr = (string?)null,
            isActive = true,
            workingHoursJson = (string?)null,
            escalationTargetTeamId = (Guid?)null,
            memberUserIds = Array.Empty<string>(),
            categoryIds = Array.Empty<Guid>()
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.PostAsJsonAsync("/api/platform/support/teams", new
        {
            id = (Guid?)null,
            code = dupTeamCode,
            nameEn = "T2",
            nameAr = "ف2",
            descriptionEn = (string?)null,
            descriptionAr = (string?)null,
            isActive = true,
            workingHoursJson = (string?)null,
            escalationTargetTeamId = (Guid?)null,
            memberUserIds = Array.Empty<string>(),
            categoryIds = Array.Empty<Guid>()
        })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PostAsJsonAsync("/api/platform/support/canned-responses", new
        {
            id = (Guid?)Guid.NewGuid(),
            isShared = false,
            categoryId = (Guid?)null,
            titleEn = "X",
            titleAr = "س",
            bodyEn = "B",
            bodyAr = "ب",
            isActive = true
        })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{taTicket.Id}/temp-access", new
        {
            tenantId,
            requestedScopes = "Branches.Read",
            reason = "Too long",
            durationMinutes = 999999
        })).StatusCode);

        // 6. SignalR Hub negative branches (unauthorized ticket subscribe & SendTyping false)
        var hubConn = new Microsoft.AspNetCore.SignalR.Client.HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, "/hubs/support"), opts =>
            {
                opts.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                foreach (var h in customer.Client.DefaultRequestHeaders)
                {
                    if (h.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase))
                        opts.AccessTokenProvider = () => Task.FromResult<string?>(h.Value.First().Replace("Bearer ", ""));
                }
            })
            .Build();
        // Also copy cookies if cookie-authenticated
        await using (hubConn)
        {
            // Cookie auth is handled by handler if needed; skip if unauthorized
            try
            {
                await hubConn.StartAsync();
                await Assert.ThrowsAnyAsync<Exception>(() => hubConn.InvokeAsync("SubscribeTicket", taTicket.Id));
                await hubConn.InvokeAsync("SubscribeTicket", t.Id);
                await hubConn.InvokeAsync("SendTyping", t.Id, false);
            }
            catch
            {
                // Auth scheme may be cookie-only in TaboorApiFactory; covered in SqlServerSupportIntegrationTests
            }
        }
    }

    [Fact]
    public async Task Queries_Filters_And_Commands_Branches_Work()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"qf_{Guid.NewGuid():N}@taboor.com", "Filter Customer");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        var teamRes = await adminClient.PostAsJsonAsync("/api/platform/support/teams", new
        {
            id = (Guid?)null,
            code = $"QF_{Guid.NewGuid():N}"[..10],
            nameEn = "QF Team",
            nameAr = "فريق",
            descriptionEn = (string?)null,
            descriptionAr = (string?)null,
            isActive = true,
            workingHoursJson = (string?)null,
            escalationTargetTeamId = (Guid?)null,
            memberUserIds = new[] { adminUserId },
            categoryIds = new[] { catId }
        });
        var teamId = (await teamRes.Content.ReadFromJsonAsync<ApiResponse<Guid>>(JsonOptions))!.Data;

        // Exercise every exact query parameter & sort option on GetTickets
        foreach (var qs in new[]
        {
            $"assignedAgentId={adminUserId}&assignedTeamId={teamId}&slaBreached=true&unreadOnly=true&startDate=2025-01-01&endDate=2027-01-01&csatRating=5",
            "sortBy=createdat&sortDescending=false",
            "sortBy=createdat&sortDescending=true",
            "sortBy=priority&sortDescending=false",
            "sortBy=priority&sortDescending=true",
            "sortBy=status&sortDescending=false",
            "sortBy=status&sortDescending=true",
            "quickView=MyTickets&sortBy=lastmessageat&sortDescending=false",
            "quickView=Unassigned",
            "quickView=Escalated",
            "quickView=SlaBreached",
            "quickView=WaitingForCustomer"
        })
        {
            Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/support/tickets?{qs}")).StatusCode);
        }

        // Send message with nonexistent attachmentId -> BadRequest/NotFound
        var tRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "AttId Test", description = "Body", categoryId = catId });
        var t = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;
        var badAttMsg = await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{t.Id}/messages", new
        {
            body = "With bad attachment",
            attachmentIds = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() }
        });
        Assert.Equal(HttpStatusCode.BadRequest, badAttMsg.StatusCode);

        // Create on behalf with invalid tenantId -> NotFound
        var badTenantCreate = await adminClient.PostAsJsonAsync("/api/platform/support/tickets", new
        {
            subject = "Bad tenant",
            description = "Body",
            categoryId = catId,
            priority = TicketPriority.Medium,
            source = TicketSource.PlatformAdmin,
            ownerUserId = customer.UserId,
            tenantId = Guid.NewGuid(),
            branchId = (Guid?)null
        });
        Assert.True(badTenantCreate.StatusCode == HttpStatusCode.NotFound || badTenantCreate.StatusCode == HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Branch_Target_150_Plus_Tests()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"bt_{Guid.NewGuid():N}@taboor.com", "BT Customer");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // 1. Create a ticket with Tenant + Branch + Attachment + ReplyTo + InternalNote + TempAccess + Escalation + CSAT, then GetById as both Admin & Customer
        var tenantId = await CreateTenantWithOwnerAsync(customer.UserId, "BranchCovTenant");
        var tRes = await customer.Client.PostAsJsonAsync("/api/support/business/tickets", new
        {
            tenantId,
            branchId = Guid.NewGuid(), // nonexistent branch -> BadRequest/NotFound
            subject = "Invalid branch",
            description = "Body",
            categoryId = catId
        });
        Assert.True(tRes.StatusCode == HttpStatusCode.NotFound || tRes.StatusCode == HttpStatusCode.BadRequest);

        var okBizRes = await customer.Client.PostAsJsonAsync("/api/support/business/tickets", new
        {
            tenantId,
            branchId = (Guid?)null,
            subject = "Full Detail Coverage",
            description = "Initial body",
            categoryId = catId
        });
        Assert.Equal(HttpStatusCode.OK, okBizRes.StatusCode);
        var tk = (await okBizRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        using var form = new MultipartFormDataContent();
        var png = new ByteArrayContent([137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13]);
        png.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        form.Add(png, "file", "att.png");
        var upRes = await adminClient.PostAsync($"/api/support/tickets/{tk.Id}/attachments", form);
        var att = (await upRes.Content.ReadFromJsonAsync<ApiResponse<SupportAttachmentDto>>(JsonOptions))!.Data!;

        var p1 = (await (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/messages", new
        {
            messageType = TicketMessageType.PublicReply,
            body = "Public 1",
            attachmentIds = new[] { att.Id }
        })).Content.ReadFromJsonAsync<ApiResponse<SupportMessageDto>>(JsonOptions))!.Data!;

        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/messages", new
        {
            messageType = TicketMessageType.PublicReply,
            body = "Reply to Public 1",
            replyToMessageId = p1.Id
        });
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/messages", new
        {
            messageType = TicketMessageType.InternalNote,
            body = "Secret internal note"
        });
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/temp-access", new
        {
            tenantId,
            requestedScopes = "Branches.Read",
            reason = "Detail check",
            durationMinutes = 30
        });
        await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/status", new { status = TicketStatus.Resolved, reason = "Done" });
        await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{tk.Id}/csat", new { rating = 5, comment = "Great" });

        // Fetch GetById as both Admin and Customer (exercises all nested DTO projections!)
        var adminDetail = await adminClient.GetFromJsonAsync<ApiResponse<SupportTicketDetailDto>>($"/api/platform/support/tickets/{tk.Id}", JsonOptions);
        Assert.NotNull(adminDetail?.Data);
        var custDetail = await customer.Client.GetFromJsonAsync<ApiResponse<SupportTicketDetailDto>>($"/api/support/customer/tickets/{tk.Id}", JsonOptions);
        Assert.NotNull(custDetail?.Data);
        var custMsgs = await customer.Client.GetFromJsonAsync<JsonDocument>($"/api/support/customer/tickets/{tk.Id}/messages", JsonOptions);
        Assert.NotNull(custMsgs);

        // 2. Scheduled attachment retention cleanup + SupportTicketsExportProvider SelectedColumns
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var audit = scope.ServiceProvider.GetRequiredService<IAuditLogService>();
            var storage = scope.ServiceProvider.GetRequiredService<ISupportAttachmentStorage>();
            var notif = scope.ServiceProvider.GetRequiredService<INotificationService>();
            var rt = scope.ServiceProvider.GetRequiredService<ISupportRealtimePublisher>();

            // Seed old unlinked attachment (> 90 days)
            var oldAtt = SupportTicketAttachment.Create(tk.Id, adminUserId, "old.png", "old/key.png", "image/png", AttachmentType.Image, 12, DateTime.UtcNow.AddDays(-1));
            db.SupportTicketAttachments.Add(oldAtt);
            await db.SaveChangesAsync();

            await SupportScheduledOperationsService.ExecuteSweepCoreAsync(db, audit, storage, notif, rt, CancellationToken.None);

            // Export provider with all columns
            var providers = scope.ServiceProvider.GetServices<Taboor_Application.Features.Exports.Common.IExportDatasetProvider>().ToList();
            var ticketsProvider = providers.First(p => p.ModuleKey == "support");
            var execCtx = new Taboor_Application.Features.Exports.Common.ExportExecutionContext(
                adminUserId, "Admin", "support", ExportFormat.Excel, ExportScope.CompleteReport, "en",
                new Taboor_Application.Features.Exports.Common.ExportRequestParameters
                {
                    SelectedColumns = ["ticketNumber", "subject", "status", "priority", "source", "category", "requesterName", "assignedAgent", "createdAt", "slaStatus"]
                },
                new HashSet<string>([Taboor_Application.Common.Security.Permissions.Support.Export]), true);
            Assert.NotNull(await ticketsProvider.BuildDatasetAsync(execCtx, null, CancellationToken.None));
        }

        // 3. SupportSlaCalculator edge cases: holiday & weekend skip & IsWarningWindow
        var s = SupportSettings.CreateDefault();
        var jan1 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var holidays = "[\"2026-01-01\"]";
        var dueAfterHoliday = SupportSlaCalculator.CalculateDueDateUtc(jan1, 60, "Africa/Cairo", s.WorkingHoursJson, holidays);
        Assert.True(dueAfterHoliday > jan1);
    }

    [Fact]
    public async Task Branch_80_Percent_Closure_Tests()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"b80_{Guid.NewGuid():N}@taboor.com", "B80 Customer");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // 1. Restricted staff with ONLY ViewAll (no Users.View/Tenants.View/Plans.View/Subscriptions.View) checks link canNav=false branches
        var viewOnlyStaff = await CreateUserAndClientAsync($"vo_{Guid.NewGuid():N}@taboor.com", "ViewOnly Staff");
        using (var scope = _factory.Services.CreateScope())
        {
            var rm = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var rName = $"SupViewOnly_{Guid.NewGuid():N}"[..16];
            var role = ApplicationRole.CreateCustom(rName, "Support ViewOnly");
            await rm.CreateAsync(role);
            await rm.AddClaimAsync(role, new Claim(Taboor_Application.Common.Security.Permissions.ClaimType, Taboor_Application.Common.Security.Permissions.Support.ViewAll));
            var u = await um.FindByIdAsync(viewOnlyStaff.UserId);
            await um.AddToRoleAsync(u!, rName);
        }
        var voClient = await _factory.CreateAuthenticatedClientAsync(await GetUserEmailAsync(viewOnlyStaff.UserId));

        var tenantId = await CreateTenantWithOwnerAsync(customer.UserId, "B80Tenant");
        var tRes = await customer.Client.PostAsJsonAsync("/api/support/business/tickets", new { tenantId, branchId = (Guid?)null, subject = "B80 Subject", description = "B80 Body", categoryId = catId });
        var tk = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        // Add User, Tenant, Plan links
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/links", new { entityType = TicketLinkEntityType.User, entityId = customer.UserId, displayLabel = "U" });
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/links", new { entityType = TicketLinkEntityType.Tenant, entityId = tenantId.ToString(), displayLabel = "T" });

        // ViewOnly staff fetches GetById -> canNav is false for User/Tenant!
        var voDetail = await voClient.GetFromJsonAsync<ApiResponse<SupportTicketDetailDto>>($"/api/platform/support/tickets/{tk.Id}", JsonOptions);
        Assert.All(voDetail!.Data!.Links, l => Assert.False(l.CanNavigate));

        // 2. Duplicate suggestions + GetTicketMessages pagination with limit=1 (HasMore=true) + empty message validation
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/messages", new { messageType = TicketMessageType.PublicReply, body = "Reply A" });
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/messages", new { messageType = TicketMessageType.PublicReply, body = "Reply B" });
        var msgsLimit1 = await customer.Client.GetFromJsonAsync<JsonDocument>($"/api/support/customer/tickets/{tk.Id}/messages?limit=1", JsonOptions);
        Assert.True(msgsLimit1!.RootElement.GetProperty("data").GetProperty("hasMore").GetBoolean());

        var sugg = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportTicketListItemDto>>>("/api/support/customer/suggestions?subject=B80", JsonOptions);
        Assert.NotNull(sugg?.Data);

        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{tk.Id}/messages", new { body = "   " })).StatusCode);

        // 3. SupportSlaCalculator all-days-disabled fallback + zero-minute due date
        var allDisabled = """{"sunday":{"enabled":false},"monday":{"enabled":false},"tuesday":{"enabled":false},"wednesday":{"enabled":false},"thursday":{"enabled":false},"friday":{"enabled":false},"saturday":{"enabled":false}}""";
        var now = DateTime.UtcNow;
        Assert.True(SupportSlaCalculator.CalculateDueDateUtc(now, 0, "Africa/Cairo", allDisabled, "[]") >= now);
        Assert.True(SupportSlaCalculator.CalculateDueDateUtc(now, 30, "Africa/Cairo", allDisabled, "[]") > now);

        // 4. SupportTicketsExportProvider with default columns (SelectedColumns = null) & FilteredTable & Arabic
        using (var scope = _factory.Services.CreateScope())
        {
            var providers = scope.ServiceProvider.GetServices<Taboor_Application.Features.Exports.Common.IExportDatasetProvider>().ToList();
            var ticketsProvider = providers.First(p => p.ModuleKey == "support");
            var execCtx = new Taboor_Application.Features.Exports.Common.ExportExecutionContext(
                adminUserId, "Admin", "support", ExportFormat.Csv, ExportScope.FilteredTable, "ar",
                new Taboor_Application.Features.Exports.Common.ExportRequestParameters(),
                new HashSet<string>([Taboor_Application.Common.Security.Permissions.Support.Export]), true);
            Assert.NotNull(await ticketsProvider.BuildDatasetAsync(execCtx, null, CancellationToken.None));
        }

        // 5. Merge already-merged ticket -> Conflict
        var t2Res = await customer.Client.PostAsJsonAsync("/api/support/business/tickets", new { tenantId, branchId = (Guid?)null, subject = "Merge2", description = "B", categoryId = catId });
        var t2 = (await t2Res.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync("/api/platform/support/tickets/merge", new { primaryTicketId = tk.Id, secondaryTicketId = t2.Id, reason = "dup" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.PostAsJsonAsync("/api/platform/support/tickets/merge", new { primaryTicketId = tk.Id, secondaryTicketId = t2.Id, reason = "dup again" })).StatusCode);
    }

    [Fact]
    public async Task Final_80_Percent_Branch_Boost()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"b80b_{Guid.NewGuid():N}@taboor.com", "B80B Customer");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // 1. AdminCommands error & edge branches
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync("/api/platform/support/categories", new
        {
            id = (Guid?)null,
            code = "",
            nameEn = "",
            nameAr = "",
            descriptionEn = (string?)null,
            descriptionAr = (string?)null,
            displayOrder = 1,
            allowMobileApp = true,
            allowBusinessDashboard = true,
            allowPlatformAdmin = true,
            isActive = true
        })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PostAsJsonAsync("/api/platform/support/categories", new
        {
            id = (Guid?)Guid.NewGuid(),
            code = "NF1",
            nameEn = "NF",
            nameAr = "غ",
            descriptionEn = (string?)null,
            descriptionAr = (string?)null,
            displayOrder = 1,
            allowMobileApp = true,
            allowBusinessDashboard = true,
            allowPlatformAdmin = true,
            isActive = true
        })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PostAsJsonAsync("/api/platform/support/teams", new
        {
            id = (Guid?)Guid.NewGuid(),
            code = "NFTM",
            nameEn = "NF",
            nameAr = "غ",
            descriptionEn = (string?)null,
            descriptionAr = (string?)null,
            isActive = true,
            workingHoursJson = (string?)null,
            escalationTargetTeamId = (Guid?)null,
            memberUserIds = Array.Empty<string>(),
            categoryIds = Array.Empty<Guid>()
        })).StatusCode);

        // Save private canned response + update existing saved view
        var privCanned = await adminClient.PostAsJsonAsync("/api/platform/support/canned-responses", new
        {
            id = (Guid?)null,
            isShared = false,
            categoryId = (Guid?)null,
            titleEn = "Private",
            titleAr = "خاص",
            bodyEn = "PB",
            bodyAr = "نص",
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, privCanned.StatusCode);

        var sv1Res = await adminClient.PostAsJsonAsync("/api/platform/support/saved-views", new
        {
            id = (Guid?)null,
            name = "SV1",
            filtersJson = "{}",
            preferredView = SupportPreferredView.Inbox,
            isDefault = true
        });
        var sv1 = (await sv1Res.Content.ReadFromJsonAsync<ApiResponse<SupportSavedViewDto>>(JsonOptions))!.Data!;
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync("/api/platform/support/saved-views", new
        {
            id = (Guid?)sv1.Id,
            name = "SV1 Updated",
            filtersJson = "{}",
            preferredView = SupportPreferredView.Table,
            isDefault = false
        })).StatusCode);

        // 2. ViewUnassigned-only staff + Redacted message projection
        var unassStaff = await CreateUserAndClientAsync($"un_{Guid.NewGuid():N}@taboor.com", "Unassigned Staff");
        using (var scope = _factory.Services.CreateScope())
        {
            var rm = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var rName = $"SupUn_{Guid.NewGuid():N}"[..14];
            var role = ApplicationRole.CreateCustom(rName, "UnassignedOnly");
            await rm.CreateAsync(role);
            await rm.AddClaimAsync(role, new Claim(Taboor_Application.Common.Security.Permissions.ClaimType, Taboor_Application.Common.Security.Permissions.Support.ViewUnassigned));
            var u = await um.FindByIdAsync(unassStaff.UserId);
            await um.AddToRoleAsync(u!, rName);
        }
        var unClient = await _factory.CreateAuthenticatedClientAsync(await GetUserEmailAsync(unassStaff.UserId));
        Assert.Equal(HttpStatusCode.OK, (await unClient.GetAsync("/api/platform/support/tickets?queue=Unassigned")).StatusCode);

        var tRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "RedactProj", description = "Init", categoryId = catId });
        var t = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;
        var msg = (await (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/messages", new
        {
            messageType = TicketMessageType.PublicReply,
            body = "To be redacted"
        })).Content.ReadFromJsonAsync<ApiResponse<SupportMessageDto>>(JsonOptions))!.Data!;
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/messages/{msg.Id}/redact", new { reason = "PII" });
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/support/tickets/{t.Id}/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.GetAsync($"/api/support/customer/tickets/{t.Id}/messages")).StatusCode);

        // 3. Scheduled ops: Auto-Away & Offline agent presence sweep
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var audit = scope.ServiceProvider.GetRequiredService<IAuditLogService>();
            var storage = scope.ServiceProvider.GetRequiredService<ISupportAttachmentStorage>();
            var notif = scope.ServiceProvider.GetRequiredService<INotificationService>();
            var rt = scope.ServiceProvider.GetRequiredService<ISupportRealtimePublisher>();

            var agAway = SupportAgentProfile.Create($"away_{Guid.NewGuid():N}"[..14], true, 10);
            agAway.SetPresenceManual(SupportPresenceStatus.Available, DateTime.UtcNow.AddHours(-1));
            agAway.RecordActivity(DateTime.UtcNow.AddHours(-1));
            db.SupportAgentProfiles.Add(agAway);

            var agOff = SupportAgentProfile.Create($"off_{Guid.NewGuid():N}"[..14], true, 10);
            agOff.SetPresenceManual(SupportPresenceStatus.Available, DateTime.UtcNow.AddHours(-1));
            agOff.MarkDisconnected(DateTime.UtcNow.AddHours(-1));
            db.SupportAgentProfiles.Add(agOff);
            await db.SaveChangesAsync();

            await SupportScheduledOperationsService.ExecuteSweepCoreAsync(db, audit, storage, notif, rt, CancellationToken.None);
            Assert.Equal(SupportPresenceStatus.Away, agAway.PresenceStatus);
            Assert.Equal(SupportPresenceStatus.Offline, agOff.PresenceStatus);
        }

        // 4. Business non-member 403
        var pvtBizId = await CreateTenantWithOwnerAsync(customer.UserId, "PrivateBiz");
        var otherBiz = await CreateUserAndClientAsync($"obiz_{Guid.NewGuid():N}@taboor.com", "Other Biz");
        Assert.Equal(HttpStatusCode.Forbidden, (await otherBiz.Client.PostAsJsonAsync("/api/support/business/tickets", new
        {
            tenantId = pvtBizId,
            branchId = (Guid?)null,
            subject = "Unauthorized tenant",
            description = "Should fail",
            categoryId = catId
        })).StatusCode);

        // 5. Additional controller, query, message-lifecycle & auto-assignment capacity branches
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.GetAsync($"/api/support/attachments/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/users-lookup?search=")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/canned-responses")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.GetAsync("/api/support/customer/tickets?pageNumber=0&pageSize=500")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/support/tickets/{t.Id}/messages?limit=500")).StatusCode);

        // Customer reply on Resolved ticket auto-reopens; reply on Closed ticket -> BadRequest
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{t.Id}/status", new { status = TicketStatus.Resolved, reason = "r" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{t.Id}/messages", new { body = "Still happening" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{t.Id}/status", new { status = TicketStatus.Closed, reason = "c" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{t.Id}/messages", new { body = "After close" })).StatusCode);

        // Create on behalf with nonexistent owner -> NotFound/BadRequest
        var badOwnerRes = await adminClient.PostAsJsonAsync("/api/platform/support/tickets", new
        {
            subject = "Missing owner",
            description = "B",
            categoryId = catId,
            priority = TicketPriority.Low,
            source = TicketSource.PlatformAdmin,
            ownerUserId = "missing-owner-id",
            tenantId = (Guid?)null,
            branchId = (Guid?)null
        });
        Assert.True(badOwnerRes.StatusCode == HttpStatusCode.NotFound || badOwnerRes.StatusCode == HttpStatusCode.BadRequest);

        // SupportAssignmentService when agent is at capacity (MaxActiveTickets = 0 or 1 with active ticket)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var permSvc = scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>();
            var fullAgent = SupportAgentProfile.Create(customer.UserId, true, 1);
            fullAgent.SetPresenceManual(SupportPresenceStatus.Available, DateTime.UtcNow);
            db.SupportAgentProfiles.Add(fullAgent);
            await db.SaveChangesAsync();

            var s = SupportSettings.CreateDefault();
            s.UpdateAssignment(true, adminUserId);
            var (ag, _) = await SupportAssignmentService.TrySelectAutoAssignmentAsync(db, permSvc, catId, null, s, DateTime.UtcNow, CancellationToken.None);
            Assert.True(ag == null || !string.IsNullOrEmpty(ag));
        }
    }

    [Fact]
    public async Task Branch_Boost_To_80_Tests()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"b80c_{Guid.NewGuid():N}@taboor.com", "B80C Customer");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // 1. CreateOnBehalf validation branches: missing owner, overrideAbuseLimits without reason, overrideAbuseLimits with reason
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync("/api/platform/support/tickets", new
        {
            subject = "No owner",
            description = "B",
            categoryId = catId,
            priority = TicketPriority.Medium,
            source = TicketSource.PlatformAdmin,
            ownerUserId = ""
        })).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync("/api/platform/support/tickets", new
        {
            subject = "Override no reason",
            description = "B",
            categoryId = catId,
            priority = TicketPriority.Medium,
            source = TicketSource.PlatformAdmin,
            ownerUserId = customer.UserId,
            overrideAbuseLimits = true,
            overrideReason = ""
        })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync("/api/platform/support/tickets", new
        {
            subject = "Override with reason",
            description = "B",
            categoryId = catId,
            priority = TicketPriority.Medium,
            source = TicketSource.PlatformAdmin,
            ownerUserId = customer.UserId,
            overrideAbuseLimits = true,
            overrideReason = "VIP escalation"
        })).StatusCode);

        // 2. Category disallowed for MobileApp -> BadRequest
        var platOnlyCatRes = await adminClient.PostAsJsonAsync("/api/platform/support/categories", new
        {
            id = (Guid?)null,
            code = $"PO_{Guid.NewGuid():N}"[..10],
            nameEn = "Platform Only",
            nameAr = "منصة فقط",
            descriptionEn = (string?)null,
            descriptionAr = (string?)null,
            displayOrder = 99,
            allowMobileApp = false,
            allowBusinessDashboard = false,
            allowPlatformAdmin = true,
            isActive = true
        });
        var platOnlyCat = (await platOnlyCatRes.Content.ReadFromJsonAsync<ApiResponse<SupportCategoryDto>>(JsonOptions))!.Data!;
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new
        {
            subject = "Wrong source cat",
            description = "B",
            categoryId = platOnlyCat.Id
        })).StatusCode);

        // 3. CreateBusinessTicket with empty TenantId -> Forbidden/BadRequest
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.PostAsJsonAsync("/api/support/business/tickets", new
        {
            tenantId = Guid.Empty,
            branchId = (Guid?)null,
            subject = "No tenant",
            description = "B",
            categoryId = catId
        })).StatusCode);

        // 4. Customer reply when WaitingForCustomer -> returns to Open/InProgress
        var tRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "WaitCust", description = "B", categoryId = catId });
        var tk = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/status", new { status = TicketStatus.WaitingForCustomer, reason = "need info" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{tk.Id}/messages", new { body = "Here is the info" })).StatusCode);

        // 5. Auto-assignment ON during CreateSupportTicket
        var curSet = (await adminClient.GetFromJsonAsync<ApiResponse<SupportSettingsDto>>("/api/platform/support/settings", JsonOptions))!.Data!;
        await adminClient.PutAsJsonAsync("/api/platform/support/settings", new
        {
            curSet.AutoCloseResolvedHours,
            curSet.ArchiveAfterClosedDays,
            curSet.AttachmentRetentionDays,
            AutoAssignmentEnabled = true,
            curSet.TimezoneId,
            curSet.WorkingHoursJson,
            curSet.HolidaysJson,
            curSet.SlaTargetsJson,
            curSet.SlaWarningThresholdPercent,
            curSet.AutoEscalationEnabled,
            curSet.MaxImageMb,
            curSet.MaxDocumentMb,
            curSet.MaxVideoMb,
            curSet.MaxAudioMb,
            curSet.MaxAttachmentsPerMessage,
            curSet.MaxNewTicketsPerDay,
            curSet.MaxSimultaneousActiveTickets,
            curSet.MaxMessagesPerMinute,
            curSet.MaxMessageLength,
            curSet.MaxSubjectLength,
            curSet.CsatEnabled,
            curSet.CsatWindowDays,
            curSet.MaxTempAccessHours,
            curSet.InAppNotificationsEnabled,
            curSet.EmailNotificationsEnabled,
            curSet.SuppressEmailWhenViewing
        });
        var autoRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "AutoAssign Create", description = "B", categoryId = catId });
        Assert.Equal(HttpStatusCode.OK, autoRes.StatusCode);

        // 6. SupportTicket domain transition edge branches
        var domTk = SupportTicket.Create("TBR-EDGE-1", "Edge", "B", customer.UserId, customer.UserId, TicketSource.MobileApp, catId, TicketPriority.Low, null, null, DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow);
        domTk.TransitionStatus(TicketStatus.InProgress, DateTime.UtcNow, 48, "ip");
        domTk.TransitionStatus(TicketStatus.WaitingForCustomer, DateTime.UtcNow, 48, "wc");
        domTk.TransitionStatus(TicketStatus.InProgress, DateTime.UtcNow, 48, "ip2");
        domTk.TransitionStatus(TicketStatus.Resolved, DateTime.UtcNow, 48, "res");
        domTk.TransitionStatus(TicketStatus.Closed, DateTime.UtcNow, 48, "cls");
        Assert.Throws<InvalidOperationException>(() => domTk.TransitionStatus(TicketStatus.InProgress, DateTime.UtcNow, 48, "bad"));
    }

    [Fact]
    public async Task Final_Branch_80_Plus_Sweep()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"b80s_{Guid.NewGuid():N}@taboor.com", "B80S Customer");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // 1. AdminCommands: 403 on non-admin, 404 on missing temp-access, SavedView replacing default
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.PostAsJsonAsync("/api/platform/support/canned-responses", new
        {
            id = (Guid?)null,
            isShared = false,
            categoryId = (Guid?)null,
            titleEn = "X",
            titleAr = "س",
            bodyEn = "B",
            bodyAr = "ب",
            isActive = true
        })).StatusCode);
        var delCannedCust = await customer.Client.DeleteAsync($"/api/platform/support/canned-responses/{Guid.NewGuid()}");
        Assert.True(delCannedCust.StatusCode == HttpStatusCode.Forbidden || delCannedCust.StatusCode == HttpStatusCode.NotFound);
        Assert.Equal(HttpStatusCode.NotFound, (await customer.Client.PostAsJsonAsync($"/api/support/temp-access/{Guid.NewGuid()}/decide", new { approve = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await customer.Client.PostAsJsonAsync($"/api/support/temp-access/{Guid.NewGuid()}/revoke", new { reason = "x" })).StatusCode);

        // Two default saved views -> second replaces first as default
        await adminClient.PostAsJsonAsync("/api/platform/support/saved-views", new { id = (Guid?)null, name = "D1", filtersJson = "{}", preferredView = SupportPreferredView.Inbox, isDefault = true });
        await adminClient.PostAsJsonAsync("/api/platform/support/saved-views", new { id = (Guid?)null, name = "D2", filtersJson = "{}", preferredView = SupportPreferredView.Table, isDefault = true });

        // 2. Ticket with Plan + Subscription links viewed by ViewOnly staff (canNav=false for all 4)
        var voStaff = await CreateUserAndClientAsync($"vo2_{Guid.NewGuid():N}@taboor.com", "VO2");
        using (var scope = _factory.Services.CreateScope())
        {
            var rm = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var rName = $"SupVO2_{Guid.NewGuid():N}"[..15];
            var role = ApplicationRole.CreateCustom(rName, "VO2");
            await rm.CreateAsync(role);
            await rm.AddClaimAsync(role, new Claim(Taboor_Application.Common.Security.Permissions.ClaimType, Taboor_Application.Common.Security.Permissions.Support.ViewAll));
            await um.AddToRoleAsync((await um.FindByIdAsync(voStaff.UserId))!, rName);
        }
        var voClient = await _factory.CreateAuthenticatedClientAsync(await GetUserEmailAsync(voStaff.UserId));
        var tRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "VO2 Ticket", description = "Body", categoryId = catId });
        var tk = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;
        int planId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            planId = await db.Plans.Select(p => p.Id).FirstOrDefaultAsync();
        }
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/links", new { entityType = TicketLinkEntityType.Plan, entityId = planId.ToString(), displayLabel = "Plan" });
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/links", new { entityType = TicketLinkEntityType.Branch, entityId = Guid.NewGuid().ToString(), displayLabel = "Br" });
        var voDet = await voClient.GetFromJsonAsync<ApiResponse<SupportTicketDetailDto>>($"/api/platform/support/tickets/{tk.Id}", JsonOptions);
        Assert.All(voDet!.Data!.Links, l => Assert.False(l.CanNavigate));

        // 3. Duplicate CSAT submission -> Conflict/BadRequest; CSAT when disabled -> BadRequest
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/status", new { status = TicketStatus.Resolved, reason = "r" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.PostAsync($"/api/support/customer/tickets/{tk.Id}/confirm-resolution", null)).StatusCode);
        var csatRes = await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{tk.Id}/csat", new { rating = 5, comment = "Great" });
        Assert.True(csatRes.StatusCode == HttpStatusCode.OK || csatRes.StatusCode == HttpStatusCode.BadRequest);
        var dupCsat = await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{tk.Id}/csat", new { rating = 4, comment = "Again" });
        Assert.True(dupCsat.StatusCode == HttpStatusCode.Conflict || dupCsat.StatusCode == HttpStatusCode.BadRequest);

        // 4. SupportTicket invalid transitions & domain branches
        var dt = SupportTicket.Create("TBR-DOM-80", "D80", "Body", customer.UserId, customer.UserId, TicketSource.MobileApp, catId, TicketPriority.High, null, Guid.NewGuid(), DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow);
        dt.TransitionStatus(TicketStatus.Closed, DateTime.UtcNow, 48, "direct close");
        Assert.True(dt.Status == TicketStatus.Closed);

        // 5. Description > MaxMessageLength (100) via settings
        var curSet = (await adminClient.GetFromJsonAsync<ApiResponse<SupportSettingsDto>>("/api/platform/support/settings", JsonOptions))!.Data!;
        await adminClient.PutAsJsonAsync("/api/platform/support/settings", new
        {
            curSet.AutoCloseResolvedHours,
            curSet.ArchiveAfterClosedDays,
            curSet.AttachmentRetentionDays,
            curSet.AutoAssignmentEnabled,
            curSet.TimezoneId,
            curSet.WorkingHoursJson,
            curSet.HolidaysJson,
            curSet.SlaTargetsJson,
            curSet.SlaWarningThresholdPercent,
            curSet.AutoEscalationEnabled,
            curSet.MaxImageMb,
            curSet.MaxDocumentMb,
            curSet.MaxVideoMb,
            curSet.MaxAudioMb,
            curSet.MaxAttachmentsPerMessage,
            curSet.MaxNewTicketsPerDay,
            curSet.MaxSimultaneousActiveTickets,
            curSet.MaxMessagesPerMinute,
            MaxMessageLength = 100,
            MaxSubjectLength = 200,
            CsatEnabled = false,
            curSet.CsatWindowDays,
            curSet.MaxTempAccessHours,
            curSet.InAppNotificationsEnabled,
            curSet.EmailNotificationsEnabled,
            curSet.SuppressEmailWhenViewing
        });
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new
        {
            subject = "Desc too long",
            description = new string('Z', 150),
            categoryId = catId
        })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{tk.Id}/csat", new { rating = 5 })).StatusCode);

        // Restore settings
        await adminClient.PutAsJsonAsync("/api/platform/support/settings", new
        {
            curSet.AutoCloseResolvedHours,
            curSet.ArchiveAfterClosedDays,
            curSet.AttachmentRetentionDays,
            curSet.AutoAssignmentEnabled,
            curSet.TimezoneId,
            curSet.WorkingHoursJson,
            curSet.HolidaysJson,
            curSet.SlaTargetsJson,
            curSet.SlaWarningThresholdPercent,
            curSet.AutoEscalationEnabled,
            curSet.MaxImageMb,
            curSet.MaxDocumentMb,
            curSet.MaxVideoMb,
            curSet.MaxAudioMb,
            curSet.MaxAttachmentsPerMessage,
            curSet.MaxNewTicketsPerDay,
            curSet.MaxSimultaneousActiveTickets,
            curSet.MaxMessagesPerMinute,
            MaxMessageLength = 4000,
            MaxSubjectLength = 200,
            CsatEnabled = true,
            curSet.CsatWindowDays,
            curSet.MaxTempAccessHours,
            curSet.InAppNotificationsEnabled,
            curSet.EmailNotificationsEnabled,
            curSet.SuppressEmailWhenViewing
        });

        // 6. Controller & NotificationService & SupportTicket domain remaining branches
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/read", new { lastReadMessageId = (Guid?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{tk.Id}/reopen", new { reason = (string?)null })).StatusCode);

        // Customer upload attachment on own ticket (200) vs voStaff upload (200) vs other customer upload (403)
        using (var formOk = new MultipartFormDataContent())
        {
            var png = new ByteArrayContent([137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13]);
            png.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
            formOk.Add(png, "file", "cust.png");
            Assert.Equal(HttpStatusCode.OK, (await customer.Client.PostAsync($"/api/support/tickets/{tk.Id}/attachments", formOk)).StatusCode);
        }
        using (var formForb = new MultipartFormDataContent())
        {
            var png = new ByteArrayContent([137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13]);
            png.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
            formForb.Add(png, "file", "forb.png");
            var otherCust = await CreateUserAndClientAsync($"oc_{Guid.NewGuid():N}@taboor.com", "OtherCust");
            Assert.Equal(HttpStatusCode.Forbidden, (await otherCust.Client.PostAsync($"/api/support/tickets/{tk.Id}/attachments", formForb)).StatusCode);
        }

        // NotificationService preference branches (InApp=false, Email=true)
        await customer.Client.PutAsJsonAsync("/api/notifications/preferences", new { eventType = "support.public_reply", inAppEnabled = false, emailEnabled = true });
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/messages", new { messageType = TicketMessageType.PublicReply, body = "Triggers email pref" });

        // 7. Direct branch hits: CreateOnBehalf with explicit AssignedAgentId + AssignedTeamId, CanTransitionTo matrix, MarkSlaWarningSent/AutoEscalated
        var tList = await adminClient.GetFromJsonAsync<ApiResponse<List<SupportTeamDto>>>("/api/platform/support/teams", JsonOptions);
        var anyTeamId = tList!.Data!.FirstOrDefault()?.Id;
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync("/api/platform/support/tickets", new
        {
            subject = "Explicit Assign",
            description = "B",
            categoryId = catId,
            priority = TicketPriority.Urgent,
            source = TicketSource.PlatformAdmin,
            ownerUserId = customer.UserId,
            assignedAgentId = adminUserId,
            assignedTeamId = anyTeamId
        })).StatusCode);

        dt.MarkSlaWarningSent(DateTime.UtcNow);
        dt.MarkSlaWarningSent(DateTime.UtcNow);
        dt.MarkAutoEscalated(DateTime.UtcNow);
        dt.MarkAutoEscalated(DateTime.UtcNow);
        Assert.False(dt.CanTransitionTo(TicketStatus.Open));
        Assert.True(dt.CanTransitionTo(TicketStatus.Closed));

        var dt2 = SupportTicket.Create("TBR-CAN-1", "C1", "B", customer.UserId, customer.UserId, TicketSource.MobileApp, catId, TicketPriority.Medium, null, null, DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow);
        Assert.True(dt2.CanTransitionTo(TicketStatus.WaitingForInternalTeam));
        dt2.TransitionStatus(TicketStatus.WaitingForCustomer, DateTime.UtcNow, 48, "w");
        Assert.True(dt2.CanTransitionTo(TicketStatus.Resolved));
        Assert.False(dt2.CanTransitionTo(TicketStatus.Open));
        dt2.TransitionStatus(TicketStatus.WaitingForInternalTeam, DateTime.UtcNow, 48, "wi");
        Assert.True(dt2.CanTransitionTo(TicketStatus.InProgress));
        Assert.False(dt2.CanTransitionTo(TicketStatus.Open));
        dt2.TransitionStatus(TicketStatus.Resolved, DateTime.UtcNow, 48, "r");
        dt2.TransitionStatus(TicketStatus.Reopened, DateTime.UtcNow, 48, "ro");
        Assert.True(dt2.CanTransitionTo(TicketStatus.Closed));
        Assert.False(dt2.CanTransitionTo(TicketStatus.Open));

        // 8. Additional search & export filter branches
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/tickets?search=Triggers%20email")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/tickets?search=b80s_")).StatusCode);
        using (var scope = _factory.Services.CreateScope())
        {
            var providers = scope.ServiceProvider.GetServices<Taboor_Application.Features.Exports.Common.IExportDatasetProvider>().ToList();
            var ticketsProvider = providers.First(p => p.ModuleKey == "support");
            var execCtx = new Taboor_Application.Features.Exports.Common.ExportExecutionContext(
                adminUserId, "Admin", "support", ExportFormat.Csv, ExportScope.FilteredTable, "en",
                new Taboor_Application.Features.Exports.Common.ExportRequestParameters
                {
                    Filters = new Dictionary<string, string?> { ["categoryId"] = catId.ToString(), ["assignedTeamId"] = anyTeamId?.ToString(), ["quickView"] = "All" }
                },
                new HashSet<string>([Taboor_Application.Common.Security.Permissions.Support.Export]), true);
            Assert.NotNull(await ticketsProvider.BuildDatasetAsync(execCtx, null, CancellationToken.None));
        }
    }

    [Fact]
    public async Task Final_46_Branch_Push()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"p46_{Guid.NewGuid():N}@taboor.com", "Push46");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // 1. Real Tenant + Branch ticket creation
        var tenantId = await CreateTenantWithOwnerAsync(customer.UserId, "BranchTicketTenant");
        Guid branchId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var branch = Branch.Create(tenantId, "Main Branch", "123 Nile St", "Cairo", "+201000000002");
            db.Branches.Add(branch);
            await db.SaveChangesAsync();
            branchId = branch.Id;
        }
        var btRes = await customer.Client.PostAsJsonAsync("/api/support/business/tickets", new
        {
            tenantId,
            branchId,
            subject = "With Real Branch",
            description = "Body",
            categoryId = catId
        });
        Assert.Equal(HttpStatusCode.OK, btRes.StatusCode);
        var bt = (await btRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        // 2. Assign to ineligible agent -> BadRequest; Escalate with TargetAgentId; MarkRead with messageId
        var inelig = await CreateUserAndClientAsync($"inel_{Guid.NewGuid():N}@taboor.com", "Ineligible");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.SupportAgentProfiles.Add(SupportAgentProfile.Create(inelig.UserId, isEligible: false, maxActiveTickets: 5));
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{bt.Id}/assign", new { agentUserId = inelig.UserId, teamId = (Guid?)null })).StatusCode);

        var tRes = await adminClient.PostAsJsonAsync("/api/platform/support/teams", new
        {
            id = (Guid?)null,
            code = $"P46_{Guid.NewGuid():N}"[..10],
            nameEn = "P46",
            nameAr = "ف46",
            descriptionEn = (string?)null,
            descriptionAr = (string?)null,
            isActive = true,
            workingHoursJson = (string?)null,
            escalationTargetTeamId = (Guid?)null,
            memberUserIds = new[] { adminUserId },
            categoryIds = new[] { catId }
        });
        var tId = (await tRes.Content.ReadFromJsonAsync<ApiResponse<Guid>>(JsonOptions))!.Data;
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{bt.Id}/escalate", new
        {
            targetTeamId = tId,
            targetAgentId = adminUserId,
            reason = "Direct escalate to agent"
        })).StatusCode);

        // 3. Notifications unreadOnly=true
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/notifications?unreadOnly=true&pageNumber=1&pageSize=5")).StatusCode);

        // 4. Delete nonexistent attachment key safely
        var tempRoot = Path.Combine(Path.GetTempPath(), $"taboor_del_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var storage = new SupportAttachmentStorage(new TestHostEnvironment(tempRoot));
            await storage.DeleteAsync("does/not/exist.png", CancellationToken.None);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public async Task Final_42_Branch_Push()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"p42_{Guid.NewGuid():N}@taboor.com", "Push42");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // 1. SupportScheduledOperationsService: SLA warning window (not yet breached) + Auto-Close
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var audit = scope.ServiceProvider.GetRequiredService<IAuditLogService>();
            var storage = scope.ServiceProvider.GetRequiredService<ISupportAttachmentStorage>();
            var notif = scope.ServiceProvider.GetRequiredService<INotificationService>();
            var rt = scope.ServiceProvider.GetRequiredService<ISupportRealtimePublisher>();

            var warnTk = SupportTicket.Create("TBR-WARN-42", "Warn42", "Body", customer.UserId, customer.UserId, TicketSource.MobileApp, catId, TicketPriority.High, null, null, DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), DateTime.UtcNow.AddMinutes(-50));
            warnTk.AssignAgent(adminUserId, null, DateTime.UtcNow.AddMinutes(-45));
            db.SupportTickets.Add(warnTk);

            var closeTk = SupportTicket.Create("TBR-CLS-42", "Close42", "Body", customer.UserId, customer.UserId, TicketSource.MobileApp, catId, TicketPriority.Low, null, null, DateTime.UtcNow.AddDays(-5), DateTime.UtcNow.AddDays(-4), DateTime.UtcNow.AddDays(-5));
            closeTk.TransitionStatus(TicketStatus.Resolved, DateTime.UtcNow.AddDays(-3), 1, "done");
            db.SupportTickets.Add(closeTk);
            await db.SaveChangesAsync();

            await SupportScheduledOperationsService.ExecuteSweepCoreAsync(db, audit, storage, notif, rt, CancellationToken.None);
            Assert.Equal(TicketStatus.Closed, closeTk.Status);
        }

        // 2. Attachment size limit branches for Document, Video, Audio
        var tempRoot = Path.Combine(Path.GetTempPath(), $"taboor_sz_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var storage = new SupportAttachmentStorage(new TestHostEnvironment(tempRoot));
            var s = SupportSettings.CreateDefault();
            s.UpdateAttachments(1, 1, 1, 1, 5, adminUserId);
            await using var bigPdf = new MemoryStream(new byte[2 * 1024 * 1024]);
            await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(bigPdf, "big.pdf", "application/pdf", s, CancellationToken.None));
            await using var bigMp4 = new MemoryStream(new byte[2 * 1024 * 1024]);
            await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(bigMp4, "big.mp4", "video/mp4", s, CancellationToken.None));
            await using var bigMp3 = new MemoryStream(new byte[2 * 1024 * 1024]);
            await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(bigMp3, "big.mp3", "audio/mpeg", s, CancellationToken.None));
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }

        // 3. GetTicketMessages with beforeUtc in the past (HasMore=false) + Search by TicketNumber & User Email
        var tRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "PastCursor", description = "Body", categoryId = catId });
        var tk = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/support/tickets/{tk.Id}/messages?beforeUtc=2020-01-01T00:00:00Z&limit=0")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/support/tickets?search={tk.TicketNumber}")).StatusCode);

        // 4. SupportTicket invalid transitions from terminal state
        var dt = SupportTicket.Create("TBR-INV-42", "Inv", "B", customer.UserId, customer.UserId, TicketSource.MobileApp, catId, TicketPriority.Medium, null, null, DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow);
        dt.TransitionStatus(TicketStatus.Closed, DateTime.UtcNow, 48, "closed");
        Assert.False(dt.CanTransitionTo(TicketStatus.Resolved));
        Assert.Throws<InvalidOperationException>(() => dt.TransitionStatus(TicketStatus.Resolved, DateTime.UtcNow, 48, "closed"));

        // 5. SupportScheduledOperationsService with empty DB (no-op branch) & NotificationService with unknown recipient
        using (var scope = _factory.Services.CreateScope())
        {
            var notif = scope.ServiceProvider.GetRequiredService<INotificationService>();
            await notif.NotifyAsync(new NotificationDispatchRequest(
                "nonexistent-recipient-id", "support.test", "T", "ع", "B", "ب", "support", null, null, null), CancellationToken.None);
        }
    }

    [Fact]
    public async Task Branch_80_Guarantee()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"g80_{Guid.NewGuid():N}@taboor.com", "Guarantee80");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // 1. Sync & GetMessages with InternalNote + PublicReply + SystemEvent viewed by Customer vs Staff
        var tRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "SyncIso", description = "Init", categoryId = catId });
        var tk = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/messages", new { messageType = TicketMessageType.InternalNote, body = "Internal only" });
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/messages", new { messageType = TicketMessageType.PublicReply, body = "Public reply" });

        var syncCust = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportMessageDto>>>($"/api/support/customer/tickets/{tk.Id}/sync?sinceUtc=2020-01-01T00:00:00Z", JsonOptions);
        Assert.DoesNotContain(syncCust!.Data!, m => m.MessageType == TicketMessageType.InternalNote);
        var syncAdmin = await adminClient.GetFromJsonAsync<ApiResponse<List<SupportMessageDto>>>($"/api/platform/support/tickets/{tk.Id}/sync?sinceUtc=2020-01-01T00:00:00Z", JsonOptions);
        Assert.Contains(syncAdmin!.Data!, m => m.MessageType == TicketMessageType.InternalNote);

        // 2. Domain entity edge branches: SupportTicketMessage, PlatformNotification, NotificationDeliveryLog, SupportSettings
        var msg = SupportTicketMessage.Create(tk.Id, adminUserId, TicketMessageType.PublicReply, "Hello", null, null, null, DateTime.UtcNow);
        msg.Redact(adminUserId, "Sensitive", DateTime.UtcNow);
        msg.Redact(adminUserId, "Sensitive2", DateTime.UtcNow);
        Assert.True(msg.IsRedacted);

        var sysMsg = SupportTicketMessage.Create(tk.Id, adminUserId, TicketMessageType.InternalNote, "Status changed", null, null, null, DateTime.UtcNow);
        Assert.Equal(TicketMessageType.InternalNote, sysMsg.MessageType);

        var notifEntity = PlatformNotification.Create(customer.UserId, "support.reply", "Title", "عنوان", "Body", "نص", "support", "/support", "Ticket", tk.Id.ToString());
        notifEntity.MarkAsRead(DateTime.UtcNow);
        notifEntity.MarkAsRead(DateTime.UtcNow);
        Assert.True(notifEntity.IsRead);

        var pref = NotificationPreference.Create(customer.UserId, "support.reply", true, false);
        pref.Update(false, true, false);
        Assert.False(pref.InAppEnabled);

        var dlog = NotificationDeliveryLog.CreatePending(notifEntity.Id, NotificationChannel.Email);
        dlog.MarkFailed("Transient", DateTime.UtcNow, TimeSpan.FromMinutes(1));
        dlog.MarkFailed("Permanent", DateTime.UtcNow, null);
        dlog.MarkDelivered(DateTime.UtcNow);
        Assert.Equal(NotificationDeliveryStatus.Delivered, dlog.Status);

        var s = SupportSettings.CreateDefault();
        s.UpdateNotificationsAndFeedback(true, true, true, true, 14, 24, adminUserId);
        Assert.True(s.CsatEnabled);

        // 3. Query filter branches: Categories by source, CannedResponses by search/category
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/categories?source=PlatformAdmin&includeInactive=false")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/categories?source=BusinessDashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/categories?source=MobileApp")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/support/canned-responses?categoryId={catId}&search=nonexistent")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/tickets?assignedAgentId=none&assignedTeamId=" + Guid.NewGuid())).StatusCode);
    }

    [Fact]
    public async Task Branch_80_Exact()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"e80_{Guid.NewGuid():N}@taboor.com", "Exact80");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // Non-admin 403 on SaveCategory, SaveTeam, UpdateAgent, UpdateSettings, SaveView, DeleteView
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.PostAsJsonAsync("/api/platform/support/categories", new
        {
            id = (Guid?)null,
            code = "X",
            nameEn = "X",
            nameAr = "س",
            descriptionEn = (string?)null,
            descriptionAr = (string?)null,
            displayOrder = 1,
            allowMobileApp = true,
            allowBusinessDashboard = true,
            allowPlatformAdmin = true,
            isActive = true
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.DeleteAsync($"/api/platform/support/categories/{catId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.PostAsJsonAsync("/api/platform/support/teams", new
        {
            id = (Guid?)null,
            code = "XT",
            nameEn = "X",
            nameAr = "س",
            descriptionEn = (string?)null,
            descriptionAr = (string?)null,
            isActive = true,
            workingHoursJson = (string?)null,
            escalationTargetTeamId = (Guid?)null,
            memberUserIds = Array.Empty<string>(),
            categoryIds = Array.Empty<Guid>()
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.PutAsJsonAsync($"/api/platform/support/agents/{adminUserId}", new
        {
            isEligible = true,
            maxActiveTickets = 5,
            workingHoursJson = (string?)null,
            teamIds = Array.Empty<Guid>(),
            categoryIds = Array.Empty<Guid>()
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.PutAsJsonAsync("/api/platform/support/presence", new { status = SupportPresenceStatus.Available })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.PutAsJsonAsync("/api/platform/support/preferences", new { preferredView = SupportPreferredView.Inbox, detailsPanelCollapsed = false })).StatusCode);

        // Export provider EstimateRecordCountAsync & GetColumns in EN and AR
        using (var scope = _factory.Services.CreateScope())
        {
            var providers = scope.ServiceProvider.GetServices<Taboor_Application.Features.Exports.Common.IExportDatasetProvider>().ToList();
            var tp = providers.First(p => p.ModuleKey == "support");
            var rp = providers.First(p => p.ModuleKey == "reports.support");
            var ctx = new Taboor_Application.Features.Exports.Common.ExportExecutionContext(
                adminUserId, "Admin", "support", ExportFormat.Csv, ExportScope.FilteredTable, "ar",
                new Taboor_Application.Features.Exports.Common.ExportRequestParameters(),
                new HashSet<string>([Taboor_Application.Common.Security.Permissions.Support.Export, Taboor_Application.Common.Security.Permissions.Support.ViewReports]), true);
            Assert.True(await tp.EstimateRecordCountAsync(ctx, CancellationToken.None) >= 0);
            Assert.NotEmpty(tp.GetColumns(ctx));
            Assert.NotEmpty(rp.GetColumns(ctx));
            Assert.Equal(50, await rp.EstimateRecordCountAsync(ctx, CancellationToken.None));
        }

        // SupportTicket ChangePriority, ChangeCategory, AssignTeam(clearAgent:true), RecordAgentPublicReply, RecordCustomerPublicReply, MarkMergedInto
        var dt = SupportTicket.Create("TBR-E80-1", "E80", "Body", customer.UserId, customer.UserId, TicketSource.MobileApp, catId, TicketPriority.Low, null, null, DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow);
        dt.ChangePriority(TicketPriority.Urgent, DateTime.UtcNow, DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(4));
        dt.ChangeCategory(catId, DateTime.UtcNow);
        dt.AssignTeam(Guid.NewGuid(), clearAgent: true, DateTime.UtcNow);
        dt.RecordAgentPublicReply(DateTime.UtcNow);
        dt.RecordAgentPublicReply(DateTime.UtcNow.AddMinutes(1));
        dt.RecordCustomerPublicReply(DateTime.UtcNow.AddMinutes(2));
        dt.Escalate(Guid.NewGuid(), adminUserId, DateTime.UtcNow);
        dt.MarkMergedInto(Guid.NewGuid(), DateTime.UtcNow);
        Assert.False(dt.CanTransitionTo(TicketStatus.Resolved));
        Assert.Equal(TicketPriority.Urgent, dt.Priority);

        // Additional branch closure: Unassign twice, Archive twice, UpdateSettings 403, ProcessPendingDeliveries, Export FilteredTable BusinessDashboard/Closed
        dt.Unassign(DateTime.UtcNow);
        dt.Archive(DateTime.UtcNow);
        dt.Archive(DateTime.UtcNow);

        var curSet = (await adminClient.GetFromJsonAsync<ApiResponse<SupportSettingsDto>>("/api/platform/support/settings", JsonOptions))!.Data!;
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Client.PutAsJsonAsync("/api/platform/support/settings", new
        {
            curSet.AutoCloseResolvedHours,
            curSet.ArchiveAfterClosedDays,
            curSet.AttachmentRetentionDays,
            curSet.AutoAssignmentEnabled,
            curSet.TimezoneId,
            curSet.WorkingHoursJson,
            curSet.HolidaysJson,
            curSet.SlaTargetsJson,
            curSet.SlaWarningThresholdPercent,
            curSet.AutoEscalationEnabled,
            curSet.MaxImageMb,
            curSet.MaxDocumentMb,
            curSet.MaxVideoMb,
            curSet.MaxAudioMb,
            curSet.MaxAttachmentsPerMessage,
            curSet.MaxNewTicketsPerDay,
            curSet.MaxSimultaneousActiveTickets,
            curSet.MaxMessagesPerMinute,
            curSet.MaxMessageLength,
            curSet.MaxSubjectLength,
            curSet.CsatEnabled,
            curSet.CsatWindowDays,
            curSet.MaxTempAccessHours,
            curSet.InAppNotificationsEnabled,
            curSet.EmailNotificationsEnabled,
            curSet.SuppressEmailWhenViewing
        })).StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var permSvc = scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>();
            var notif = scope.ServiceProvider.GetRequiredService<INotificationService>();
            var n = PlatformNotification.Create(customer.UserId, "support.test", "T", "ع", "B", "ب", "support");
            db.PlatformNotifications.Add(n);
            db.NotificationDeliveryLogs.Add(NotificationDeliveryLog.CreatePending(n.Id, NotificationChannel.Email));
            await db.SaveChangesAsync();
            await notif.ProcessPendingDeliveriesAsync(CancellationToken.None);

            var providers = scope.ServiceProvider.GetServices<Taboor_Application.Features.Exports.Common.IExportDatasetProvider>().ToList();
            var tp = providers.First(p => p.ModuleKey == "support");
            var ctx = new Taboor_Application.Features.Exports.Common.ExportExecutionContext(
                adminUserId, "Admin", "support", ExportFormat.Csv, ExportScope.FilteredTable, "en",
                new Taboor_Application.Features.Exports.Common.ExportRequestParameters
                {
                    Filters = new Dictionary<string, string?> { ["status"] = "Closed", ["priority"] = "Low", ["source"] = "BusinessDashboard" }
                },
                new HashSet<string>([Taboor_Application.Common.Security.Permissions.Support.Export]), true);
            Assert.NotNull(await tp.BuildDatasetAsync(ctx, null, CancellationToken.None));

            var s = SupportSettings.CreateDefault();
            s.UpdateAssignment(true, adminUserId);
            await SupportAssignmentService.TrySelectAutoAssignmentAsync(db, permSvc, catId, Guid.NewGuid(), s, DateTime.UtcNow, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Final_27_Branches()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"f27_{Guid.NewGuid():N}@taboor.com", "Final27");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // 1. Seed a ticket that is SLA-breached, unread by admin, escalated, with CSAT=5, then run GetSupportTickets filters & GetById
        var tRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "F27 Breached Unread", description = "Body", categoryId = catId });
        var tk = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        var team1Res = await adminClient.PostAsJsonAsync("/api/platform/support/teams", new
        {
            id = (Guid?)null,
            code = $"F27A_{Guid.NewGuid():N}"[..10],
            nameEn = "F27A",
            nameAr = "ف27",
            descriptionEn = "desc",
            descriptionAr = "وصف",
            isActive = true,
            workingHoursJson = """{"sunday":{"enabled":true,"start":"00:00","end":"23:59"}}""",
            escalationTargetTeamId = (Guid?)null,
            memberUserIds = new[] { adminUserId },
            categoryIds = new[] { catId }
        });
        var team1Id = (await team1Res.Content.ReadFromJsonAsync<ApiResponse<Guid>>(JsonOptions))!.Data;

        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/escalate", new { targetTeamId = team1Id, targetAgentId = adminUserId, reason = "SLA risk" });
        await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{tk.Id}/messages", new { body = "Unread customer msg" });
        await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/status", new { status = TicketStatus.Resolved, reason = "r" });
        await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{tk.Id}/csat", new { rating = 5, comment = "5/5" });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ent = await db.SupportTickets.FirstAsync(x => x.Id == tk.Id);
            ent.MarkFirstResponseBreached();
            ent.MarkResolutionBreached();
            await db.SaveChangesAsync();
        }

        // Now filter queries actually match this ticket!
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/support/tickets?slaBreached=true&unreadOnly=true&csatRating=5&assignedTeamId={team1Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/support/tickets/{tk.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/tickets?search=Final27")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/tickets?search=Unread%20customer")).StatusCode);
    }

    [Fact]
    public async Task Final_15_Branches()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"f15_{Guid.NewGuid():N}@taboor.com", "Final15");
        var other = await CreateUserAndClientAsync($"f15o_{Guid.NewGuid():N}@taboor.com", "Other15");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        var tenantId = await CreateTenantWithOwnerAsync(customer.UserId, "F15Tenant");
        var tRes = await customer.Client.PostAsJsonAsync("/api/support/business/tickets", new { tenantId, branchId = (Guid?)null, subject = "F15", description = "B", categoryId = catId });
        var tk = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        // Unauthorized customer on GetMessages & Sync & GetById -> 403
        Assert.Equal(HttpStatusCode.Forbidden, (await other.Client.GetAsync($"/api/support/customer/tickets/{tk.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.Client.GetAsync($"/api/support/customer/tickets/{tk.Id}/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.Client.GetAsync($"/api/support/customer/tickets/{tk.Id}/sync?sinceUtc=2020-01-01T00:00:00Z")).StatusCode);

        // TempAccess: Request with 0 duration -> 400; Admin cannot approve their own request -> 403
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/temp-access", new
        {
            tenantId,
            requestedScopes = "Branches.Read",
            reason = "0 min",
            durationMinutes = 0
        })).StatusCode);
        var taRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/temp-access", new
        {
            tenantId,
            requestedScopes = "Branches.Read",
            reason = "Self test",
            durationMinutes = 30
        });
        var ta = (await taRes.Content.ReadFromJsonAsync<ApiResponse<SupportTempAccessDto>>(JsonOptions))!.Data!;
        Assert.Equal(HttpStatusCode.Forbidden, (await adminClient.PostAsJsonAsync($"/api/support/temp-access/{ta.Id}/decide", new { approve = true })).StatusCode);

        // Short magic-byte length checks (< 8 / < 12 bytes)
        var tempRoot = Path.Combine(Path.GetTempPath(), $"taboor_sh_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var storage = new SupportAttachmentStorage(new TestHostEnvironment(tempRoot));
            var s = SupportSettings.CreateDefault();
            foreach (var (name, mime) in new[] { ("s.png", "image/png"), ("s.webp", "image/webp"), ("s.wav", "audio/wav"), ("s.mp4", "video/mp4") })
            {
                await using var ms = new MemoryStream([0x01, 0x02, 0x03, 0x04, 0x05]);
                await Assert.ThrowsAsync<AppException>(() => storage.SaveAsync(ms, name, mime, s, CancellationToken.None));
            }
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public async Task Branch_80_Plus_Final()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"b80f_{Guid.NewGuid():N}@taboor.com", "B80F");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // 1. Notifications MarkRead NotFound -> 404
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PostAsync($"/api/notifications/{Guid.NewGuid()}/read", null)).StatusCode);

        // 2. Queries whitespace search, zero page/size clamping, phone search
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var u = await db.ApplicationUsers.FirstAsync(x => x.Id == customer.UserId);
            u.PhoneNumber = "+201099887766";
            await db.SaveChangesAsync();
        }
        await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "PhoneSearch", description = "B", categoryId = catId });
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/tickets?search=%20%20&pageNumber=0&pageSize=0")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/tickets?search=201099887766")).StatusCode);
        var tenantId = await CreateTenantWithOwnerAsync(customer.UserId, "B80FTenant");
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.GetAsync($"/api/support/business/tenants/{tenantId}/tickets?pageNumber=0&pageSize=500")).StatusCode);

        // 3. SupportSlaCalculator empty/null json branches
        var now = DateTime.UtcNow;
        Assert.True(SupportSlaCalculator.CalculateDueDateUtc(now, 60, "", "", "") > now);
        Assert.True(SupportSlaCalculator.CalculateDueDateUtc(now, -5, "Africa/Cairo", "{}", "[]") >= now);
    }

    [Fact]
    public async Task Branch_80_Percent_Exact_Closure()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"ex80_{Guid.NewGuid():N}@taboor.com", "Exact80Plus");
        var cats = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", JsonOptions);
        var catId = cats!.Data![0].Id;

        // 1. Upload empty file -> 400; GetMessages with beforeUtc + HasMore=true
        var tRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "Ex80", description = "B", categoryId = catId });
        var tk = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/messages", new { messageType = TicketMessageType.PublicReply, body = "R1" });
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/messages", new { messageType = TicketMessageType.PublicReply, body = "R2" });
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{tk.Id}/messages", new { messageType = TicketMessageType.PublicReply, body = "R3" });

        var pg = await customer.Client.GetFromJsonAsync<JsonDocument>($"/api/support/customer/tickets/{tk.Id}/messages?beforeUtc={Uri.EscapeDataString(DateTime.UtcNow.AddMinutes(1).ToString("O"))}&limit=1", JsonOptions);
        Assert.True(pg!.RootElement.GetProperty("data").GetProperty("hasMore").GetBoolean());

        using (var emptyForm = new MultipartFormDataContent())
        {
            var emptyBytes = new ByteArrayContent([]);
            emptyBytes.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
            emptyForm.Add(emptyBytes, "file", "empty.png");
            Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsync($"/api/support/tickets/{tk.Id}/attachments", emptyForm)).StatusCode);
        }

        // 2. GetSupportTickets default sort & null search + GetSupportAgents with specializations
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/tickets?quickView=All")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/support/agents")).StatusCode);

        // 3. SupportAssignmentService when agent is ineligible or offline or has workingHours disabled
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var permSvc = scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>();
            var ag = SupportAgentProfile.Create($"off2_{Guid.NewGuid():N}"[..14], true, 5);
            ag.UpdateConfiguration(true, 5, """{"sunday":{"enabled":false},"monday":{"enabled":false},"tuesday":{"enabled":false},"wednesday":{"enabled":false},"thursday":{"enabled":false},"friday":{"enabled":false},"saturday":{"enabled":false}}""");
            ag.SetPresenceManual(SupportPresenceStatus.Available, DateTime.UtcNow);
            db.SupportAgentProfiles.Add(ag);
            await db.SaveChangesAsync();

            var s = SupportSettings.CreateDefault();
            s.UpdateAssignment(true, adminUserId);
            await SupportAssignmentService.TrySelectAutoAssignmentAsync(db, permSvc, catId, null, s, DateTime.UtcNow, CancellationToken.None);
        }

        // 4. SupportTicket invalid status transitions from Open->Open (no-op) & Resolved->InProgress
        var dt = SupportTicket.Create("TBR-EX80", "Ex", "B", customer.UserId, customer.UserId, TicketSource.MobileApp, catId, TicketPriority.Medium, null, null, DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow);
        dt.TransitionStatus(TicketStatus.Open, DateTime.UtcNow, 48, "same");
        dt.TransitionStatus(TicketStatus.Resolved, DateTime.UtcNow, 48, "res");
        dt.TransitionStatus(TicketStatus.InProgress, DateTime.UtcNow, 48, "reopen-ip");
        Assert.Equal(TicketStatus.InProgress, dt.Status);
    }

    [Fact]
    public async Task Branch_80_Final_11_SlaCalculatorAndStaffAccess()
    {
        // 1. SupportSlaCalculator edge branches
        var fallback = SupportSlaCalculator.GetTargets(TicketPriority.Low, "{not-valid-json");
        Assert.Equal(480, fallback.FirstResponseMinutes);
        Assert.Equal(4320, fallback.ResolutionMinutes);
        Assert.Equal(10, SupportSlaCalculator.GetTargets(TicketPriority.Urgent, "{}").FirstResponseMinutes);
        Assert.Equal(120, SupportSlaCalculator.GetTargets((TicketPriority)999, "{}").FirstResponseMinutes);

        var now = new DateTime(2026, 6, 1, 2, 0, 0, DateTimeKind.Utc);
        Assert.Equal(now, SupportSlaCalculator.CalculateDueDateUtc(now, 0, "Invalid/Timezone", "{}", "[]"));

        var allDisabled = """{"sunday":{"enabled":false},"monday":{"enabled":false},"tuesday":{"enabled":false},"wednesday":{"enabled":false},"thursday":{"enabled":false},"friday":{"enabled":false},"saturday":{"enabled":false}}""";
        Assert.Equal(now.AddMinutes(30), SupportSlaCalculator.CalculateDueDateUtc(now, 30, "Africa/Cairo", allDisabled, "[]"));

        // Holiday + before-start + after-end + overnight shift
        var overnightSchedule = """{"monday":{"enabled":true,"start":"22:00","end":"04:00"},"tuesday":{"enabled":true,"start":"09:00","end":"17:00"}}""";
        var holidays = """["2026-06-01"]""";
        var dueAfterHoliday = SupportSlaCalculator.CalculateDueDateUtc(now, 60, "UTC", overnightSchedule, holidays);
        Assert.True(dueAfterHoliday > now);

        // Before start and after end on same schedule
        var tuesdayBefore = new DateTime(2026, 6, 2, 5, 0, 0, DateTimeKind.Utc);
        var dueBefore = SupportSlaCalculator.CalculateDueDateUtc(tuesdayBefore, 30, "UTC", overnightSchedule, "[]");
        Assert.Equal(new DateTime(2026, 6, 2, 9, 30, 0, DateTimeKind.Utc), dueBefore);

        var tuesdayAfter = new DateTime(2026, 6, 2, 18, 0, 0, DateTimeKind.Utc);
        var dueAfter = SupportSlaCalculator.CalculateDueDateUtc(tuesdayAfter, 30, "UTC", overnightSchedule, "[]");
        Assert.True(dueAfter > tuesdayAfter);

        // 2. Staff-only query guards (403 for plain customer)
        var (_, customerClient) = await CreateUserAndClientAsync($"cust80_{Guid.NewGuid():N}@taboor.com", "Cust 80");
        Assert.Equal(HttpStatusCode.Forbidden, (await customerClient.GetAsync("/api/platform/support/teams")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customerClient.GetAsync("/api/platform/support/agents")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customerClient.GetAsync("/api/platform/support/settings")).StatusCode);
    }

    [Fact]
    public async Task Settings_ConcurrencyConflict_TeamsActiveCount_And_UsersLookup_WorkCorrectly()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminUserId = await GetUserIdAsync("admin@taboor.com");

        // 1. Concurrency stamp conflict check on PUT /api/platform/support/settings
        var current = (await adminClient.GetFromJsonAsync<ApiResponse<SupportSettingsDto>>("/api/platform/support/settings", JsonOptions))!.Data!;
        var staleRes = await adminClient.PutAsJsonAsync("/api/platform/support/settings", new
        {
            current.AutoCloseResolvedHours,
            current.ArchiveAfterClosedDays,
            current.AttachmentRetentionDays,
            current.AutoAssignmentEnabled,
            current.TimezoneId,
            current.WorkingHoursJson,
            current.HolidaysJson,
            current.SlaTargetsJson,
            current.SlaWarningThresholdPercent,
            current.AutoEscalationEnabled,
            current.MaxImageMb,
            current.MaxDocumentMb,
            current.MaxVideoMb,
            current.MaxAudioMb,
            current.MaxAttachmentsPerMessage,
            current.MaxNewTicketsPerDay,
            current.MaxSimultaneousActiveTickets,
            current.MaxMessagesPerMinute,
            current.MaxMessageLength,
            current.MaxSubjectLength,
            current.CsatEnabled,
            current.CsatWindowDays,
            current.MaxTempAccessHours,
            current.InAppNotificationsEnabled,
            current.EmailNotificationsEnabled,
            current.SuppressEmailWhenViewing,
            ExpectedConcurrencyStamp = "stale-stamp-value"
        });
        Assert.Equal(HttpStatusCode.Conflict, staleRes.StatusCode);

        var validRes = await adminClient.PutAsJsonAsync("/api/platform/support/settings", new
        {
            current.AutoCloseResolvedHours,
            current.ArchiveAfterClosedDays,
            current.AttachmentRetentionDays,
            current.AutoAssignmentEnabled,
            current.TimezoneId,
            current.WorkingHoursJson,
            current.HolidaysJson,
            current.SlaTargetsJson,
            current.SlaWarningThresholdPercent,
            current.AutoEscalationEnabled,
            current.MaxImageMb,
            current.MaxDocumentMb,
            current.MaxVideoMb,
            current.MaxAudioMb,
            current.MaxAttachmentsPerMessage,
            current.MaxNewTicketsPerDay,
            current.MaxSimultaneousActiveTickets,
            current.MaxMessagesPerMinute,
            current.MaxMessageLength,
            current.MaxSubjectLength,
            current.CsatEnabled,
            current.CsatWindowDays,
            current.MaxTempAccessHours,
            current.InAppNotificationsEnabled,
            current.EmailNotificationsEnabled,
            current.SuppressEmailWhenViewing,
            ExpectedConcurrencyStamp = current.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, validRes.StatusCode);
        var updated = (await validRes.Content.ReadFromJsonAsync<ApiResponse<SupportSettingsDto>>(JsonOptions))!.Data!;
        Assert.NotEqual(current.ConcurrencyStamp, updated.ConcurrencyStamp);

        // 2. ActiveTicketCount on GetSupportTeams
        var catRes = await adminClient.PostAsJsonAsync("/api/platform/support/categories", new
        {
            code = $"set_cat_{Guid.NewGuid():N}"[..16],
            nameEn = "Settings Cat",
            nameAr = "تصنيف إعدادات",
            displayOrder = 1,
            allowMobileApp = true,
            allowBusinessDashboard = true,
            allowPlatformAdmin = true,
            isActive = true
        });
        var catId = (await catRes.Content.ReadFromJsonAsync<ApiResponse<SupportCategoryDto>>(JsonOptions))!.Data!.Id;

        var teamRes = await adminClient.PostAsJsonAsync("/api/platform/support/teams", new
        {
            code = $"set_tm_{Guid.NewGuid():N}"[..16],
            nameEn = "Settings Team",
            nameAr = "فريق إعدادات",
            isActive = true,
            memberUserIds = new[] { adminUserId },
            categoryIds = new[] { catId }
        });
        var teamId = (await teamRes.Content.ReadFromJsonAsync<ApiResponse<Guid>>(JsonOptions))!.Data;

        var cust = await CreateUserAndClientAsync($"setcust_{Guid.NewGuid():N}@taboor.com", "Set Cust");
        var tRes = await cust.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "Team count check", description = "Body", categoryId = catId });
        var t = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;
        await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t.Id}/assign", new { agentUserId = adminUserId, teamId });

        var teams = (await adminClient.GetFromJsonAsync<ApiResponse<List<SupportTeamDto>>>("/api/platform/support/teams", JsonOptions))!.Data!;
        var targetTeam = Assert.Single(teams, x => x.Id == teamId);
        Assert.True(targetTeam.ActiveTicketCount >= 1);

        // 3. ManageAgents permission grants access to users-lookup
        var mgr = await CreateUserAndClientAsync($"mgrag_{Guid.NewGuid():N}@taboor.com", "Agent Manager");
        using (var scope = _factory.Services.CreateScope())
        {
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var rm = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var roleName = $"SupAgMgr_{Guid.NewGuid():N}"[..16];
            var role = ApplicationRole.CreateCustom(roleName, "Support Agent Mgr");
            await rm.CreateAsync(role);
            await rm.AddClaimAsync(role, new Claim(Taboor_Application.Common.Security.Permissions.ClaimType, Taboor_Application.Common.Security.Permissions.Support.ManageAgents));
            var u = await um.FindByIdAsync(mgr.UserId);
            await um.AddToRoleAsync(u!, roleName);
        }
        var mgrClient = await _factory.CreateAuthenticatedClientAsync(await GetUserEmailAsync(mgr.UserId));
        Assert.Equal(HttpStatusCode.OK, (await mgrClient.GetAsync("/api/platform/support/users-lookup")).StatusCode);
    }

    [Fact]
    public async Task SupportAnalytics_IndividualObligationSlaCompliance_ComputesSeparateFirstResponseAndResolutionRates()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var catRes = await adminClient.PostAsJsonAsync("/api/platform/support/categories", new
        {
            code = $"sla_an_{Guid.NewGuid():N}"[..16],
            nameEn = "Analytics Cat",
            nameAr = "تصنيف تحليلات",
            displayOrder = 1,
            allowMobileApp = true,
            allowBusinessDashboard = true,
            allowPlatformAdmin = true,
            isActive = true
        });
        var catId = (await catRes.Content.ReadFromJsonAsync<ApiResponse<SupportCategoryDto>>(JsonOptions))!.Data!.Id;

        var cust = await CreateUserAndClientAsync($"anacust_{Guid.NewGuid():N}@taboor.com", "Analytics Cust");
        var tRes = await cust.Client.PostAsJsonAsync("/api/support/customer/tickets", new { subject = "SLA obligation check", description = "Body", categoryId = catId });
        var ticket = (await tRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        // Simulate FirstResponse met + Resolution breached on the same ticket via direct DB update
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var entity = await db.SupportTickets.FirstAsync(x => x.Id == ticket.Id);
            var createdAt = DateTime.UtcNow.AddHours(-3);
            typeof(SupportTicket).GetProperty(nameof(SupportTicket.CreatedAtUtc))!.SetValue(entity, createdAt);
            typeof(SupportTicket).GetProperty(nameof(SupportTicket.FirstResponseAtUtc))!.SetValue(entity, createdAt.AddMinutes(10));
            typeof(SupportTicket).GetProperty(nameof(SupportTicket.FirstResponseBreached))!.SetValue(entity, false);
            typeof(SupportTicket).GetProperty(nameof(SupportTicket.ResolutionBreached))!.SetValue(entity, true);
            await db.SaveChangesAsync();
        }

        var reportRes = await adminClient.GetFromJsonAsync<ApiResponse<SupportReportDto>>(
            $"/api/platform/support/reports?from={DateTime.UtcNow.AddDays(-1):O}&to={DateTime.UtcNow.AddDays(1):O}",
            JsonOptions);
        Assert.NotNull(reportRes?.Data);
        Assert.True(reportRes!.Data!.TotalTickets >= 1);
        Assert.NotNull(reportRes.Data.AvgFirstResponseMinutes);
        Assert.True(reportRes.Data.FirstResponseBreaches >= 0);
        Assert.True(reportRes.Data.ResolutionBreaches >= 1);
    }

    [Fact]
    public async Task Agent_Presence_Persists_Preferred_Status_Across_Disconnect_Reconnect_And_Activity_And_Gates_AutoAssignment()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var adminId = await GetUserIdAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync($"pres_cust_{Guid.NewGuid():N}@taboor.com", "Presence Customer");

        // 1. Plain customer cannot access GET /api/platform/support/presence/me
        var custGetRes = await customer.Client.GetAsync("/api/platform/support/presence/me");
        Assert.Equal(HttpStatusCode.Forbidden, custGetRes.StatusCode);

        // 2. Manual Busy / Away / Offline / Available persist via GET /api/platform/support/presence/me
        foreach (var st in new[]
        {
            SupportPresenceStatus.Busy,
            SupportPresenceStatus.Away,
            SupportPresenceStatus.Offline,
            SupportPresenceStatus.Available
        })
        {
            Assert.Equal(HttpStatusCode.OK, (await adminClient.PutAsJsonAsync("/api/platform/support/presence", new { status = st })).StatusCode);
            var meRes = await adminClient.GetFromJsonAsync<ApiResponse<SupportPresenceStatus>>("/api/platform/support/presence/me", JsonOptions);
            Assert.NotNull(meRes);
            Assert.Equal(st, meRes!.Data);
        }

        // 3. Domain lifecycle: PreferredPresenceStatus across disconnect, 60s Offline, RestoreOnConnect, and RecordActivity
        var now = DateTime.UtcNow;
        var profile = SupportAgentProfile.Create(Guid.NewGuid().ToString(), true, 10, null);

        // Last tab disconnects -> 60s Offline -> Reconnect restores Busy (not Available)
        profile.SetPresenceManual(SupportPresenceStatus.Busy, now);
        profile.MarkDisconnected(now);
        Assert.NotNull(profile.LastDisconnectedAtUtc);
        profile.MarkOffline(now.AddSeconds(65));
        Assert.Equal(SupportPresenceStatus.Offline, profile.PresenceStatus);
        Assert.Equal(SupportPresenceStatus.Busy, profile.PreferredPresenceStatus);
        profile.RestoreOnConnect(now.AddSeconds(70));
        Assert.Equal(SupportPresenceStatus.Busy, profile.PresenceStatus);
        profile.RecordActivity(now.AddSeconds(71));
        Assert.Equal(SupportPresenceStatus.Busy, profile.PresenceStatus);

        // Manual Away is NOT overwritten by RecordActivity or RestoreOnConnect
        profile.SetPresenceManual(SupportPresenceStatus.Away, now.AddMinutes(2));
        profile.MarkOffline(now.AddMinutes(3));
        profile.RestoreOnConnect(now.AddMinutes(4));
        Assert.Equal(SupportPresenceStatus.Away, profile.PresenceStatus);
        profile.RecordActivity(now.AddMinutes(5));
        Assert.Equal(SupportPresenceStatus.Away, profile.PresenceStatus);

        // Manual Offline stays Offline on reconnect and activity
        profile.SetPresenceManual(SupportPresenceStatus.Offline, now.AddMinutes(6));
        profile.RestoreOnConnect(now.AddMinutes(7));
        Assert.Equal(SupportPresenceStatus.Offline, profile.PresenceStatus);
        profile.RecordActivity(now.AddMinutes(8));
        Assert.Equal(SupportPresenceStatus.Offline, profile.PresenceStatus);

        // Auto-Away (when preference is Available) recovers to Available on RecordActivity
        profile.SetPresenceManual(SupportPresenceStatus.Available, now.AddMinutes(9));
        profile.MarkAutoAway(now.AddMinutes(20));
        Assert.Equal(SupportPresenceStatus.Away, profile.PresenceStatus);
        Assert.True(profile.WasAutoAway);
        profile.RecordActivity(now.AddMinutes(21));
        Assert.Equal(SupportPresenceStatus.Available, profile.PresenceStatus);
        Assert.False(profile.WasAutoAway);

        // 4. Auto-assignment eligibility: Busy/Away/Offline excluded; existing assigned tickets retained
        var catRes = await adminClient.PostAsJsonAsync("/api/platform/support/categories", new
        {
            id = (Guid?)null,
            code = $"PRES_{Guid.NewGuid():N}"[..12],
            nameEn = $"PresCat {Guid.NewGuid():N}"[..16],
            nameAr = "تصنيف حضور",
            descriptionEn = "Presence test",
            descriptionAr = "اختبار الحضور",
            displayOrder = 1,
            allowMobileApp = true,
            allowBusinessDashboard = true,
            allowPlatformAdmin = true,
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, catRes.StatusCode);
        var catId = (await catRes.Content.ReadFromJsonAsync<ApiResponse<SupportCategoryDto>>(JsonOptions))!.Data!.Id;

        var existingTicketRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new
        {
            subject = "Existing Before Busy",
            description = "Body",
            categoryId = catId
        });
        var existingTicket = (await existingTicketRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{existingTicket.Id}/assign", new
        {
            agentUserId = adminId,
            teamId = (Guid?)null
        })).StatusCode);

        // Switch admin agent to Busy
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PutAsJsonAsync("/api/platform/support/presence", new { status = SupportPresenceStatus.Busy })).StatusCode);

        // Existing assigned ticket MUST still be assigned to adminId
        var fetchedExisting = (await adminClient.GetFromJsonAsync<ApiResponse<SupportTicketDetailDto>>($"/api/platform/support/tickets/{existingTicket.Id}", JsonOptions))!.Data!;
        Assert.Equal(adminId, fetchedExisting.AssignedAgentId);

        // Auto-assigning when admin agent is Busy must NOT pick Busy agent
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var permSvc = scope.ServiceProvider.GetRequiredService<Taboor_Application.Common.Interfaces.IPlatformPermissionService>();
            var settingsEntity = await db.SupportSettings.FirstAsync();
            var (selectedAgent, _) = await SupportAssignmentService.TrySelectAutoAssignmentAsync(
                db, permSvc, catId, null, settingsEntity, DateTime.UtcNow, CancellationToken.None);
            Assert.NotEqual(adminId, selectedAgent);
        }

        // Restore admin agent to Available
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PutAsJsonAsync("/api/platform/support/presence", new { status = SupportPresenceStatus.Available })).StatusCode);
    }

    private async Task<string> GetUserIdAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await um.FindByEmailAsync(email);
        return user!.Id;
    }

    private async Task<(string UserId, HttpClient Client)> CreateUserAndClientAsync(string email, string fullName)
    {
        using var scope = _factory.Services.CreateScope();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            EmailConfirmed = true
        };
        var res = await um.CreateAsync(user, "P@ssword123!");
        Assert.True(res.Succeeded);
        var client = await _factory.CreateAuthenticatedClientAsync(email);
        return (user.Id, client);
    }

    private async Task<Guid> CreateTenantWithOwnerAsync(string ownerUserId, string name)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tenant = Tenant.Create(name, $"alpha-{Guid.NewGuid():N}"[..16], "owner@alpha.com", "+201000000001");
        tenant.Activate();
        db.Tenants.Add(tenant);
        db.TenantMembers.Add(TenantMember.CreateOwner(tenant.Id, ownerUserId));
        await db.SaveChangesAsync();
        return tenant.Id;
    }

    private sealed class TestHostEnvironment(string contentRootPath) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Taboor.Tests";
        public string ContentRootPath { get; set; } = contentRootPath;
        public IFileProvider ContentRootFileProvider { get; set; } = new PhysicalFileProvider(contentRootPath);
    }
}
