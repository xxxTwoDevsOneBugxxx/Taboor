using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Reports.Common;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Services.Analytics;

public static class AnalyticsCoverageKeys
{
    public const string UserEngagement = "UserEngagement";
    public const string FeatureAdoption = "FeatureAdoption";
}

public sealed class AnalyticsInstrumentationService(
    IApplicationDbContext context,
    IMemoryCache cache,
    ILogger<AnalyticsInstrumentationService> logger) : IAnalyticsInstrumentationService
{
    public async Task RecordUserActivityAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId)) return;

        var utcNow = DateTime.UtcNow;
        var cairoDate = ReportDateRangeResolver.ToCairoDate(utcNow);
        var cacheKey = $"analytics:user:{userId}:{cairoDate:yyyy-MM-dd}";

        if (cache.TryGetValue(cacheKey, out _))
        {
            return;
        }

        try
        {
            await EnsureCoverageStateAsync(AnalyticsCoverageKeys.UserEngagement, utcNow, ct);

            var updated = await context.UserDailyActivities
                .Where(x => x.UserId == userId && x.ActivityDateCairo == cairoDate)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.LastSeenAtUtc, utcNow)
                    .SetProperty(x => x.TouchCount, x => x.TouchCount + 1), ct);

            if (updated == 0)
            {
                context.UserDailyActivities.Add(UserDailyActivity.Create(userId, cairoDate, utcNow));
                try
                {
                    await context.SaveChangesAsync(ct);
                }
                catch (DbUpdateException)
                {
                    // Concurrent first-touch on the same day is expected and safely ignored
                }
            }

            cache.Set(cacheKey, true, TimeSpan.FromMinutes(15));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to record daily user engagement activity.");
        }
    }

    public async Task RecordFeatureUsageAsync(
        string featureKey,
        Guid tenantId,
        Guid? branchId = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(featureKey) || tenantId == Guid.Empty) return;

        var utcNow = DateTime.UtcNow;
        var cairoDate = ReportDateRangeResolver.ToCairoDate(utcNow);
        var cacheKey = $"analytics:feat:{featureKey}:{tenantId}:{cairoDate:yyyy-MM-dd}";

        if (cache.TryGetValue(cacheKey, out _))
        {
            return;
        }

        try
        {
            await EnsureCoverageStateAsync(AnalyticsCoverageKeys.FeatureAdoption, utcNow, ct);

            var updated = await context.FeatureDailyUsages
                .Where(x => x.FeatureKey == featureKey && x.TenantId == tenantId && x.UsageDateCairo == cairoDate)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.LastUsedAtUtc, utcNow)
                    .SetProperty(x => x.EventCount, x => x.EventCount + 1)
                    .SetProperty(x => x.LastBranchId, branchId), ct);

            if (updated == 0)
            {
                context.FeatureDailyUsages.Add(FeatureDailyUsage.Create(featureKey, tenantId, branchId, cairoDate, utcNow));
                try
                {
                    await context.SaveChangesAsync(ct);
                }
                catch (DbUpdateException)
                {
                    // Concurrent first-usage on the same day is safely ignored
                }
            }

            cache.Set(cacheKey, true, TimeSpan.FromMinutes(15));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to record daily feature adoption usage for {FeatureKey}.", featureKey);
        }
    }

    private async Task EnsureCoverageStateAsync(string key, DateTime utcNow, CancellationToken ct)
    {
        var coverageCacheKey = $"analytics:cov:{key}";
        if (cache.TryGetValue(coverageCacheKey, out _)) return;

        var exists = await context.AnalyticsCoverageStates
            .AsNoTracking()
            .AnyAsync(x => x.Key == key, ct);

        if (!exists)
        {
            context.AnalyticsCoverageStates.Add(
                AnalyticsCoverageState.Create(key, utcNow, "Initialized on first recorded analytics event."));
            try
            {
                await context.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Concurrent initialization is harmless
            }
        }

        cache.Set(coverageCacheKey, true, TimeSpan.FromHours(12));
    }
}
