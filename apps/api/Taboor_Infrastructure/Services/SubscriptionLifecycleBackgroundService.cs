using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Subscriptions.Options;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;

namespace Taboor_Infrastructure.Services;

/// <summary>
/// Periodically transitions expired Active/Trialing subscriptions to Expired and executes
/// due scheduled cancellations in bounded batches using a SQL Server distributed lock
/// (<c>sp_getapplock</c>) for multi-instance safety and restart catch-up.
/// </summary>
public sealed class SubscriptionLifecycleBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<SubscriptionLifecycleOptions> options,
    ILogger<SubscriptionLifecycleBackgroundService> logger) : BackgroundService
{
    private const string AppLockResourceName = "Taboor_SubscriptionLifecycleSweep";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opts = options.Value;
        var startupDelay = TimeSpan.FromSeconds(Math.Max(0, opts.StartupDelaySeconds));
        if (startupDelay > TimeSpan.Zero)
        {
            try
            {
                await Task.Delay(startupDelay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }

        var interval = TimeSpan.FromMinutes(Math.Max(1, opts.IntervalMinutes));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunLifecycleSweepOnceAsync(utcNow: null, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Subscription lifecycle sweep failed.");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    /// <summary>
    /// Executes a single bounded lifecycle sweep and returns the number of subscriptions transitioned.
    /// </summary>
    public async Task<int> RunLifecycleSweepOnceAsync(DateTime? utcNow = null, CancellationToken ct = default)
    {
        var opts = options.Value;
        var batchSize = Math.Clamp(opts.BatchSize, 1, 500);
        var maxBatches = Math.Clamp(opts.MaxBatchesPerRun, 1, 200);
        var effectiveNow = utcNow ?? DateTime.UtcNow;

        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var auditLogService = scope.ServiceProvider.GetRequiredService<IAuditLogService>();

        if (!dbContext.Database.IsSqlServer())
        {
            return await ProcessBatchesAsync(dbContext, auditLogService, effectiveNow, batchSize, maxBatches, ct);
        }

        return await RunSqlServerSweepAsync(dbContext, auditLogService, effectiveNow, batchSize, maxBatches, ct);
    }

    private async Task<int> RunSqlServerSweepAsync(
        ApplicationDbContext dbContext,
        IAuditLogService auditLogService,
        DateTime effectiveNow,
        int batchSize,
        int maxBatches,
        CancellationToken ct)
    {
        await using var lockTx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var lockAcquired = false;

        try
        {
            var conn = dbContext.Database.GetDbConnection();
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = lockTx.GetDbTransaction();
            cmd.CommandText = "DECLARE @result INT; EXEC @result = sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 0; SELECT @result;";
            cmd.Parameters.Add(new SqlParameter("@res", AppLockResourceName));

            var scalar = await cmd.ExecuteScalarAsync(ct);
            var lockCode = scalar is int i ? i : Convert.ToInt32(scalar);
            if (lockCode < 0)
            {
                logger.LogInformation("Skipping subscription lifecycle sweep because another instance holds the lock ({LockCode}).", lockCode);
                await lockTx.RollbackAsync(ct);
                return 0;
            }

            lockAcquired = true;
            var processed = await ProcessBatchesInCurrentTransactionAsync(dbContext, auditLogService, effectiveNow, batchSize, maxBatches, ct);
            await lockTx.CommitAsync(ct);
            return processed;
        }
        catch
        {
            if (lockAcquired)
            {
                await lockTx.RollbackAsync(ct);
            }
            throw;
        }
    }

    private static async Task<int> ProcessBatchesAsync(
        ApplicationDbContext dbContext,
        IAuditLogService auditLogService,
        DateTime effectiveNow,
        int batchSize,
        int maxBatches,
        CancellationToken ct)
    {
        var total = 0;
        for (var batch = 0; batch < maxBatches; batch++)
        {
            ct.ThrowIfCancellationRequested();
            var count = await ProcessSingleBatchAsync(dbContext, auditLogService, effectiveNow, batchSize, ct);
            total += count;
            if (count < batchSize)
            {
                break;
            }
        }

        return total;
    }

    private static async Task<int> ProcessBatchesInCurrentTransactionAsync(
        ApplicationDbContext dbContext,
        IAuditLogService auditLogService,
        DateTime effectiveNow,
        int batchSize,
        int maxBatches,
        CancellationToken ct)
    {
        var total = 0;
        for (var batch = 0; batch < maxBatches; batch++)
        {
            ct.ThrowIfCancellationRequested();
            var count = await ProcessSingleBatchAsync(dbContext, auditLogService, effectiveNow, batchSize, ct);
            total += count;
            if (count < batchSize)
            {
                break;
            }
        }

        return total;
    }

    private static async Task<int> ProcessSingleBatchAsync(
        ApplicationDbContext dbContext,
        IAuditLogService auditLogService,
        DateTime effectiveNow,
        int batchSize,
        CancellationToken ct)
    {
        var dueSubs = await dbContext.TenantSubscriptions
            .Include(s => s.Tenant)
            .Include(s => s.Plan)
            .Where(s =>
                (s.Status == SubscriptionStatus.Active && s.EndDate <= effectiveNow) ||
                (s.Status == SubscriptionStatus.Trialing && (!s.TrialEndsAt.HasValue || s.TrialEndsAt.Value <= effectiveNow)))
            .OrderBy(s => s.EndDate)
            .ThenBy(s => s.Id)
            .Take(batchSize)
            .ToListAsync(ct);

        if (dueSubs.Count == 0)
        {
            return 0;
        }

        foreach (var sub in dueSubs)
        {
            var prevStatus = sub.Status.ToString();
            var wasTrial = sub.Status == SubscriptionStatus.Trialing;
            var planName = !string.IsNullOrWhiteSpace(sub.PlanNameSnapshot)
                ? sub.PlanNameSnapshot
                : sub.Plan.Name;
            var resourceSnapshot = $"{sub.Tenant.Name} — {planName}";

            if (sub.CancelAtPeriodEnd)
            {
                var history = sub.ExecuteScheduledCancellation(actorUserId: null);
                dbContext.TenantSubscriptionTermHistories.Add(history);

                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: "Subscription.CancellationExecuted",
                    EntityType: "TenantSubscription",
                    EntityId: sub.Id.ToString(),
                    PreviousValues: new Dictionary<string, object?>
                    {
                        ["status"] = prevStatus,
                        ["cancelAtPeriodEnd"] = true
                    },
                    NewValues: new Dictionary<string, object?>
                    {
                        ["status"] = sub.Status.ToString(),
                        ["cancelAtPeriodEnd"] = false,
                        ["reason"] = sub.CancellationReason
                    },
                    EventKey: HistoryEventKeys.SubscriptionCancellationExecuted,
                    ActionKey: HistoryActionKeys.Cancel,
                    ModuleKey: HistoryModuleKeys.Subscriptions,
                    ResourceNameSnapshot: resourceSnapshot,
                    Scope: HistoryScope.Platform,
                    TenantId: sub.TenantId,
                    Reason: sub.CancellationReason), saveChanges: false, ct: ct);
            }
            else
            {
                var history = sub.Expire(actorUserId: null);
                dbContext.TenantSubscriptionTermHistories.Add(history);

                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: wasTrial ? "Subscription.TrialExpired" : "Subscription.Expired",
                    EntityType: "TenantSubscription",
                    EntityId: sub.Id.ToString(),
                    PreviousValues: new Dictionary<string, object?>
                    {
                        ["status"] = prevStatus
                    },
                    NewValues: new Dictionary<string, object?>
                    {
                        ["status"] = sub.Status.ToString(),
                        ["endDate"] = sub.EndDate,
                        ["trialEndsAt"] = sub.TrialEndsAt
                    },
                    EventKey: wasTrial ? HistoryEventKeys.TrialExpired : HistoryEventKeys.SubscriptionExpired,
                    ActionKey: HistoryActionKeys.Update,
                    ModuleKey: HistoryModuleKeys.Subscriptions,
                    ResourceNameSnapshot: resourceSnapshot,
                    Scope: HistoryScope.Platform,
                    TenantId: sub.TenantId), saveChanges: false, ct: ct);
            }
        }

        await dbContext.SaveChangesAsync(ct);
        return dueSubs.Count;
    }
}
