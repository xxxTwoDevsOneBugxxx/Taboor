using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Taboor_Application.Common.Interfaces;
using Taboor_Infrastructure.DB;

namespace Taboor_Infrastructure.Services;

public class SessionValidationService(
    ApplicationDbContext dbContext,
    IMemoryCache memoryCache) : ISessionValidationService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(2);

    private static string UserVersionKey(string userId) => $"session-ver:{userId}";

    public async Task<bool> IsSessionValidAsync(
        string userId,
        Guid? sessionId,
        DateTime? tokenIssuedAtUtc,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var version = memoryCache.GetOrCreate(UserVersionKey(userId), entry =>
        {
            entry.SlidingExpiration = TimeSpan.FromHours(1);
            return 0L;
        });

        var cacheKey = $"session-valid:v{version}:{userId}:{sessionId?.ToString() ?? "nosid"}";
        if (memoryCache.TryGetValue(cacheKey, out bool cachedValid))
        {
            // Still check temporary block expiration if cachedValid was false? No, invalidate on unblock/block;
            // if user had a temporary block that expires, short TTL (2m) or check DB when needed.
            if (cachedValid)
            {
                return true;
            }
        }

        var userState = await dbContext.ApplicationUsers
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.IsDeleted,
                u.IsActivated,
                u.IsBlocked,
                u.BlockedUntil,
                u.SessionsRevokedAt
            })
            .FirstOrDefaultAsync(ct);

        if (userState == null || userState.IsDeleted || !userState.IsActivated)
        {
            return false;
        }

        var now = DateTime.UtcNow;
        var isCurrentlyBlocked = userState.IsBlocked
            && (!userState.BlockedUntil.HasValue || userState.BlockedUntil.Value > now);

        if (isCurrentlyBlocked)
        {
            return false;
        }

        if (userState.SessionsRevokedAt.HasValue
            && tokenIssuedAtUtc.HasValue
            && tokenIssuedAtUtc.Value <= userState.SessionsRevokedAt.Value)
        {
            return false;
        }

        if (sessionId.HasValue)
        {
            var hasActiveSession = await dbContext.RefreshTokens
                .AsNoTracking()
                .AnyAsync(rt => rt.UserId == userId
                    && rt.SessionId == sessionId.Value
                    && !rt.IsRevoked
                    && rt.Expiry > now, ct);

            if (!hasActiveSession)
            {
                return false;
            }
        }

        memoryCache.Set(cacheKey, true, CacheDuration);
        return true;
    }

    public void InvalidateUser(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId)) return;
        var current = memoryCache.Get<long>(UserVersionKey(userId));
        memoryCache.Set(UserVersionKey(userId), current + 1, TimeSpan.FromHours(1));
    }
}
