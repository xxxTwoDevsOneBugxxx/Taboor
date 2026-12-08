using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Taboor_Application.Features.History.Options;
using Taboor_Infrastructure.DB;

namespace Taboor_Infrastructure.Services;

/// <summary>
/// Periodically removes expired history records (such as 90-day view logs) in bounded batches
/// using a SQL Server distributed application lock (<c>sp_getapplock</c>) for multi-instance safety.
/// </summary>
public sealed class HistoryRetentionCleanupService(
    IServiceScopeFactory scopeFactory,
    IOptions<HistoryRetentionOptions> options,
    ILogger<HistoryRetentionCleanupService> logger) : BackgroundService
{
    private const string AppLockResourceName = "Taboor_HistoryRetentionCleanup";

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

        var interval = TimeSpan.FromMinutes(Math.Max(1, opts.CleanupIntervalMinutes));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunCleanupOnceAsync(utcNow: null, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "History retention cleanup cycle failed.");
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
    /// Executes a single bounded cleanup cycle and returns the total number of expired rows deleted.
    /// </summary>
    public async Task<int> RunCleanupOnceAsync(DateTime? utcNow = null, CancellationToken ct = default)
    {
        var opts = options.Value;
        var batchSize = Math.Clamp(opts.BatchSize, 1, 10_000);
        var maxBatches = Math.Clamp(opts.MaxBatchesPerRun, 1, 500);
        var cutoffUtc = utcNow ?? DateTime.UtcNow;

        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        if (!dbContext.Database.IsSqlServer())
        {
            return await RunNonSqlServerCleanupAsync(dbContext, cutoffUtc, batchSize, maxBatches, ct);
        }

        return await RunSqlServerCleanupAsync(dbContext, cutoffUtc, batchSize, maxBatches, ct);
    }

    private async Task<int> RunSqlServerCleanupAsync(
        ApplicationDbContext dbContext,
        DateTime cutoffUtc,
        int batchSize,
        int maxBatches,
        CancellationToken ct)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var connection = dbContext.Database.GetDbConnection();
        var dbTransaction = transaction.GetDbTransaction();

        var lockResult = await AcquireAppLockAsync(connection, dbTransaction, ct);
        if (lockResult < 0)
        {
            logger.LogDebug("Skipped history retention cleanup because another instance holds lock '{LockName}' (result={Result}).", AppLockResourceName, lockResult);
            await transaction.RollbackAsync(ct);
            return 0;
        }

        var totalDeleted = 0;
        for (var batch = 0; batch < maxBatches; batch++)
        {
            ct.ThrowIfCancellationRequested();

            var batchParam = new SqlParameter("@batchSize", batchSize);
            var cutoffParam = new SqlParameter("@cutoffUtc", SqlDbType.DateTime2) { Value = cutoffUtc };

            var deleted = await dbContext.Database.ExecuteSqlRawAsync(
                "DELETE TOP (@batchSize) FROM [AuditLogs] WHERE [RetentionExpiresAt] IS NOT NULL AND [RetentionExpiresAt] <= @cutoffUtc;",
                [batchParam, cutoffParam],
                ct);

            totalDeleted += deleted;
            if (deleted < batchSize)
            {
                break;
            }
        }

        await transaction.CommitAsync(ct);

        if (totalDeleted > 0)
        {
            logger.LogInformation("History retention cleanup removed {DeletedCount} expired audit log record(s).", totalDeleted);
        }

        return totalDeleted;
    }

    private static async Task<int> AcquireAppLockAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = "EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 0;";

        var resourceParam = cmd.CreateParameter();
        resourceParam.ParameterName = "@resource";
        resourceParam.DbType = DbType.String;
        resourceParam.Value = AppLockResourceName;
        cmd.Parameters.Add(resourceParam);

        var resultParam = cmd.CreateParameter();
        resultParam.ParameterName = "@result";
        resultParam.DbType = DbType.Int32;
        resultParam.Direction = ParameterDirection.Output;
        cmd.Parameters.Add(resultParam);

        await cmd.ExecuteNonQueryAsync(ct);
        return Convert.ToInt32(resultParam.Value);
    }

    private async Task<int> RunNonSqlServerCleanupAsync(
        ApplicationDbContext dbContext,
        DateTime cutoffUtc,
        int batchSize,
        int maxBatches,
        CancellationToken ct)
    {
        var totalDeleted = 0;
        for (var batch = 0; batch < maxBatches; batch++)
        {
            ct.ThrowIfCancellationRequested();
            var expired = await dbContext.AuditLogs
                .Where(a => a.RetentionExpiresAt != null && a.RetentionExpiresAt <= cutoffUtc)
                .OrderBy(a => a.RetentionExpiresAt)
                .Take(batchSize)
                .ToListAsync(ct);

            if (expired.Count == 0)
            {
                break;
            }

            dbContext.AuditLogs.RemoveRange(expired);
            await dbContext.SaveChangesAsync(ct);
            totalDeleted += expired.Count;

            if (expired.Count < batchSize)
            {
                break;
            }
        }

        if (totalDeleted > 0)
        {
            logger.LogInformation("History retention cleanup removed {DeletedCount} expired audit log record(s).", totalDeleted);
        }

        return totalDeleted;
    }
}
