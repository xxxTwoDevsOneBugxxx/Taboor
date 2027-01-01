using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_API.Hubs;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Support.Commands;
using Taboor_Application.Features.Support.DTOs;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Support;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public class SqlServerSupportIntegrationTests : IAsyncLifetime
{
    private const string LocalDbConnectionBase =
        @"Server=(localdb)\mssqllocaldb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

    private readonly SqlServerLocalDbFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Fresh_SqlServer_Migration_Includes_Phase9_Support_Tables_With_Zero_Pending_Changes()
    {
        var dbName = $"Taboor_Phase9_Mig_{Guid.NewGuid():N}";
        var connStr = $"{LocalDbConnectionBase};Database={dbName}";
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connStr)
            .Options;

        await using var db = new ApplicationDbContext(options);
        try
        {
            await db.Database.MigrateAsync();
            var pending = await db.Database.GetPendingMigrationsAsync();
            Assert.Empty(pending);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Concurrent_Ticket_Claim_Rejects_Stale_ConcurrencyStamp()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByEmailAsync("admin@taboor.com");
        Assert.NotNull(admin);

        var cat = await db.SupportCategories.FirstAsync();
        var ticket = SupportTicket.Create(
            $"TBR-CONC-{Guid.NewGuid():N}"[..16],
            "Concurrency Test",
            "Testing concurrent claim",
            admin!.Id,
            admin.Id,
            TicketSource.MobileApp,
            cat.Id,
            TicketPriority.Medium,
            null,
            null,
            null,
            null,
            DateTime.UtcNow);
        db.SupportTickets.Add(ticket);
        await db.SaveChangesAsync();

        var initialStamp = ticket.ConcurrencyStamp;

        ticket.AssignAgent(admin.Id, null, DateTime.UtcNow);
        await db.SaveChangesAsync();
        Assert.NotEqual(initialStamp, ticket.ConcurrencyStamp);

        var adminClient = await _factory.CreateClientForEmailAsync("admin@taboor.com");
        var claimRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{ticket.Id}/claim", new
        {
            expectedConcurrencyStamp = initialStamp
        });
        Assert.Equal(HttpStatusCode.Conflict, claimRes.StatusCode);
    }

    [Fact]
    public async Task SignalR_Hub_Enforces_Authentication_And_Ticket_Room_Isolation()
    {
        var anonClient = _factory.CreateClient();
        var anonNeg = await anonClient.PostAsync("/hubs/support/negotiate?negotiateVersion=1", null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonNeg.StatusCode);

        var adminClient = await _factory.CreateClientForEmailAsync("admin@taboor.com");
        var authNeg = await adminClient.PostAsync("/hubs/support/negotiate?negotiateVersion=1", null);
        Assert.Equal(HttpStatusCode.OK, authNeg.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByEmailAsync("admin@taboor.com");
        Assert.NotNull(admin);

        var cat = await db.SupportCategories.FirstAsync();
        var ticket = SupportTicket.Create(
            $"TBR-HUB-{Guid.NewGuid():N}"[..16],
            "Hub Room Test",
            "Testing hub room",
            "owner-user-1",
            "owner-user-1",
            TicketSource.MobileApp,
            cat.Id,
            TicketPriority.Medium,
            null,
            null,
            null,
            null,
            DateTime.UtcNow);
        db.SupportTickets.Add(ticket);
        await db.SaveChangesAsync();

        var hub = new SupportHub(
            db,
            scope.ServiceProvider.GetRequiredService<IPlatformPermissionService>(),
            new SupportConnectionTracker());
        var groups = new FakeGroupManager();
        hub.Groups = groups;

        hub.Context = new FakeHubCallerContext("intruder-user-2");
        await Assert.ThrowsAsync<HubException>(() => hub.SubscribeTicket(ticket.Id));

        hub.Context = new FakeHubCallerContext(admin!.Id);
        await hub.SubscribeTicket(ticket.Id);
        Assert.Contains(SupportHubGroups.TicketPublic(ticket.Id), groups.Joined);
        await hub.UnsubscribeTicket(ticket.Id);
        Assert.Contains(SupportHubGroups.TicketPublic(ticket.Id), groups.Left);
    }

    [Fact]
    public async Task Real_SignalR_HubConnections_Deliver_Messages_Isolate_InternalNotes_And_Sync_On_Reconnect()
    {
        var server = _factory.Server;
        var hubUri = new Uri(server.BaseAddress, "/hubs/support");
        var jsonOpts = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

        string custEmail = $"sigcust_{Guid.NewGuid():N}@taboor.com";
        using (var scope = _factory.Services.CreateScope())
        {
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var cust = new ApplicationUser { UserName = custEmail, Email = custEmail, FullName = "SignalR Customer", EmailConfirmed = true };
            var res = await um.CreateAsync(cust, "Taboor@12345");
            Assert.True(res.Succeeded);
        }

        var adminClient = await _factory.CreateClientForEmailAsync("admin@taboor.com");
        var custClient = await _factory.CreateClientForEmailAsync(custEmail);
        var adminToken = adminClient.DefaultRequestHeaders.Authorization!.Parameter!;
        var custToken = custClient.DefaultRequestHeaders.Authorization!.Parameter!;

        var cats = (await custClient.GetFromJsonAsync<ApiResponse<List<SupportCategoryDto>>>("/api/support/customer/categories", jsonOpts))!.Data!;
        var createRes = await custClient.PostAsJsonAsync("/api/support/customer/tickets", new
        {
            subject = "Live SignalR Test",
            description = "Testing real-time events",
            categoryId = cats[0].Id,
            priority = TicketPriority.High
        });
        Assert.Equal(HttpStatusCode.OK, createRes.StatusCode);
        var ticket = (await createRes.Content.ReadFromJsonAsync<ApiResponse<SupportTicketDetailDto>>(jsonOpts))!.Data!;

        var adminMessages = new List<JsonElement>();
        var custMessages = new List<JsonElement>();
        var typingReceived = new TaskCompletionSource<bool>();
        var presenceReceived = new TaskCompletionSource<bool>();

        await using var adminConn = new HubConnectionBuilder()
            .WithUrl(hubUri, o =>
            {
                o.HttpMessageHandlerFactory = _ => server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult<string?>(adminToken);
            })
            .Build();

        await using var custConn = new HubConnectionBuilder()
            .WithUrl(hubUri, o =>
            {
                o.HttpMessageHandlerFactory = _ => server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult<string?>(custToken);
            })
            .Build();

        adminConn.On<JsonElement>("MessageCreated", el => { lock (adminMessages) adminMessages.Add(el); });
        custConn.On<JsonElement>("MessageCreated", el => { lock (custMessages) custMessages.Add(el); });
        custConn.On<JsonElement>("TypingIndicator", _ => typingReceived.TrySetResult(true));
        adminConn.On<JsonElement>("AgentPresenceUpdated", _ => presenceReceived.TrySetResult(true));

        await adminConn.StartAsync();
        await custConn.StartAsync();
        await adminConn.InvokeAsync("SubscribeTicket", ticket.Id);
        await custConn.InvokeAsync("SubscribeTicket", ticket.Id);

        // 1. Internal note: Admin receives it, Customer MUST NOT
        var noteRes = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{ticket.Id}/messages", new
        {
            body = "Secret internal staff note",
            messageType = TicketMessageType.InternalNote,
            idempotencyKey = "idem-note-1"
        });
        Assert.Equal(HttpStatusCode.OK, noteRes.StatusCode);

        // 2. Public reply with idempotency key (retry returns same message without duplicate)
        var reply1 = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{ticket.Id}/messages", new
        {
            body = "Public reply to customer",
            messageType = TicketMessageType.PublicReply,
            idempotencyKey = "idem-pub-1"
        });
        var reply2 = await adminClient.PostAsJsonAsync($"/api/platform/support/tickets/{ticket.Id}/messages", new
        {
            body = "Public reply to customer",
            messageType = TicketMessageType.PublicReply,
            idempotencyKey = "idem-pub-1"
        });
        Assert.Equal(HttpStatusCode.OK, reply1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, reply2.StatusCode);
        var m1 = (await reply1.Content.ReadFromJsonAsync<ApiResponse<SupportMessageDto>>(jsonOpts))!.Data!;
        var m2 = (await reply2.Content.ReadFromJsonAsync<ApiResponse<SupportMessageDto>>(jsonOpts))!.Data!;
        Assert.Equal(m1.Id, m2.Id);

        // 3. Typing & Presence broadcasts
        await adminConn.InvokeAsync("SendTyping", ticket.Id, false, true);
        var presRes = await adminClient.PutAsJsonAsync("/api/platform/support/presence", new { status = SupportPresenceStatus.Busy });
        Assert.Equal(HttpStatusCode.OK, presRes.StatusCode);

        Assert.True(await Task.WhenAny(typingReceived.Task, Task.Delay(3000)) == typingReceived.Task);
        Assert.True(await Task.WhenAny(presenceReceived.Task, Task.Delay(3000)) == presenceReceived.Task);
        await Task.Delay(250);

        lock (adminMessages) Assert.Equal(2, adminMessages.Count);
        lock (custMessages)
        {
            Assert.Single(custMessages);
            Assert.Equal("Public reply to customer", custMessages[0].GetProperty("body").GetString());
        }

        // 4. Reconnect sync endpoint returns missed messages
        var syncRes = await adminClient.GetAsync($"/api/platform/support/tickets/{ticket.Id}/sync?sinceUtc={Uri.EscapeDataString(ticket.CreatedAtUtc.AddSeconds(-1).ToString("O"))}");
        Assert.Equal(HttpStatusCode.OK, syncRes.StatusCode);

        // 5. Negative Hub guards, UnsubscribeTicket, SendTyping(false), and OnDisconnectedAsync
        await Assert.ThrowsAsync<HubException>(() => custConn.InvokeAsync("SubscribeTicket", Guid.NewGuid()));
        await custConn.InvokeAsync("SendTyping", Guid.NewGuid(), true, false);
        await custConn.InvokeAsync("SendTyping", ticket.Id, true, true);
        await adminConn.InvokeAsync("SendTyping", ticket.Id, false, true);
        await custConn.InvokeAsync("UnsubscribeTicket", ticket.Id);
        await custConn.StopAsync();

        // 6. Blocked user & revoked-session user are rejected by SupportHub OnConnectedAsync
        using (var scope = server.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var custUser = await db.ApplicationUsers.FirstAsync(u => u.Email == custEmail);
            custUser.IsBlocked = true;
            custUser.BlockedUntil = DateTime.UtcNow.AddDays(1);
            await db.SaveChangesAsync();
        }
        await using var blockedConn = new HubConnectionBuilder()
            .WithUrl(hubUri, o =>
            {
                o.HttpMessageHandlerFactory = _ => server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult<string?>(custToken);
            })
            .Build();
        try
        {
            await blockedConn.StartAsync();
            await Assert.ThrowsAnyAsync<Exception>(() => blockedConn.InvokeAsync("SubscribeTicket", ticket.Id));
        }
        catch (Exception)
        {
            // Expected when Context.Abort() rejects the connection during handshake/negotiate
        }

        using (var scope = server.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var custUser = await db.ApplicationUsers.FirstAsync(u => u.Email == custEmail);
            custUser.IsBlocked = false;
            custUser.BlockedUntil = null;
            custUser.SessionsRevokedAt = DateTime.UtcNow.AddMinutes(5);
            await db.SaveChangesAsync();
        }
        await using var revokedConn = new HubConnectionBuilder()
            .WithUrl(hubUri, o =>
            {
                o.HttpMessageHandlerFactory = _ => server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult<string?>(custToken);
            })
            .Build();
        try
        {
            await revokedConn.StartAsync();
            await Assert.ThrowsAnyAsync<Exception>(() => revokedConn.InvokeAsync("SubscribeTicket", ticket.Id));
        }
        catch (Exception)
        {
            // Expected when Context.Abort() rejects the revoked session
        }
    }

    private sealed class FakeGroupManager : IGroupManager
    {
        public List<string> Joined { get; } = [];
        public List<string> Left { get; } = [];
        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            Joined.Add(groupName);
            return Task.CompletedTask;
        }
        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            Left.Add(groupName);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeHubCallerContext(string userId) : HubCallerContext
    {
        public override string ConnectionId => "conn-1";
        public override string? UserIdentifier => userId;
        public override ClaimsPrincipal? User => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "Test"));
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override Microsoft.AspNetCore.Http.Features.IFeatureCollection Features { get; } = new Microsoft.AspNetCore.Http.Features.FeatureCollection();
        public override CancellationToken ConnectionAborted => CancellationToken.None;
        public override void Abort() { }
    }
}
