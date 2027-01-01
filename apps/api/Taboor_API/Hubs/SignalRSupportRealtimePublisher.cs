using Microsoft.AspNetCore.SignalR;
using Taboor_Application.Features.Support.Common;
using Taboor_Domain.Entities.Notifications;
using Taboor_Domain.Entities.Support;

namespace Taboor_API.Hubs;

public sealed class SignalRSupportRealtimePublisher(
    IHubContext<SupportHub> hubContext,
    SupportConnectionTracker tracker) : ISupportRealtimePublisher
{
    public bool IsUserActivelyViewingTicket(string userId, Guid ticketId) =>
        tracker.IsUserActivelyViewingTicket(userId, ticketId);

    public async Task PublishTicketCreatedAsync(SupportTicket ticket, CancellationToken ct = default)
    {
        var payload = new SupportRealtimeTicketEvent(ticket.Id, ticket.TicketNumber, "TicketCreated", new
        {
            ticket.Id,
            ticket.TicketNumber,
            ticket.Subject,
            Status = ticket.Status.ToString(),
            Priority = ticket.Priority.ToString(),
            Source = ticket.Source.ToString(),
            ticket.OwnerUserId,
            ticket.AssignedAgentId,
            ticket.AssignedTeamId,
            ticket.LastActivityAtUtc
        }, DateTime.UtcNow);

        await hubContext.Clients.Group(SupportHubGroups.StaffAll).SendAsync("TicketCreated", payload, ct);
        await hubContext.Clients.Group(SupportHubGroups.User(ticket.OwnerUserId)).SendAsync("TicketCreated", payload, ct);
    }

    public async Task PublishTicketUpdatedAsync(SupportTicket ticket, string eventType, object? payload = null, CancellationToken ct = default)
    {
        var evt = new SupportRealtimeTicketEvent(ticket.Id, ticket.TicketNumber, eventType, payload ?? new
        {
            ticket.Id,
            ticket.TicketNumber,
            Status = ticket.Status.ToString(),
            Priority = ticket.Priority.ToString(),
            ticket.CategoryId,
            ticket.AssignedAgentId,
            ticket.AssignedTeamId,
            ticket.FirstResponseBreached,
            ticket.ResolutionBreached,
            ticket.LastActivityAtUtc
        }, DateTime.UtcNow);

        await hubContext.Clients.Group(SupportHubGroups.StaffAll).SendAsync("TicketUpdated", evt, ct);
        await hubContext.Clients.Group(SupportHubGroups.TicketPublic(ticket.Id)).SendAsync("TicketUpdated", evt, ct);
        await hubContext.Clients.Group(SupportHubGroups.User(ticket.OwnerUserId)).SendAsync("TicketUpdated", evt, ct);
    }

    public async Task PublishMessageCreatedAsync(
        SupportTicket ticket,
        SupportTicketMessage message,
        string senderName,
        IReadOnlyList<SupportAttachmentSummary> attachments,
        CancellationToken ct = default)
    {
        var evt = new SupportRealtimeMessageEvent(
            ticket.Id,
            message.Id,
            message.SenderUserId,
            senderName,
            message.MessageType,
            message.Body,
            message.ReplyToMessageId,
            message.CreatedAtUtc,
            attachments);

        if (message.MessageType == TicketMessageType.InternalNote)
        {
            // Strictly internal staff only: NEVER send to TicketPublic or OwnerUser!
            await hubContext.Clients.Group(SupportHubGroups.TicketStaff(ticket.Id)).SendAsync("MessageCreated", evt, ct);
            await hubContext.Clients.Group(SupportHubGroups.StaffAll).SendAsync("TicketActivityPing", new
            {
                ticketId = ticket.Id,
                isInternalNote = true,
                lastActivityAtUtc = message.CreatedAtUtc
            }, ct);
            return;
        }

        await hubContext.Clients.Group(SupportHubGroups.TicketPublic(ticket.Id)).SendAsync("MessageCreated", evt, ct);
        await hubContext.Clients.Group(SupportHubGroups.StaffAll).SendAsync("TicketActivityPing", new
        {
            ticketId = ticket.Id,
            isInternalNote = false,
            lastActivityAtUtc = message.CreatedAtUtc
        }, ct);
        await hubContext.Clients.Group(SupportHubGroups.User(ticket.OwnerUserId)).SendAsync("TicketActivityPing", new
        {
            ticketId = ticket.Id,
            isInternalNote = false,
            lastActivityAtUtc = message.CreatedAtUtc
        }, ct);
    }

    public async Task PublishReadReceiptAsync(
        Guid ticketId,
        string userId,
        Guid? lastReadMessageId,
        DateTime readAtUtc,
        bool staffOnly,
        CancellationToken ct = default)
    {
        var payload = new { ticketId, userId, lastReadMessageId, readAtUtc };
        var group = staffOnly ? SupportHubGroups.TicketStaff(ticketId) : SupportHubGroups.TicketPublic(ticketId);
        await hubContext.Clients.Group(group).SendAsync("ReadReceiptUpdated", payload, ct);
    }

    public async Task PublishPresenceChangedAsync(string agentUserId, SupportPresenceStatus status, CancellationToken ct = default)
    {
        await hubContext.Clients.Group(SupportHubGroups.StaffAll).SendAsync("AgentPresenceUpdated", new
        {
            agentUserId,
            status = status.ToString(),
            updatedAtUtc = DateTime.UtcNow
        }, ct);
    }

    public async Task PublishNotificationAsync(PlatformNotification notification, CancellationToken ct = default)
    {
        await hubContext.Clients.Group(SupportHubGroups.User(notification.RecipientUserId)).SendAsync("NotificationCreated", new
        {
            notification.Id,
            notification.EventType,
            notification.TitleEn,
            notification.TitleAr,
            notification.BodyEn,
            notification.BodyAr,
            notification.DeepLink,
            notification.ModuleKey,
            notification.EntityType,
            notification.EntityId,
            notification.IsRead,
            notification.CreatedAtUtc
        }, ct);
    }
}
