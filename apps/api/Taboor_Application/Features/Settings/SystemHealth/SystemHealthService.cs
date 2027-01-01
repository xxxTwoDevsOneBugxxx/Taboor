using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Settings.Email;
using Taboor_Application.Resources;
using Taboor_Domain.Entities.Settings;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Settings.SystemHealth;

public enum HealthCheckStatus
{
    Healthy = 1,
    Degraded = 2,
    Unhealthy = 3,
    Unknown = 4
}

public sealed record HealthComponentStatusDto(
    string Key,
    string Name,
    HealthCheckStatus Status,
    string Summary,
    double? LatencyMs,
    DateTime CheckedAtUtc,
    IReadOnlyDictionary<string, string?> Details);

public sealed record SystemHealthSnapshotDto(
    HealthCheckStatus OverallStatus,
    DateTime GeneratedAtUtc,
    string ApplicationVersion,
    string RuntimeVersion,
    string EnvironmentName,
    double ProcessUptimeSeconds,
    double? WorkingSetMb,
    long? ManagedMemoryMb,
    long TotalRequestsObserved,
    long ServerErrorCount,
    double? AverageRequestLatencyMs,
    IReadOnlyList<HealthComponentStatusDto> Components,
    string HostingLimitationsNotice);

public sealed class SystemHealthTelemetry
{
    public DateTime ProcessStartedAtUtc { get; } = DateTime.UtcNow;
    private long _totalRequests;
    private long _serverErrors;
    private long _totalLatencyMicroseconds;
    private DateTime? _lastBackgroundSweepUtc;
    private string? _lastBackgroundSweepError;
    private readonly ConcurrentQueue<(DateTime AtUtc, double LatencyMs, int StatusCode)> _recentSamples = new();

    public void RecordHttpRequest(double latencyMs, int statusCode)
    {
        Interlocked.Increment(ref _totalRequests);
        if (statusCode >= 500)
        {
            Interlocked.Increment(ref _serverErrors);
        }
        Interlocked.Add(ref _totalLatencyMicroseconds, (long)(latencyMs * 1000));

        _recentSamples.Enqueue((DateTime.UtcNow, latencyMs, statusCode));
        while (_recentSamples.Count > 500 && _recentSamples.TryDequeue(out _)) { }
    }

    public void RecordBackgroundSweep(DateTime utcNow, string? error = null)
    {
        _lastBackgroundSweepUtc = utcNow;
        _lastBackgroundSweepError = error;
    }

    public (long TotalRequests, long ServerErrors, double? AvgLatencyMs, DateTime? LastSweepUtc, string? LastSweepError) GetSnapshot()
    {
        var total = Interlocked.Read(ref _totalRequests);
        var errors = Interlocked.Read(ref _serverErrors);
        var avg = total > 0
            ? Math.Round(Interlocked.Read(ref _totalLatencyMicroseconds) / 1000.0 / total, 2)
            : (double?)null;
        return (total, errors, avg, _lastBackgroundSweepUtc, _lastBackgroundSweepError);
    }
}

public interface ISystemHealthService
{
    Task<SystemHealthSnapshotDto> GetHealthSnapshotAsync(bool includeStorageWriteProbe = false, CancellationToken ct = default);
}

