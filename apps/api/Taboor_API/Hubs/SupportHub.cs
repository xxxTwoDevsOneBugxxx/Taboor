using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Support.Common;
using Taboor_Domain.Entities.Support;

namespace Taboor_API.Hubs;

[Authorize]
public sealed class SupportHub(
    IApplicationDbContext context,
    IPlatformPermissionService permissionService,
    SupportConnectionTracker tracker) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId) || !await IsActiveUserSessionAsync(userId, Context.ConnectionAborted))
        {
            Context.Abort();
            return;
        }

        tracker.AddConnection(userId, Context.ConnectionId);
        await Groups.AddToGroupAsync(Context.ConnectionId, SupportHubGroups.User(userId));

        var isAdmin = await permissionService.IsPlatformAdminAsync(userId, Context.ConnectionAborted);
        var perms = isAdmin
            ? Taboor_Application.Common.Security.PermissionRegistry.Default.AllKeys
            : await permissionService.GetEffectivePermissionsAsync(userId, Context.ConnectionAborted);

        if (SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, SupportHubGroups.StaffAll);
            var profile = await context.SupportAgentProfiles.FirstOrDefaultAsync(p => p.UserId == userId, Context.ConnectionAborted);
            if (profile != null)
            {
                var changed = profile.RestoreOnConnect(DateTime.UtcNow);
                await context.SaveChangesAsync(Context.ConnectionAborted);
                if (changed)
                {
                    await Clients.Group(SupportHubGroups.StaffAll).SendAsync("AgentPresenceUpdated", new
                    {
                        agentUserId = userId,
                        status = profile.PresenceStatus.ToString(),
                        updatedAtUtc = DateTime.UtcNow
                    });
                }
            }
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!string.IsNullOrWhiteSpace(userId))
        {
            var remaining = tracker.RemoveConnection(userId, Context.ConnectionId);
            if (remaining == 0)
            {
                var profile = await context.SupportAgentProfiles.FirstOrDefaultAsync(p => p.UserId == userId);
                if (profile != null)
                {
                    profile.MarkDisconnected(DateTime.UtcNow);
                    await context.SaveChangesAsync();
                }
            }
        }
        await base.OnDisconnectedAsync(exception);
    }

    public async Task SubscribeTicket(Guid ticketId)
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId) || !await IsActiveUserSessionAsync(userId, Context.ConnectionAborted))
        {
            Context.Abort();
            throw new HubException("Unauthorized");
        }

        var ticket = await context.SupportTickets
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == ticketId, Context.ConnectionAborted)
            ?? throw new HubException("Ticket not found.");

        var isAdmin = await permissionService.IsPlatformAdminAsync(userId, Context.ConnectionAborted);
        var perms = isAdmin
            ? Taboor_Application.Common.Security.PermissionRegistry.Default.AllKeys
            : await permissionService.GetEffectivePermissionsAsync(userId, Context.ConnectionAborted);

        var isTenantMember = ticket.TenantId.HasValue && await context.TenantMembers
            .AsNoTracking()
            .AnyAsync(m => m.TenantId == ticket.TenantId.Value && m.UserId == userId && m.IsActive, Context.ConnectionAborted);

        if (!SupportAuthorizationHelper.CanViewTicket(ticket, userId, isAdmin, perms, isTenantMember))
        {
            throw new HubException("Forbidden.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, SupportHubGroups.TicketPublic(ticketId));
        if (SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, SupportHubGroups.TicketStaff(ticketId));
        }

        tracker.SetActiveTicket(Context.ConnectionId, ticketId);
    }

    public async Task UnsubscribeTicket(Guid ticketId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, SupportHubGroups.TicketPublic(ticketId));
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, SupportHubGroups.TicketStaff(ticketId));
        tracker.ClearActiveTicket(Context.ConnectionId, ticketId);
    }

    public async Task SendTyping(Guid ticketId, bool isInternalNote, bool isTyping)
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId) || !await IsActiveUserSessionAsync(userId, Context.ConnectionAborted)) return;

        var ticket = await context.SupportTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == ticketId, Context.ConnectionAborted);
        if (ticket == null) return;

        var isAdmin = await permissionService.IsPlatformAdminAsync(userId, Context.ConnectionAborted);
        var perms = isAdmin
            ? Taboor_Application.Common.Security.PermissionRegistry.Default.AllKeys
            : await permissionService.GetEffectivePermissionsAsync(userId, Context.ConnectionAborted);

        var isStaff = SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms);
        if (isInternalNote && !isStaff) return;

        var isTenantMember = ticket.TenantId.HasValue && await context.TenantMembers
            .AsNoTracking()
            .AnyAsync(m => m.TenantId == ticket.TenantId.Value && m.UserId == userId && m.IsActive, Context.ConnectionAborted);

        if (!SupportAuthorizationHelper.CanViewTicket(ticket, userId, isAdmin, perms, isTenantMember)) return;

        var senderName = await context.ApplicationUsers.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.FullName ?? u.Email)
            .FirstOrDefaultAsync(Context.ConnectionAborted) ?? userId;

        var targetGroup = isInternalNote ? SupportHubGroups.TicketStaff(ticketId) : SupportHubGroups.TicketPublic(ticketId);
        await Clients.OthersInGroup(targetGroup).SendAsync("TypingIndicator", new
        {
            ticketId,
            userId,
            senderName,
            isInternalNote,
            isTyping,
            occurredAtUtc = DateTime.UtcNow
        });
    }

    private async Task<bool> IsActiveUserSessionAsync(string userId, CancellationToken ct)
    {
        var utcNow = DateTime.UtcNow;
        var user = await context.ApplicationUsers.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.IsDeleted, u.IsBlocked, u.BlockedUntil, u.SessionsRevokedAt })
            .FirstOrDefaultAsync(ct);

        if (user == null || user.IsDeleted) return false;
        if (user.IsBlocked && (!user.BlockedUntil.HasValue || user.BlockedUntil.Value > utcNow)) return false;

        var iatClaim = Context.User?.FindFirstValue("iat");
        if (user.SessionsRevokedAt.HasValue && long.TryParse(iatClaim, out var iatSeconds))
        {
            var issuedAt = DateTimeOffset.FromUnixTimeSeconds(iatSeconds).UtcDateTime;
            if (issuedAt < user.SessionsRevokedAt.Value) return false;
        }

        return true;
    }
}

