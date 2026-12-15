using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Support.Common;
using Taboor_Application.Resources;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Settings.Security;

public interface ISecurityRuntimeService
{
    Task EnsureSessionCapacityAsync(string userId, int? maxConcurrentSessions, CancellationToken ct = default);

    Task NotifyNewSessionAsync(
        ApplicationUser user,
        Guid sessionId,
        string? clientType,
        string? browser,
        string? operatingSystem,
        SecurityPlatformSettings settings,
        CancellationToken ct = default);

    Task NotifyPasswordChangedAsync(
        ApplicationUser user,
        string deduplicationId,
        SecurityPlatformSettings settings,
        CancellationToken ct = default);

    Task NotifyAccountLockoutAsync(
        ApplicationUser user,
        DateTimeOffset lockoutEnd,
        SecurityPlatformSettings settings,
        CancellationToken ct = default);

    Task NotifySessionRevokedAsync(
        ApplicationUser user,
        string deduplicationId,
        SecurityPlatformSettings settings,
        CancellationToken ct = default);
}

public sealed class SecurityRuntimeService(
    IApplicationDbContext context,
    IStringLocalizer<SettingsResources> localizer,
    INotificationService? notificationService = null) : ISecurityRuntimeService
{
    public async Task EnsureSessionCapacityAsync(
        string userId,
        int? maxConcurrentSessions,
        CancellationToken ct = default)
    {
        if (!maxConcurrentSessions.HasValue || maxConcurrentSessions.Value <= 0)
        {
            return;
        }

        var now = DateTime.UtcNow;
        var activeSessionsCount = await context.RefreshTokens
            .AsNoTracking()
            .Where(rt =>
                rt.UserId == userId &&
                !rt.IsRevoked &&
                !rt.IsUsed &&
                rt.Expiry > now)
            .Select(rt => rt.SessionId)
            .Distinct()
            .CountAsync(ct);

        if (activeSessionsCount >= maxConcurrentSessions.Value)
        {
            throw AppException.Forbidden(
                localizer["Security.Runtime.MaxSessionsReached", maxConcurrentSessions.Value],
                "MAX_CONCURRENT_SESSIONS_REACHED");
        }
    }

    public Task NotifyNewSessionAsync(
        ApplicationUser user,
        Guid sessionId,
        string? clientType,
        string? browser,
        string? operatingSystem,
        SecurityPlatformSettings settings,
        CancellationToken ct = default)
    {
        if (!settings.NotifyNewSession || notificationService is null)
        {
            return Task.CompletedTask;
        }

        var clientInfo = string.Join(" · ",
            new[] { clientType, browser, operatingSystem }
                .Where(x => !string.IsNullOrWhiteSpace(x)));
        var suffixEn = string.IsNullOrWhiteSpace(clientInfo) ? "" : $" ({clientInfo})";
        var suffixAr = string.IsNullOrWhiteSpace(clientInfo) ? "" : $" ({clientInfo})";

        return SafeNotifyAsync(new NotificationDispatchRequest(
            RecipientUserId: user.Id,
            EventType: "Security.NewSession",
            TitleEn: "New Sign-In Session Detected",
            TitleAr: "تم رصد جلسة تسجيل دخول جديدة",
            BodyEn: $"A new sign-in session was started for your account{suffixEn} at {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC.",
            BodyAr: $"تم بدء جلسة تسجيل دخول جديدة لحسابك{suffixAr} في {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC.",
            ModuleKey: HistoryModuleKeys.Users,
            EntityType: "UserSession",
            EntityId: sessionId.ToString(),
            SendEmail: true,
            DeduplicationKey: $"sec-new-session:{sessionId}"), ct);
    }

    public Task NotifyPasswordChangedAsync(
        ApplicationUser user,
        string deduplicationId,
        SecurityPlatformSettings settings,
        CancellationToken ct = default)
    {
        if (!settings.NotifyPasswordChanged || notificationService is null)
        {
            return Task.CompletedTask;
        }

        return SafeNotifyAsync(new NotificationDispatchRequest(
            RecipientUserId: user.Id,
            EventType: "Security.PasswordChanged",
            TitleEn: "Account Password Updated",
            TitleAr: "تم تحديث كلمة مرور الحساب",
            BodyEn: $"Your account password was updated on {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC.",
            BodyAr: $"تم تحديث كلمة مرور حسابك في {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC.",
            ModuleKey: HistoryModuleKeys.Users,
            EntityType: "User",
            EntityId: user.Id,
            SendEmail: true,
            DeduplicationKey: $"sec-pwd-changed:{user.Id}:{deduplicationId}"), ct);
    }

    public Task NotifyAccountLockoutAsync(
        ApplicationUser user,
        DateTimeOffset lockoutEnd,
        SecurityPlatformSettings settings,
        CancellationToken ct = default)
    {
        if (!settings.NotifyAccountLockout || notificationService is null)
        {
            return Task.CompletedTask;
        }

        return SafeNotifyAsync(new NotificationDispatchRequest(
            RecipientUserId: user.Id,
            EventType: "Security.AccountLockout",
            TitleEn: "Temporary Account Lockout",
            TitleAr: "تم قفل الحساب مؤقتاً",
            BodyEn: $"Multiple failed sign-in attempts triggered a temporary lockout until {lockoutEnd.UtcDateTime:yyyy-MM-dd HH:mm} UTC.",
            BodyAr: $"تسببت محاولات تسجيل دخول فاشلة متكررة في قفل الحساب مؤقتاً حتى {lockoutEnd.UtcDateTime:yyyy-MM-dd HH:mm} UTC.",
            ModuleKey: HistoryModuleKeys.Users,
            EntityType: "User",
            EntityId: user.Id,
            SendEmail: true,
            DeduplicationKey: $"sec-lockout:{user.Id}:{lockoutEnd.ToUnixTimeSeconds()}"), ct);
    }

    public Task NotifySessionRevokedAsync(
        ApplicationUser user,
        string deduplicationId,
        SecurityPlatformSettings settings,
        CancellationToken ct = default)
    {
        if (!settings.NotifySessionRevoked || notificationService is null)
        {
            return Task.CompletedTask;
        }

        return SafeNotifyAsync(new NotificationDispatchRequest(
            RecipientUserId: user.Id,
            EventType: "Security.SessionRevoked",
            TitleEn: "Account Session Revoked",
            TitleAr: "تم إنهاء جلسة في حسابك",
            BodyEn: $"An administrator revoked active session access on {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC.",
            BodyAr: $"قام المشرف بإنهاء صلاحية جلسة نشطة في حسابك بتاريخ {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC.",
            ModuleKey: HistoryModuleKeys.Users,
            EntityType: "UserSession",
            EntityId: user.Id,
            SendEmail: true,
            DeduplicationKey: $"sec-session-revoked:{user.Id}:{deduplicationId}"), ct);
    }

    private async Task SafeNotifyAsync(NotificationDispatchRequest request, CancellationToken ct)
    {
        try
        {
            await notificationService!.NotifyAsync(request, ct);
        }
        catch
        {
            // Security notifications must not block core authentication or session revocation if email/notification delivery fails.
        }
    }
}