public sealed class SystemHealthService(
    IApplicationDbContext context,
    IEmailManagementService emailManagementService,
    IConfiguration configuration,
    IHostEnvironment hostEnvironment,
    SystemHealthTelemetry telemetry,
    IStringLocalizer<SettingsResources> localizer) : ISystemHealthService
{
    public async Task<SystemHealthSnapshotDto> GetHealthSnapshotAsync(
        bool includeStorageWriteProbe = false,
        CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var components = new List<HealthComponentStatusDto>();

        // 1. Database connectivity, latency & pending migrations
        components.Add(await CheckDatabaseAsync(now, ct));

        // 2. Email service & recent 24h submission failures
        components.Add(await CheckEmailAsync(now, ct));

        // 3. Notification failures in last 24h
        components.Add(await CheckNotificationsAsync(now, ct));

        // 4. Background operations & stale-run detection
        components.Add(CheckBackgroundOperations(now));

        // 5. Storage capability & free space (probe write/read/delete only when explicitly requested)
        components.Add(await CheckStorageAsync(now, includeStorageWriteProbe, ct));

        // 6. External services configuration status (no secrets exposed)
        components.Add(CheckExternalProviders(now));

        // 7. SignalR (single-instance status honestly reported as Unknown if not metered)
        components.Add(new HealthComponentStatusDto(
            Key: "signalr",
            Name: localizer["Health.Component.SignalR"].Value,
            Status: HealthCheckStatus.Unknown,
            Summary: localizer["Health.SignalR.UnknownSummary"].Value,
            LatencyMs: null,
            CheckedAtUtc: now,
            Details: new Dictionary<string, string?>
            {
                ["hubPath"] = "/hubs/support",
                ["backplane"] = "Single-instance in-process"
            }));

        var snap = telemetry.GetSnapshot();
        double? workingSetMb = null;
        long? managedMb = null;
        try
        {
            using var proc = Process.GetCurrentProcess();
            workingSetMb = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 2);
            managedMb = GC.GetTotalMemory(false) / (1024 * 1024);
        }
        catch
        {
            // Shared IIS may restrict Process metrics -> leave null (Unknown)
        }

        var overall = components.Any(c => c.Status == HealthCheckStatus.Unhealthy)
            ? HealthCheckStatus.Unhealthy
            : components.Any(c => c.Status == HealthCheckStatus.Degraded)
                ? HealthCheckStatus.Degraded
                : HealthCheckStatus.Healthy;

        var appVersion = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "1.0.0";
        return new SystemHealthSnapshotDto(
            OverallStatus: overall,
            GeneratedAtUtc: now,
            ApplicationVersion: appVersion,
            RuntimeVersion: RuntimeInformation.FrameworkDescription,
            EnvironmentName: hostEnvironment.EnvironmentName,
            ProcessUptimeSeconds: Math.Round((now - telemetry.ProcessStartedAtUtc).TotalSeconds, 1),
            WorkingSetMb: workingSetMb,
            ManagedMemoryMb: managedMb,
            TotalRequestsObserved: snap.TotalRequests,
            ServerErrorCount: snap.ServerErrors,
            AverageRequestLatencyMs: snap.AvgLatencyMs,
            Components: components,
            HostingLimitationsNotice: localizer["Health.HostingNotice"].Value);
    }

    private async Task<HealthComponentStatusDto> CheckDatabaseAsync(DateTime now, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            if (context is not DbContext db)
            {
                return new HealthComponentStatusDto(
                    "database", localizer["Health.Component.Database"].Value, HealthCheckStatus.Unknown,
                    "DbContext unavailable", null, now, new Dictionary<string, string?>());
            }

            var canConnect = await db.Database.CanConnectAsync(ct);
            sw.Stop();

            int? pendingMigrations = null;
            if (db.Database.IsRelational() &&
                db.Database.ProviderName?.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) == true)
            {
                try
                {
                    var pending = await db.Database.GetPendingMigrationsAsync(ct);
                    pendingMigrations = pending.Count();
                }
                catch
                {
                    // Non-fatal if migration history table is restricted
                }
            }

            var status = !canConnect
                ? HealthCheckStatus.Unhealthy
                : pendingMigrations > 0 || sw.ElapsedMilliseconds > 1000
                    ? HealthCheckStatus.Degraded
                    : HealthCheckStatus.Healthy;

            return new HealthComponentStatusDto(
                "database",
                localizer["Health.Component.Database"].Value,
                status,
                canConnect
                    ? localizer["Health.Database.Connected", sw.ElapsedMilliseconds].Value
                    : localizer["Health.Database.Unreachable"].Value,
                sw.Elapsed.TotalMilliseconds,
                now,
                new Dictionary<string, string?>
                {
                    ["provider"] = db.Database.ProviderName,
                    ["pendingMigrations"] = pendingMigrations?.ToString() ?? "Unknown"
                });
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new HealthComponentStatusDto(
                "database",
                localizer["Health.Component.Database"].Value,
                HealthCheckStatus.Unhealthy,
                ex.GetType().Name,
                sw.Elapsed.TotalMilliseconds,
                now,
                new Dictionary<string, string?>());
        }
    }

    private async Task<HealthComponentStatusDto> CheckEmailAsync(DateTime now, CancellationToken ct)
    {
        var statusDto = await emailManagementService.GetServiceStatusAsync(ct);
        var since = now.AddHours(-24);
        var recentFailures = await context.EmailDeliveryLogs
            .AsNoTracking()
            .CountAsync(l => l.Status == EmailDeliveryStatus.Failed && l.CreatedAtUtc >= since, ct);

        var status = !statusDto.CredentialsConfigured
            ? HealthCheckStatus.Degraded
            : recentFailures > 5 || statusDto.EffectiveStatus == "TemporarilyUnavailable"
                ? HealthCheckStatus.Degraded
                : HealthCheckStatus.Healthy;

        var statusLabel = localizer[$"Health.Email.Status.{statusDto.EffectiveStatus}"];
        var localizedEmailStatus = statusLabel.ResourceNotFound ? statusDto.EffectiveStatus : statusLabel.Value;

        return new HealthComponentStatusDto(
            "email",
            localizer["Health.Component.Email"].Value,
            status,
            localizer["Health.Email.Summary", localizedEmailStatus, recentFailures].Value,
            null,
            now,
            new Dictionary<string, string?>
            {
                ["provider"] = statusDto.ProviderName,
                ["securityMode"] = statusDto.SecurityMode,
                ["credentialsConfigured"] = statusDto.CredentialsConfigured.ToString(),
                ["recent24hFailures"] = recentFailures.ToString()
            });
    }

    private async Task<HealthComponentStatusDto> CheckNotificationsAsync(DateTime now, CancellationToken ct)
    {
        var since = now.AddHours(-24);
        var failedCount = await context.NotificationDeliveryLogs
            .AsNoTracking()
            .CountAsync(l => l.Status == NotificationDeliveryStatus.Failed && l.CreatedAtUtc >= since, ct);
        var pendingCount = await context.NotificationDeliveryLogs
            .AsNoTracking()
            .CountAsync(l => l.Status == NotificationDeliveryStatus.Pending, ct);

        var status = failedCount > 10 ? HealthCheckStatus.Degraded : HealthCheckStatus.Healthy;
        return new HealthComponentStatusDto(
            "notifications",
            localizer["Health.Component.Notifications"].Value,
            status,
            localizer["Health.Notifications.Summary", failedCount, pendingCount].Value,
            null,
            now,
            new Dictionary<string, string?>
            {
                ["recent24hFailed"] = failedCount.ToString(),
                ["pendingRetries"] = pendingCount.ToString()
            });
    }

    private HealthComponentStatusDto CheckBackgroundOperations(DateTime now)
    {
        var snap = telemetry.GetSnapshot();
        if (!snap.LastSweepUtc.HasValue)
        {
            return new HealthComponentStatusDto(
                "backgroundJobs",
                localizer["Health.Component.BackgroundJobs"].Value,
                HealthCheckStatus.Unknown,
                localizer["Health.Background.NotRunYet"].Value,
                null,
                now,
                new Dictionary<string, string?>());
        }

        var ageMinutes = (now - snap.LastSweepUtc.Value).TotalMinutes;
        var status = !string.IsNullOrWhiteSpace(snap.LastSweepError) || ageMinutes > 10
            ? HealthCheckStatus.Degraded
            : HealthCheckStatus.Healthy;

        return new HealthComponentStatusDto(
            "backgroundJobs",
            localizer["Health.Component.BackgroundJobs"].Value,
            status,
            localizer["Health.Background.LastSweep", Math.Round(ageMinutes, 1)].Value,
            null,
            now,
            new Dictionary<string, string?>
            {
                ["lastSweepUtc"] = snap.LastSweepUtc.Value.ToString("O"),
                ["lastError"] = snap.LastSweepError
            });
    }

    private async Task<HealthComponentStatusDto> CheckStorageAsync(
        DateTime now,
        bool includeWriteProbe,
        CancellationToken ct)
    {
        var root = Path.Combine(hostEnvironment.ContentRootPath, "App_Data");
        string? freeSpaceMb = null;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(hostEnvironment.ContentRootPath) ?? "C:\\");
            freeSpaceMb = Math.Round(drive.AvailableFreeSpace / (1024.0 * 1024.0), 0).ToString();
        }
        catch
        {
            // Shared IIS may deny DriveInfo
        }

        if (!includeWriteProbe)
        {
            var exists = Directory.Exists(root);
            return new HealthComponentStatusDto(
                "storage",
                localizer["Health.Component.Storage"].Value,
                exists ? HealthCheckStatus.Healthy : HealthCheckStatus.Unknown,
                exists ? localizer["Health.Storage.PresentNoProbe"].Value : localizer["Health.Storage.NotCreated"].Value,
                null,
                now,
                new Dictionary<string, string?>
                {
                    ["freeSpaceMb"] = freeSpaceMb ?? "Unknown"
                });
        }

        var sw = Stopwatch.StartNew();
        try
        {
            Directory.CreateDirectory(root);
            var probePath = Path.Combine(root, $".health-probe-{Guid.NewGuid():N}.tmp");
            await File.WriteAllTextAsync(probePath, "taboor-health-probe", ct);
            var readBack = await File.ReadAllTextAsync(probePath, ct);
            File.Delete(probePath);
            sw.Stop();

            var ok = readBack == "taboor-health-probe";
            return new HealthComponentStatusDto(
                "storage",
                localizer["Health.Component.Storage"].Value,
                ok ? HealthCheckStatus.Healthy : HealthCheckStatus.Unhealthy,
                ok ? localizer["Health.Storage.ProbeOk", sw.ElapsedMilliseconds].Value : localizer["Health.Storage.ProbeMismatch"].Value,
                sw.Elapsed.TotalMilliseconds,
                now,
                new Dictionary<string, string?>
                {
                    ["freeSpaceMb"] = freeSpaceMb ?? "Unknown"
                });
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new HealthComponentStatusDto(
                "storage",
                localizer["Health.Component.Storage"].Value,
                HealthCheckStatus.Unhealthy,
                ex.GetType().Name,
                sw.Elapsed.TotalMilliseconds,
                now,
                new Dictionary<string, string?>
                {
                    ["freeSpaceMb"] = freeSpaceMb ?? "Unknown"
                });
        }
    }

    private HealthComponentStatusDto CheckExternalProviders(DateTime now)
    {
        var google = !string.IsNullOrWhiteSpace(configuration["Authentication:Google:ClientId"]) ||
                     !string.IsNullOrWhiteSpace(configuration["GoogleAuth:ClientId"]);
        var facebook = !string.IsNullOrWhiteSpace(configuration["Authentication:Facebook:AppId"]) ||
                       !string.IsNullOrWhiteSpace(configuration["FacebookAuth:AppId"]);

        return new HealthComponentStatusDto(
            "externalServices",
            localizer["Health.Component.ExternalServices"].Value,
            HealthCheckStatus.Healthy,
            localizer[
                "Health.OAuth.Summary",
                google ? localizer["Health.OAuth.Configured"].Value : localizer["Health.OAuth.NotConfigured"].Value,
                facebook ? localizer["Health.OAuth.Configured"].Value : localizer["Health.OAuth.NotConfigured"].Value].Value,
            null,
            now,
            new Dictionary<string, string?>
            {
                ["googleOAuthConfigured"] = google.ToString(),
                ["facebookOAuthConfigured"] = facebook.ToString()
            });
    }
}
