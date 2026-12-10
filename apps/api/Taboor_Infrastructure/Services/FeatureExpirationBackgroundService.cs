using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Subscriptions.Options;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Services;

/// <summary>
/// Bounded, idempotent, multi-instance-safe background reconciliation service for expired
/// global feature restrictions and tenant/branch feature overrides.
/// Note: Request-time evaluation in FeatureResolutionService already ignores expired records even when this service is idle.
/// </summary>
public sealed class FeatureExpirationBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<SubscriptionLifecycleOptions> options,
    ILogger<FeatureExpirationBackgroundService> logger) : BackgroundService
{
    private const string AppLockResource = "Taboor_FeatureExpirationSweep";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opts = options.Value;
        var interval = TimeSpan.FromMinutes(Math.Clamp(opts.IntervalMinutes, 1, 1440));

        // Initial catch-up sweep shortly after startup
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            await RunSweepAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Initial feature expiration sweep failed.");
        }

        using var timer = new PeriodicTimer(interval);
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunSweepAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Feature expiration background sweep encountered an error.");
            }
        }
    }

    public async Task<int> RunSweepAsync(CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var cacheService = scope.ServiceProvider.GetRequiredService<IFeatureCacheService>();
        var auditLogService = scope.ServiceProvider.GetRequiredService<IAuditLogService>();

        var dbContext = context as DbContext;
        var isSqlServer = dbContext?.Database.IsSqlServer() == true;
        var batchSize = Math.Clamp(options.Value.BatchSize, 10, 500);
        var totalProcessed = 0;

        while (!ct.IsCancellationRequested)
        {
            var processedInBatch = 0;
            await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                if (isSqlServer && dbContext is not null)
                {
                    var conn = dbContext.Database.GetDbConnection();
                    if (conn.State != ConnectionState.Open)
                    {
                        await conn.OpenAsync(ct);
                    }

                    using var cmd = conn.CreateCommand();
                    cmd.Transaction = transaction.GetDbTransaction();
                    cmd.CommandText = "EXEC @res = sp_getapplock @Resource = @name, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 0";
                    var pName = cmd.CreateParameter();
                    pName.ParameterName = "@name";
                    pName.Value = AppLockResource;
                    cmd.Parameters.Add(pName);

                    var pRes = cmd.CreateParameter();
                    pRes.ParameterName = "@res";
                    pRes.DbType = DbType.Int32;
                    pRes.Direction = ParameterDirection.Output;
                    cmd.Parameters.Add(pRes);

                    await cmd.ExecuteNonQueryAsync(ct);
                    var lockResult = Convert.ToInt32(pRes.Value);
                    if (lockResult < 0)
                    {
                        await transaction.RollbackAsync(ct);
                        return totalProcessed;
                    }
                }

                var now = DateTime.UtcNow;

                var expiredFlags = await context.GlobalFeatureFlags
                    .Where(f =>
                        (!f.IsEnabled || f.RestrictionMode != FeatureRestrictionMode.None) &&
                        f.ExpiresAt.HasValue &&
                        f.ExpiresAt.Value <= now)
                    .OrderBy(f => f.ExpiresAt)
                    .Take(batchSize)
                    .ToListAsync(ct);

                foreach (var flag in expiredFlags)
                {
                    var prev = new Dictionary<string, object?>
                    {
                        ["isEnabled"] = flag.IsEnabled,
                        ["restrictionMode"] = flag.RestrictionMode.ToString(),
                        ["expiresAt"] = flag.ExpiresAt
                    };
                    flag.MarkExpiredProcessed(now);
                    await auditLogService.WriteAsync(new AuditLogEntry(
                        Action: "Feature.GlobalExpired",
                        EntityType: "GlobalFeatureFlag",
                        EntityId: flag.FeatureKey,
                        EventKey: HistoryEventKeys.FeatureGlobalExpired,
                        ActionKey: HistoryActionKeys.Update,
                        ModuleKey: HistoryModuleKeys.Features,
                        ResourceNameSnapshot: flag.FeatureKey,
                        Scope: HistoryScope.Platform,
                        PreviousValues: prev,
                        NewValues: new Dictionary<string, object?>
                        {
                            ["isEnabled"] = true,
                            ["restrictionMode"] = FeatureRestrictionMode.None.ToString()
                        },
                        Reason: "Automatic expiration of temporary global restriction."), saveChanges: false, ct: ct);
                    processedInBatch++;
                }

                var remainingBudget = Math.Max(1, batchSize - processedInBatch);
                var expiredOverrides = await context.FeatureOverrides
                    .Include(o => o.Tenant)
                    .Include(o => o.Branch)
                    .Where(o => o.IsActive && o.ExpiresAt.HasValue && o.ExpiresAt.Value <= now)
                    .OrderBy(o => o.ExpiresAt)
                    .Take(remainingBudget)
                    .ToListAsync(ct);

                var touchedTenantIds = new HashSet<Guid>();
                foreach (var ov in expiredOverrides)
                {
                    var prev = new Dictionary<string, object?>
                    {
                        ["isActive"] = ov.IsActive,
                        ["overrideState"] = ov.State.ToString(),
                        ["restrictionMode"] = ov.RestrictionMode.ToString(),
                        ["expiresAt"] = ov.ExpiresAt
                    };
                    ov.MarkExpired(now);
                    touchedTenantIds.Add(ov.TenantId);
                    await auditLogService.WriteAsync(new AuditLogEntry(
                        Action: "Feature.OverrideExpired",
                        EntityType: "FeatureOverride",
                        EntityId: ov.Id.ToString(),
                        EventKey: HistoryEventKeys.FeatureOverrideExpired,
                        ActionKey: HistoryActionKeys.Update,
                        ModuleKey: HistoryModuleKeys.Features,
                        ResourceNameSnapshot: ov.Branch is not null
                            ? $"{ov.Tenant.Name} / {ov.Branch.Name} ({ov.FeatureKey})"
                            : $"{ov.Tenant.Name} ({ov.FeatureKey})",
                        Scope: HistoryScope.Platform,
                        TenantId: ov.TenantId,
                        BranchId: ov.BranchId,
                        PreviousValues: prev,
                        NewValues: new Dictionary<string, object?>
                        {
                            ["isActive"] = false,
                            ["expiredProcessedAt"] = ov.ExpiredProcessedAt
                        },
                        Reason: "Automatic expiration of temporary feature override."), saveChanges: false, ct: ct);
                    processedInBatch++;
                }

                if (processedInBatch > 0)
                {
                    await context.SaveChangesAsync(ct);
                    if (expiredFlags.Count > 0)
                    {
                        await cacheService.BumpGlobalVersionAsync(ct);
                    }
                    foreach (var tid in touchedTenantIds)
                    {
                        await cacheService.BumpTenantVersionAsync(tid, ct);
                    }
                }

                await transaction.CommitAsync(ct);
                totalProcessed += processedInBatch;

                if (processedInBatch < batchSize)
                {
                    break;
                }
            }
            catch
            {
                await transaction.RollbackAsync(ct);
                throw;
            }
        }

        return totalProcessed;
    }
}
