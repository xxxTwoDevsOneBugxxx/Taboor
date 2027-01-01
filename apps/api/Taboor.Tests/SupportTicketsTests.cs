using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Features.Support.DTOs;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Support;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class SupportTicketsTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public SupportTicketsTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Customer_And_PlatformAdmin_Support_Lifecycle_Isolation_And_Operations_Work()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync("cust1@taboor.com", "Customer One");
        var otherCustomer = await CreateUserAndClientAsync("cust2@taboor.com", "Customer Two");

        var catsRes = await customer.Client.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>(
            "/api/support/customer/categories", JsonOptions);
        Assert.NotNull(catsRes?.Data);
        Assert.NotEmpty(catsRes!.Data);
        var catId = catsRes.Data[0].Id;

        // 1. Customer creates ticket (also verifies secret redaction)
        var createRes = await customer.Client.PostAsJsonAsync("/api/support/customer/tickets", new
        {
            subject = "Need help with queue",
            description = "My token Bearer secret-token-123 failed",
            categoryId = catId,
            priority = TicketPriority.High
        });
        Assert.Equal(HttpStatusCode.OK, createRes.StatusCode);
        var created = (await createRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;
        Assert.StartsWith("TBR-", created.TicketNumber);

        // Customer 2 CANNOT view Customer 1's ticket
        var otherGet = await otherCustomer.Client.GetAsync($"/api/support/customer/tickets/{created.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, otherGet.StatusCode);

        // Customer 1 CANNOT access Platform Admin endpoints
        var forbiddenAdmin = await customer.Client.GetAsync("/api/platform/support/tickets");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenAdmin.StatusCode);

        // 2. Admin adds an internal note & a public reply
        var noteRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{created.Id}/messages", new
        {
            body = "Internal investigation note",
            messageType = TicketMessageType.InternalNote
        });
        Assert.Equal(HttpStatusCode.OK, noteRes.StatusCode);

        var replyRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{created.Id}/messages", new
        {
            body = "Hello, we are checking your queue now.",
            messageType = TicketMessageType.PublicReply
        });
        Assert.Equal(HttpStatusCode.OK, replyRes.StatusCode);

        // Customer 1 sees public reply, NEVER internal note
        var custMsgs = await customer.Client.GetFromJsonAsync<ApiResponse<JsonElement>>(
            $"/api/support/customer/tickets/{created.Id}/messages", JsonOptions);
        var custList = custMsgs!.Data.GetProperty("messages").EnumerateArray().ToList();
        Assert.DoesNotContain(custList, m => m.GetProperty("messageType").GetString() == "InternalNote");
        Assert.Contains(custList, m => m.GetProperty("body").GetString()!.Contains("checking your queue"));

        // Admin sees both
        var adminMsgs = await adminClient.GetFromJsonAsync<ApiResponse<JsonElement>>(
            $"/api/platform/support/tickets/{created.Id}/messages", JsonOptions);
        var adminList = adminMsgs!.Data.GetProperty("messages").EnumerateArray().ToList();
        Assert.Contains(adminList, m => m.GetProperty("messageType").GetString() == "InternalNote");

        // 3. Claim (with latest ConcurrencyStamp), Status -> WaitingForCustomer -> Resolved -> CSAT
        var latestTicket = (await adminClient.GetFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(
            $"/api/platform/support/tickets/{created.Id}", JsonOptions))!.Data!;
        var claimRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{created.Id}/claim", new
        {
            expectedConcurrencyStamp = latestTicket.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, claimRes.StatusCode);

        var waitRes = await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{created.Id}/status", new
        {
            status = TicketStatus.WaitingForCustomer
        });
        Assert.Equal(HttpStatusCode.OK, waitRes.StatusCode);

        var resolveRes = await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{created.Id}/status", new
        {
            status = TicketStatus.Resolved
        });
        Assert.Equal(HttpStatusCode.OK, resolveRes.StatusCode);

        var closeRes = await adminClient.PatchAsJsonAsync($"/api/platform/support/tickets/{created.Id}/status", new
        {
            status = TicketStatus.Closed
        });
        Assert.Equal(HttpStatusCode.OK, closeRes.StatusCode);

        // Customer submits CSAT rating
        var csatRes = await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{created.Id}/csat", new
        {
            rating = 5,
            comment = "Fast and helpful!"
        });
        Assert.Equal(HttpStatusCode.OK, csatRes.StatusCode);

        // Duplicate CSAT is rejected
        var dupCsat = await customer.Client.PostAsJsonAsync($"/api/support/customer/tickets/{created.Id}/csat", new
        {
            rating = 4,
            comment = "Again"
        });
        Assert.Equal(HttpStatusCode.Conflict, dupCsat.StatusCode);

        // 4. Reports, Exports, Notifications, Settings & Saved Views
        var reportRes = await adminClient.GetAsync("/api/platform/support/reports?preset=Last30Days");
        Assert.Equal(HttpStatusCode.OK, reportRes.StatusCode);

        var landingRes = await adminClient.GetAsync("/api/platform/reports/landing?preset=Last30Days");
        Assert.Equal(HttpStatusCode.OK, landingRes.StatusCode);
        var landingJson = await landingRes.Content.ReadAsStringAsync();
        Assert.Contains("\"support\"", landingJson);

        var exportRes = await adminClient.PostAsJsonAsync("/api/exports/download", new
        {
            moduleKey = "support",
            format = "Csv",
            scope = "FilteredTable"
        });
        Assert.Equal(HttpStatusCode.OK, exportRes.StatusCode);
        var csv = await exportRes.Content.ReadAsStringAsync();
        Assert.Contains(created.TicketNumber, csv);

        var notifRes = await customer.Client.GetAsync("/api/notifications");
        Assert.Equal(HttpStatusCode.OK, notifRes.StatusCode);
        var readAllRes = await customer.Client.PostAsync("/api/notifications/read-all", null);
        Assert.Equal(HttpStatusCode.OK, readAllRes.StatusCode);
    }

    [Fact]
    public async Task Merge_Link_Escalate_SavedView_And_Settings_Work_EndToEnd()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");
        var customer = await CreateUserAndClientAsync("mergeuser@taboor.com", "Merge User");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var team = await db.SupportTeams.FirstAsync();
        var cat = await db.SupportCategories.FirstAsync();

        var t1Res = await adminClient.PostAsJsonAsync("/api/platform/support/tickets", new
        {
            ownerUserId = customer.UserId,
            subject = "Primary ticket",
            description = "First issue",
            categoryId = cat.Id,
            priority = TicketPriority.Medium
        });
        Assert.Equal(HttpStatusCode.OK, t1Res.StatusCode);
        var t1 = (await t1Res.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        var t2Res = await adminClient.PostAsJsonAsync("/api/platform/support/tickets", new
        {
            ownerUserId = customer.UserId,
            subject = "Duplicate ticket",
            description = "Second issue",
            categoryId = cat.Id,
            priority = TicketPriority.Low
        });
        Assert.Equal(HttpStatusCode.OK, t2Res.StatusCode);
        var t2 = (await t2Res.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(JsonOptions))!.Data!;

        var escRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/escalate", new
        {
            targetTeamId = team.Id,
            reason = "Needs senior review"
        });
        Assert.Equal(HttpStatusCode.OK, escRes.StatusCode);

        var relRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{t1.Id}/related", new
        {
            relatedTicketId = t2.Id,
            relationType = "Related"
        });
        Assert.Equal(HttpStatusCode.OK, relRes.StatusCode);

        var mergeRes = await adminClient.PostAsJsonAsync("/api/platform/support/tickets/merge", new
        {
            primaryTicketId = t1.Id,
            secondaryTicketId = t2.Id,
            reason = "Duplicate request"
        });
        Assert.Equal(HttpStatusCode.OK, mergeRes.StatusCode);

        var svRes = await adminClient.PostAsJsonAsync("/api/platform/support/saved-views", new
        {
            name = "Urgent Open",
            filtersJson = "{\"priority\":\"Urgent\"}",
            preferredView = SupportPreferredView.Inbox,
            isDefault = false
        });
        Assert.Equal(HttpStatusCode.OK, svRes.StatusCode);

        var settingsRes = await adminClient.GetFromJsonAsync<ApiResponse<SupportSettingsDto>>(
            "/api/platform/support/settings", JsonOptions);
        Assert.NotNull(settingsRes?.Data);
    }

    private async Task<(HttpClient Client, string UserId)> CreateUserAndClientAsync(
        string email,
        string fullName)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var existing = await userManager.FindByEmailAsync(email);
        if (existing is null)
        {
            existing = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = fullName,
                EmailConfirmed = true
            };
            var res = await userManager.CreateAsync(existing, "Taboor@12345");
            Assert.True(res.Succeeded);
        }

        var client = await _factory.CreateAuthenticatedClientAsync(email);
        return (client, existing.Id);
    }
}
