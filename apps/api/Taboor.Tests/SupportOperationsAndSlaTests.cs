using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Common;
using Taboor_Application.Features.Support.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities.Support;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services.Support;
using Xunit;

namespace Taboor.Tests;

public class SupportOperationsAndSlaTests
{
    [Fact]
    public void SlaCalculator_Respects_WorkingHours_Weekends_Holidays_And_Pause()
    {
        var settings = SupportSettings.CreateDefault();
        settings.UpdateSlaAndSchedule(
            "Africa/Cairo",
            """{"sunday":{"enabled":true,"start":"09:00","end":"17:00"},"monday":{"enabled":true,"start":"09:00","end":"17:00"},"tuesday":{"enabled":true,"start":"09:00","end":"17:00"},"wednesday":{"enabled":true,"start":"09:00","end":"17:00"},"thursday":{"enabled":true,"start":"09:00","end":"17:00"},"friday":{"enabled":false,"start":"09:00","end":"17:00"},"saturday":{"enabled":false,"start":"09:00","end":"17:00"}}""",
            """["2026-12-20"]""",
            """{"High":{"firstResponseMinutes":60,"resolutionMinutes":480}}""",
            30,
            true,
            "admin-1");

        // Created on Friday (weekend in Egypt) at 10:00 Cairo (08:00 UTC)
        var fridayUtc = new DateTime(2026, 12, 18, 8, 0, 0, DateTimeKind.Utc);
        var targets = SupportSlaCalculator.GetTargets(TicketPriority.High, settings.SlaTargetsJson);
        var firstRespDue = SupportSlaCalculator.CalculateDueDateUtc(fridayUtc, targets.FirstResponseMinutes, settings.TimezoneId, settings.WorkingHoursJson, settings.HolidaysJson);
        var resolutionDue = SupportSlaCalculator.CalculateDueDateUtc(fridayUtc, targets.ResolutionMinutes, settings.TimezoneId, settings.WorkingHoursJson, settings.HolidaysJson);

        // Next working day after Friday/Saturday is Sunday Dec 20 (holiday!), so starts Monday Dec 21 at 09:00 Cairo (07:00 UTC)
        Assert.Equal(new DateTime(2026, 12, 21, 8, 0, 0, DateTimeKind.Utc), firstRespDue);
        Assert.Equal(new DateTime(2026, 12, 21, 15, 0, 0, DateTimeKind.Utc), resolutionDue);

        // Pause & Resume shifts due dates by exact paused duration
        var ticket = SupportTicket.Create(
            "TBR-2026-009001", "SLA Pause Test", "Body",
            "user-1", "user-1", TicketSource.MobileApp,
            Guid.NewGuid(), TicketPriority.Medium, null, null,
            firstRespDue, resolutionDue, fridayUtc);

        var pauseStart = new DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc);
        ticket.TransitionStatus(TicketStatus.WaitingForCustomer, pauseStart);
        Assert.True(ticket.ResolutionPausedAtUtc.HasValue);

        var resumeAt = pauseStart.AddMinutes(90);
        ticket.TransitionStatus(TicketStatus.InProgress, resumeAt);
        Assert.False(ticket.ResolutionPausedAtUtc.HasValue);
        Assert.Equal(resolutionDue.AddMinutes(90), ticket.ResolutionDueAtUtc);

