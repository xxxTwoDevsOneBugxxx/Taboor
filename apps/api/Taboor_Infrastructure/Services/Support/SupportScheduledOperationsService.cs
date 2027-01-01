using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Support.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Support;
using Taboor_Infrastructure.DB;

namespace Taboor_Infrastructure.Services.Support;

public sealed class SupportScheduledOperationsService(
    IServiceScopeFactory scopeFactory,
    ILogger<SupportScheduledOperationsService> logger) : BackgroundService
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Catch up immediately on startup after IIS recycle/restart
        await SafeRunSweepAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(SweepInterval, stoppingToken);
                await SafeRunSweepAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error in SupportScheduledOperationsService loop.");
            }
        }
    }

    private async Task SafeRunSweepAsync(CancellationToken ct)
    {
        try
        {
            await RunSweepOnceAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogError(ex, "Support scheduled sweep failed.");
        }
    }

    public async Task RunSweepOnceAsync(CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLogService>();
        var storage = scope.ServiceProvider.GetRequiredService<ISupportAttachmentStorage>();
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationService>();
        var realtime = scope.ServiceProvider.GetRequiredService<ISupportRealtimePublisher>();

        var isSqlServer = db.Database.IsSqlServer();
        if (isSqlServer)
        {
            await using var conn = new SqlConnection(db.Database.GetConnectionString());
            await conn.OpenAsync(ct);
            await using var lockCmd = conn.CreateCommand();
            lockCmd.CommandText = "EXEC sp_getapplock @Resource = 'Taboor_SupportScheduledOps', @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 0";
            var rcParam = lockCmd.CreateParameter();
            rcParam.ParameterName = "@RETURN_VALUE";
            rcParam.Direction = System.Data.ParameterDirection.ReturnValue;
            lockCmd.Parameters.Add(rcParam);
            try
            {
                await lockCmd.ExecuteNonQueryAsync(ct);
                if (rcParam.Value is int code && code < 0) return;
            }
            catch
            {
                return;
            }

            await ExecuteSweepCoreAsync(db, audit, storage, notifications, realtime, ct);
        }
        else
        {
            await ExecuteSweepCoreAsync(db, audit, storage, notifications, realtime, ct);
        }
    }

    public static async Task ExecuteSweepCoreAsync(
        IApplicationDbContext db,
        IAuditLogService audit,
        ISupportAttachmentStorage storage,
        INotificationService notifications,
        ISupportRealtimePublisher realtime,
        CancellationToken ct)
    {
        var utcNow = DateTime.UtcNow;
        var settings = await db.SupportSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? SupportSettings.CreateDefault();

        // 1. Auto-close resolved tickets after 48h (configurable)
        var toAutoClose = await db.SupportTickets
            .Where(t => t.Status == TicketStatus.Resolved && t.AutoCloseAtUtc.HasValue && t.AutoCloseAtUtc.Value <= utcNow)
            .Take(100)
            .ToListAsync(ct);

        foreach (var t in toAutoClose)
        {
            t.TransitionStatus(TicketStatus.Closed, utcNow, settings.AutoCloseResolvedHours, "Auto-closed after resolution window.");
            await audit.WriteAsync(new AuditLogEntry(
                Action: "Support.TicketAutoClosed",
                EntityType: "SupportTicket",
                EntityId: t.Id.ToString(),
                TargetUserId: t.OwnerUserId,
                EventKey: HistoryEventKeys.SupportTicketClosed,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Support,
                Scope: HistoryScope.Platform,
                ResourceNameSnapshot: t.TicketNumber), saveChanges: false, ct);
        }

        // 2. Auto-archive closed tickets after 90 days
        var archiveCutoff = utcNow.AddDays(-settings.ArchiveAfterClosedDays);
        var toArchive = await db.SupportTickets
            .Where(t => !t.IsArchived && t.Status == TicketStatus.Closed && t.ClosedAtUtc.HasValue && t.ClosedAtUtc.Value <= archiveCutoff)
            .Take(100)
            .ToListAsync(ct);

        foreach (var t in toArchive)
        {
            t.Archive(utcNow);
            await audit.WriteAsync(new AuditLogEntry(
                Action: "Support.TicketArchived",
                EntityType: "SupportTicket",
                EntityId: t.Id.ToString(),
                EventKey: HistoryEventKeys.SupportTicketArchived,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Support,
                Scope: HistoryScope.Platform,
                ResourceNameSnapshot: t.TicketNumber), saveChanges: false, ct);
        }

        // 3. Expire temporary support access grants
        var expiredGrants = await db.SupportTemporaryAccessRequests
            .Where(r => r.Status == TemporaryAccessStatus.Approved && r.ExpiresAtUtc.HasValue && r.ExpiresAtUtc.Value <= utcNow)
            .Take(100)
            .ToListAsync(ct);

        foreach (var g in expiredGrants)
        {
            g.MarkExpired(utcNow);
        }

        // 4. Expired attachment retention cleanup
        var expiredAttachments = await db.SupportTicketAttachments
            .Where(a => !a.IsExpired && a.ExpiresAtUtc <= utcNow)
            .Take(100)
            .ToListAsync(ct);

        foreach (var att in expiredAttachments)
        {
            await storage.DeleteAsync(att.StorageKey, ct);
            att.MarkExpired(utcNow);
        }

        // 5. SLA Breaches & Warnings + Auto-Escalation
        var activeTickets = await db.SupportTickets
            .Where(t => t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed && !t.IsArchived)
            .Take(200)
            .ToListAsync(ct);

        foreach (var t in activeTickets)
        {
            if (!t.FirstResponseAtUtc.HasValue && t.FirstResponseDueAtUtc.HasValue && !t.FirstResponseBreached && utcNow > t.FirstResponseDueAtUtc.Value)
            {
                t.MarkFirstResponseBreached();
                await audit.WriteAsync(new AuditLogEntry(
                    Action: "Support.FirstResponseSlaBreached",
                    EntityType: "SupportTicket",
                    EntityId: t.Id.ToString(),
                    EventKey: HistoryEventKeys.SupportTicketSlaBreached,
                    ActionKey: HistoryActionKeys.Update,
                    ModuleKey: HistoryModuleKeys.Support,
                    Scope: HistoryScope.Platform,
                    ResourceNameSnapshot: t.TicketNumber), saveChanges: false, ct);
            }

            // Resolution SLA pauses ONLY when WaitingForCustomer
            if (t.Status != TicketStatus.WaitingForCustomer && t.ResolutionDueAtUtc.HasValue && !t.ResolutionBreached && utcNow > t.ResolutionDueAtUtc.Value)
            {
                t.MarkResolutionBreached();
                await audit.WriteAsync(new AuditLogEntry(
                    Action: "Support.ResolutionSlaBreached",
                    EntityType: "SupportTicket",
                    EntityId: t.Id.ToString(),
                    EventKey: HistoryEventKeys.SupportTicketSlaBreached,
                    ActionKey: HistoryActionKeys.Update,
                    ModuleKey: HistoryModuleKeys.Support,
                    Scope: HistoryScope.Platform,
                    ResourceNameSnapshot: t.TicketNumber), saveChanges: false, ct);
            }

            if (settings.AutoEscalationEnabled && (t.FirstResponseBreached || t.ResolutionBreached) && !t.AutoEscalatedAtUtc.HasValue && t.AssignedTeamId.HasValue)
            {
                var team = await db.SupportTeams.AsNoTracking().FirstOrDefaultAsync(tm => tm.Id == t.AssignedTeamId.Value, ct);
                if (team?.EscalationTargetTeamId is Guid targetTeamId)
                {
                    t.Escalate(targetTeamId, null, utcNow);
                    t.MarkAutoEscalated(utcNow);
                    await audit.WriteAsync(new AuditLogEntry(
                        Action: "Support.AutoEscalatedOnSlaBreach",
                        EntityType: "SupportTicket",
                        EntityId: t.Id.ToString(),
                        EventKey: HistoryEventKeys.SupportTicketEscalated,
                        ActionKey: HistoryActionKeys.Update,
                        ModuleKey: HistoryModuleKeys.Support,
                        Scope: HistoryScope.Platform,
                        ResourceNameSnapshot: t.TicketNumber,
                        Reason: "Automatic escalation due to SLA breach."), saveChanges: false, ct);
                }
            }
        }

        // 6. Agent hybrid presence (10m inactivity -> Away, 60s disconnected -> Offline)
        var awayCutoff = utcNow.AddMinutes(-10);
        var offlineCutoff = utcNow.AddSeconds(-60);
        var agentsToUpdate = await db.SupportAgentProfiles
            .Where(p =>
                (p.PresenceStatus == SupportPresenceStatus.Available && p.LastActivityAtUtc.HasValue && p.LastActivityAtUtc.Value <= awayCutoff) ||
                (p.PresenceStatus != SupportPresenceStatus.Offline && p.LastDisconnectedAtUtc.HasValue && p.LastDisconnectedAtUtc.Value <= offlineCutoff))
            .ToListAsync(ct);

        foreach (var ag in agentsToUpdate)
        {
            if (ag.LastDisconnectedAtUtc.HasValue && ag.LastDisconnectedAtUtc.Value <= offlineCutoff)
            {
                ag.MarkOffline(utcNow);
                await realtime.PublishPresenceChangedAsync(ag.UserId, SupportPresenceStatus.Offline, ct);
            }
            else if (ag.PresenceStatus == SupportPresenceStatus.Available && ag.LastActivityAtUtc.HasValue && ag.LastActivityAtUtc.Value <= awayCutoff)
            {
                ag.MarkAutoAway(utcNow);
                await realtime.PublishPresenceChangedAsync(ag.UserId, SupportPresenceStatus.Away, ct);
            }
        }

        await db.SaveChangesAsync(ct);
        await notifications.ProcessPendingDeliveriesAsync(ct);
    }
}
