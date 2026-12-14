using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Taboor_Application.Features.Settings.Announcements;
using Taboor_Application.Features.Settings.MobileApp;
using Taboor_Application.Features.Settings.SystemHealth;
using Taboor_Infrastructure.DB;

namespace Taboor_Infrastructure.Services.Settings;

/// <summary>
/// Bounded background processor for Phase 10 scheduled announcements and mobile release policies.
/// Uses SQL Server sp_getapplock to prevent duplicate execution across instances.
/// </summary>
public sealed class PlatformOperationsBackgroundService(
    IServiceScopeFactory scopeFactory,
    SystemHealthTelemetry telemetry,
    ILogger<PlatformOperationsBackgroundService> logger) : BackgroundService
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await SafeSweepAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(SweepInterval, stoppingToken);
                await SafeSweepAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task SafeSweepAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            if (db.Database.ProviderName?.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) == true)
            {
                var conn = db.Database.GetDbConnection();
                if (conn.State != System.Data.ConnectionState.Open)
                {
                    await conn.OpenAsync(ct);
                }

                await using var lockCmd = conn.CreateCommand();
                lockCmd.CommandText = "EXEC sp_getapplock @Resource = 'Taboor_PlatformOperations', @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 0";
                var rc = lockCmd.CreateParameter();
                rc.ParameterName = "@RETURN_VALUE";
                rc.Direction = System.Data.ParameterDirection.ReturnValue;
                lockCmd.Parameters.Add(rc);
                await lockCmd.ExecuteNonQueryAsync(ct);
                if (rc.Value is int code && code < 0)
                {
                    return;
                }
            }

            var announcementService = scope.ServiceProvider.GetRequiredService<IAnnouncementService>();
            await announcementService.ProcessScheduledAnnouncementsAsync(ct);

            var mobilePolicyService = scope.ServiceProvider.GetRequiredService<IMobileAppPolicyService>();
            await mobilePolicyService.ProcessScheduledPoliciesAsync(ct);

            telemetry.RecordBackgroundSweep(DateTime.UtcNow, error: null);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "PlatformOperationsBackgroundService sweep failed.");
            telemetry.RecordBackgroundSweep(DateTime.UtcNow, error: ex.GetType().Name);
        }
    }
}