        ticket.MarkResolutionBreached();
        Assert.True(ticket.ResolutionBreached);
    }

    [Fact]
    public async Task AttachmentStorage_Validates_Extensions_Sizes_And_Reads_Safely()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"taboor_att_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var env = new TestHostEnvironment(tempRoot);
            var storage = new SupportAttachmentStorage(env);
            var settings = SupportSettings.CreateDefault();

            await using var badBytes = new MemoryStream(new byte[] { 1, 2, 3, 4 });
            await Assert.ThrowsAsync<AppException>(() =>
                storage.SaveAsync(badBytes, "malware.exe", "application/octet-stream", settings, CancellationToken.None));

            await using var pngBytes = new MemoryStream(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            var stored = await storage.SaveAsync(pngBytes, "../../proof.png", "image/png", settings, CancellationToken.None);

            Assert.Equal("proof.png", stored.SafeFileName);
            Assert.False(Path.IsPathRooted(stored.StorageKey));
            {
                await using var readStream = await storage.OpenReadAsync(stored.StorageKey, CancellationToken.None);
                Assert.NotNull(readStream);
                Assert.Equal(8, readStream!.Length);
            }

            await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public async Task ScheduledOperations_Monitors_SlaBreaches_And_AutoArchives()
    {
        await using var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(conn)
            .Options;
        var utcNow = DateTime.UtcNow;

        await using (var setupDb = new ApplicationDbContext(options))
        {
            await setupDb.Database.EnsureCreatedAsync();
            var settings = SupportSettings.CreateDefault();
            setupDb.SupportSettings.Add(settings);

            var cat = SupportCategory.Create("ops-cat", "Ops", "عمليات", null, null, 1);
            setupDb.SupportCategories.Add(cat);
            var breached = SupportTicket.Create(
                "TBR-2026-001001", "Breached", "Desc", "u1", "u1", TicketSource.MobileApp,
                cat.Id, TicketPriority.Urgent, null, null,
                utcNow.AddMinutes(-30), utcNow.AddHours(-1), utcNow.AddHours(-2));
            var oldClosed = SupportTicket.Create(
                "TBR-2026-001002", "Old Closed", "Desc", "u1", "u1", TicketSource.MobileApp,
                cat.Id, TicketPriority.Low, null, null, null, null, utcNow.AddDays(-130));
            oldClosed.TransitionStatus(TicketStatus.Closed, utcNow.AddDays(-120));
            setupDb.SupportTickets.AddRange(breached, oldClosed);
            await setupDb.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        services.AddScoped(_ => new ApplicationDbContext(options));
        services.AddScoped<IAuditLogService, NoOpAuditService>();
        services.AddScoped<ISupportAttachmentStorage>(_ => new SupportAttachmentStorage(new TestHostEnvironment(Path.GetTempPath())));
        services.AddScoped<INotificationService, NoOpNotificationService>();
        services.AddScoped<ISupportRealtimePublisher, NoOpRealtimePublisher>();
        using var sp = services.BuildServiceProvider();

        var service = new SupportScheduledOperationsService(
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<SupportScheduledOperationsService>.Instance);

        await service.RunSweepOnceAsync(CancellationToken.None);

        await using var verifyDb = new ApplicationDbContext(options);
        var archived = await verifyDb.SupportTickets.SingleAsync(t => t.TicketNumber == "TBR-2026-001002");
        var breachedAfter = await verifyDb.SupportTickets.SingleAsync(t => t.TicketNumber == "TBR-2026-001001");
        Assert.True(archived.IsArchived);
        Assert.True(breachedAfter.FirstResponseBreached);
        Assert.True(breachedAfter.ResolutionBreached);
    }

    private sealed class TestHostEnvironment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Taboor.Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class NoOpAuditService : IAuditLogService
    {
        public Task WriteAsync(AuditLogEntry entry, bool throwOnFailure = true, CancellationToken ct = default) => Task.CompletedTask;
        public Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class NoOpNotificationService : INotificationService
    {
        public Task<Taboor_Domain.Entities.Notifications.PlatformNotification?> NotifyAsync(NotificationDispatchRequest request, CancellationToken ct = default)
            => Task.FromResult<Taboor_Domain.Entities.Notifications.PlatformNotification?>(null);
        public Task<int> ProcessPendingDeliveriesAsync(CancellationToken ct = default) => Task.FromResult(0);
    }

    private sealed class NoOpRealtimePublisher : ISupportRealtimePublisher
    {
        public Task PublishTicketCreatedAsync(SupportTicket ticket, CancellationToken ct = default) => Task.CompletedTask;
        public Task PublishTicketUpdatedAsync(SupportTicket ticket, string eventType, object? payload = null, CancellationToken ct = default) => Task.CompletedTask;
        public Task PublishMessageCreatedAsync(SupportTicket ticket, SupportTicketMessage message, string senderDisplayName, IReadOnlyList<SupportAttachmentSummary> attachments, CancellationToken ct = default) => Task.CompletedTask;
        public Task PublishReadReceiptAsync(Guid ticketId, string readerUserId, Guid? lastReadMessageId, DateTime readAtUtc, bool isStaffReader, CancellationToken ct = default) => Task.CompletedTask;
        public Task PublishPresenceChangedAsync(string userId, SupportPresenceStatus status, CancellationToken ct = default) => Task.CompletedTask;
        public Task PublishNotificationAsync(Taboor_Domain.Entities.Notifications.PlatformNotification notification, CancellationToken ct = default) => Task.CompletedTask;
        public bool IsUserActivelyViewingTicket(string userId, Guid ticketId) => false;
    }
}