public static class SupportHubGroups
{
    public const string StaffAll = "support:staff:all";
    public static string User(string userId) => $"user:{userId}";
    public static string TicketPublic(Guid ticketId) => $"support:ticket:{ticketId}:public";
    public static string TicketStaff(Guid ticketId) => $"support:ticket:{ticketId}:staff";
}

public sealed class SupportConnectionTracker
{
    private readonly ConcurrentDictionary<string, HashSet<string>> _userConnections = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (string UserId, Guid? ActiveTicketId)> _connections = new(StringComparer.Ordinal);

    public void AddConnection(string userId, string connectionId)
    {
        _connections[connectionId] = (userId, null);
        _userConnections.AddOrUpdate(
            userId,
            _ => [connectionId],
            (_, set) => { lock (set) { set.Add(connectionId); } return set; });
    }

    public int RemoveConnection(string userId, string connectionId)
    {
        _connections.TryRemove(connectionId, out _);
        if (_userConnections.TryGetValue(userId, out var set))
        {
            lock (set)
            {
                set.Remove(connectionId);
                return set.Count;
            }
        }
        return 0;
    }

    public int GetActiveConnectionCount(string userId)
    {
        if (_userConnections.TryGetValue(userId, out var set))
        {
            lock (set) { return set.Count; }
        }
        return 0;
    }

    public void SetActiveTicket(string connectionId, Guid ticketId)
    {
        _connections.AddOrUpdate(
            connectionId,
            _ => (string.Empty, ticketId),
            (_, existing) => (existing.UserId, ticketId));
    }

    public void ClearActiveTicket(string connectionId, Guid ticketId)
    {
        if (_connections.TryGetValue(connectionId, out var existing) && existing.ActiveTicketId == ticketId)
        {
            _connections[connectionId] = (existing.UserId, null);
        }
    }

    public bool IsUserActivelyViewingTicket(string userId, Guid ticketId)
    {
        if (!_userConnections.TryGetValue(userId, out var set)) return false;
        lock (set)
        {
            foreach (var connId in set)
            {
                if (_connections.TryGetValue(connId, out var info) && info.ActiveTicketId == ticketId)
                {
                    return true;
                }
            }
        }
        return false;
    }
}
