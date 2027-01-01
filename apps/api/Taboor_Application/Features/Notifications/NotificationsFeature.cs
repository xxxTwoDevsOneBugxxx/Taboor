using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Domain.Entities.Notifications;

namespace Taboor_Application.Features.Notifications;

public sealed record NotificationDto(
    Guid Id,
    string EventType,
    string TitleEn,
    string TitleAr,
    string BodyEn,
    string BodyAr,
    string? DeepLink,
    string ModuleKey,
    string? EntityType,
    string? EntityId,
    bool IsRead,
    DateTime? ReadAtUtc,
    DateTime CreatedAtUtc);

public sealed record NotificationPreferenceDto(
    string EventType,
    bool InAppEnabled,
    bool EmailEnabled,
    bool PushEnabled);

public sealed record GetMyNotificationsQuery(bool UnreadOnly = false, int PageNumber = 1, int PageSize = 20)
    : IRequest<(int UnreadCount, PagedResult<NotificationDto> Items)>;

public sealed class GetMyNotificationsQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService) : IRequestHandler<GetMyNotificationsQuery, (int UnreadCount, PagedResult<NotificationDto> Items)>
{
    public async Task<(int UnreadCount, PagedResult<NotificationDto> Items)> Handle(GetMyNotificationsQuery request, CancellationToken ct)
    {
        var userId = currentUserService.UserId ?? throw AppException.Unauthorized("Authentication is required.");
        var baseQuery = context.PlatformNotifications.AsNoTracking().Where(n => n.RecipientUserId == userId);

        var unreadCount = await baseQuery.CountAsync(n => !n.IsRead, ct);
        var query = request.UnreadOnly ? baseQuery.Where(n => !n.IsRead) : baseQuery;

        var page = Math.Max(1, request.PageNumber);
        var size = Math.Clamp(request.PageSize, 1, 50);
        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(n => n.CreatedAtUtc)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(n => new NotificationDto(
                n.Id, n.EventType, n.TitleEn, n.TitleAr, n.BodyEn, n.BodyAr,
                n.DeepLink, n.ModuleKey, n.EntityType, n.EntityId,
                n.IsRead, n.ReadAtUtc, n.CreatedAtUtc))
            .ToListAsync(ct);

        return (unreadCount, new PagedResult<NotificationDto>(items, page, size, total));
    }
}

public sealed record MarkNotificationReadCommand(Guid NotificationId) : IRequest<Unit>;

public sealed class MarkNotificationReadCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService) : IRequestHandler<MarkNotificationReadCommand, Unit>
{
    public async Task<Unit> Handle(MarkNotificationReadCommand request, CancellationToken ct)
    {
        var userId = currentUserService.UserId ?? throw AppException.Unauthorized("Authentication is required.");
        var notification = await context.PlatformNotifications
            .FirstOrDefaultAsync(n => n.Id == request.NotificationId && n.RecipientUserId == userId, ct)
            ?? throw AppException.NotFound("Notification not found.");

        notification.MarkAsRead(DateTime.UtcNow);
        await context.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public sealed record MarkAllNotificationsReadCommand : IRequest<int>;

public sealed class MarkAllNotificationsReadCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService) : IRequestHandler<MarkAllNotificationsReadCommand, int>
{
    public async Task<int> Handle(MarkAllNotificationsReadCommand request, CancellationToken ct)
    {
        var userId = currentUserService.UserId ?? throw AppException.Unauthorized("Authentication is required.");
        var utcNow = DateTime.UtcNow;
        var unread = await context.PlatformNotifications
            .Where(n => n.RecipientUserId == userId && !n.IsRead)
            .ToListAsync(ct);

        foreach (var n in unread)
        {
            n.MarkAsRead(utcNow);
        }

        if (unread.Count > 0)
        {
            await context.SaveChangesAsync(ct);
        }

        return unread.Count;
    }
}

public sealed record GetNotificationPreferencesQuery : IRequest<IReadOnlyList<NotificationPreferenceDto>>;

public sealed class GetNotificationPreferencesQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService) : IRequestHandler<GetNotificationPreferencesQuery, IReadOnlyList<NotificationPreferenceDto>>
{
    public async Task<IReadOnlyList<NotificationPreferenceDto>> Handle(GetNotificationPreferencesQuery request, CancellationToken ct)
    {
        var userId = currentUserService.UserId ?? throw AppException.Unauthorized("Authentication is required.");
        return await context.NotificationPreferences
            .AsNoTracking()
            .Where(p => p.UserId == userId)
            .OrderBy(p => p.EventType)
            .Select(p => new NotificationPreferenceDto(p.EventType, p.InAppEnabled, p.EmailEnabled, p.PushEnabled))
            .ToListAsync(ct);
    }
}

public sealed record UpdateNotificationPreferenceCommand(
    string EventType,
    bool InAppEnabled,
    bool EmailEnabled,
    bool PushEnabled) : IRequest<NotificationPreferenceDto>;

public sealed class UpdateNotificationPreferenceCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService) : IRequestHandler<UpdateNotificationPreferenceCommand, NotificationPreferenceDto>
{
    public async Task<NotificationPreferenceDto> Handle(UpdateNotificationPreferenceCommand request, CancellationToken ct)
    {
        var userId = currentUserService.UserId ?? throw AppException.Unauthorized("Authentication is required.");
        var eventType = request.EventType.Trim();
        var pref = await context.NotificationPreferences
            .FirstOrDefaultAsync(p => p.UserId == userId && p.EventType == eventType, ct);

        if (pref == null)
        {
            pref = NotificationPreference.Create(userId, eventType, request.InAppEnabled, request.EmailEnabled, request.PushEnabled);
            context.NotificationPreferences.Add(pref);
        }
        else
        {
            pref.Update(request.InAppEnabled, request.EmailEnabled, request.PushEnabled);
        }

        await context.SaveChangesAsync(ct);
        return new NotificationPreferenceDto(pref.EventType, pref.InAppEnabled, pref.EmailEnabled, pref.PushEnabled);
    }
}
