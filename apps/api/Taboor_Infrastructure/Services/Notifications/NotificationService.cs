using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Support.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities.Notifications;
using Taboor_Domain.Entities.Support;

namespace Taboor_Infrastructure.Services.Notifications;

public sealed class NotificationService(
    IApplicationDbContext context,
    ISupportRealtimePublisher realtimePublisher,
    IEmailSender emailSender,
    ILogger<NotificationService> logger) : INotificationService
{
    public async Task<PlatformNotification?> NotifyAsync(NotificationDispatchRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.RecipientUserId))
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(request.DeduplicationKey))
        {
            var exists = await context.PlatformNotifications
                .AsNoTracking()
                .AnyAsync(n => n.RecipientUserId == request.RecipientUserId && n.DeduplicationKey == request.DeduplicationKey, ct);
            if (exists)
            {
                return null;
            }
        }

        var pref = await context.NotificationPreferences
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == request.RecipientUserId && p.EventType == request.EventType, ct);

        var settings = await context.SupportSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        var inAppAllowed = (settings?.InAppNotificationsEnabled ?? true) && (pref?.InAppEnabled ?? true);
        if (!inAppAllowed)
        {
            return null;
        }

        var notification = PlatformNotification.Create(
            request.RecipientUserId,
            request.EventType,
            request.TitleEn,
            request.TitleAr,
            request.BodyEn,
            request.BodyAr,
            request.ModuleKey,
            request.DeepLink,
            request.EntityType,
            request.EntityId,
            request.DeduplicationKey,
            request.MetadataJson);

        context.PlatformNotifications.Add(notification);

        var inAppLog = NotificationDeliveryLog.CreatePending(notification.Id, NotificationChannel.InApp);
        inAppLog.MarkDelivered(DateTime.UtcNow);
        context.NotificationDeliveryLogs.Add(inAppLog);

        var suppressForViewing = (settings?.SuppressEmailWhenViewing ?? true) &&
                                 request.ActiveViewingTicketId.HasValue &&
                                 realtimePublisher.IsUserActivelyViewingTicket(request.RecipientUserId, request.ActiveViewingTicketId.Value);

        var emailAllowed = request.SendEmail &&
                           (settings?.EmailNotificationsEnabled ?? true) &&
                           (pref?.EmailEnabled ?? true) &&
                           !suppressForViewing;

        NotificationDeliveryLog? emailLog = null;
        if (emailAllowed)
        {
            emailLog = NotificationDeliveryLog.CreatePending(notification.Id, NotificationChannel.Email);
            context.NotificationDeliveryLogs.Add(emailLog);
        }

        await context.SaveChangesAsync(ct);

        await realtimePublisher.PublishNotificationAsync(notification, ct);

        if (emailLog != null)
        {
            await TrySendEmailAsync(notification, emailLog, ct);
        }

        return notification;
    }

    public async Task<int> ProcessPendingDeliveriesAsync(CancellationToken ct = default)
    {
        var utcNow = DateTime.UtcNow;
        var pending = await context.NotificationDeliveryLogs
            .Where(l => l.Status == NotificationDeliveryStatus.Pending &&
                        l.Channel == NotificationChannel.Email &&
                        (!l.NextAttemptAtUtc.HasValue || l.NextAttemptAtUtc.Value <= utcNow))
            .OrderBy(l => l.CreatedAtUtc)
            .Take(50)
            .ToListAsync(ct);

        var processed = 0;
        foreach (var log in pending)
        {
            var notification = await context.PlatformNotifications
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == log.NotificationId, ct);
            if (notification == null)
            {
                log.MarkFailed("Notification not found.", utcNow);
                await context.SaveChangesAsync(ct);
                continue;
            }

            await TrySendEmailAsync(notification, log, ct);
            processed++;
        }

        return processed;
    }

    private async Task TrySendEmailAsync(PlatformNotification notification, NotificationDeliveryLog log, CancellationToken ct)
    {
        var utcNow = DateTime.UtcNow;
        try
        {
            var recipient = await context.ApplicationUsers
                .AsNoTracking()
                .Where(u => u.Id == notification.RecipientUserId && !u.IsDeleted && !u.IsBlocked)
                .Select(u => new { u.Email, u.PreferredLanguage })
                .FirstOrDefaultAsync(ct);

            if (recipient == null || string.IsNullOrWhiteSpace(recipient.Email))
            {
                log.MarkFailed("Recipient email unavailable.", utcNow);
                await context.SaveChangesAsync(ct);
                return;
            }

            var isAr = recipient.PreferredLanguage?.StartsWith("ar", StringComparison.OrdinalIgnoreCase) ?? false;
            var subject = isAr ? notification.TitleAr : notification.TitleEn;
            var body = isAr ? notification.BodyAr : notification.BodyEn;
            var html = $"<div dir=\"{(isAr ? "rtl" : "ltr")}\" style=\"font-family:sans-serif;\"><h3>{System.Net.WebUtility.HtmlEncode(subject)}</h3><p>{System.Net.WebUtility.HtmlEncode(body)}</p></div>";

            await emailSender.SendEmailAsync(recipient.Email, subject, html, body);
            log.MarkDelivered(utcNow);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to deliver email notification {NotificationId}.", notification.Id);
            log.MarkFailed(ex.Message, utcNow, TimeSpan.FromMinutes(5));
        }

        await context.SaveChangesAsync(ct);
    }
}
