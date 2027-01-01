using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Support.Common;
using Taboor_Application.Features.Support.DTOs;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Support.Queries;

public sealed record GetSupportTicketsQuery(
    string? QuickView = "All",
    string? Search = null,
    TicketStatus? Status = null,
    TicketPriority? Priority = null,
    Guid? CategoryId = null,
    TicketSource? Source = null,
    string? AssignedAgentId = null,
    Guid? AssignedTeamId = null,
    bool? SlaBreached = null,
    bool? UnreadOnly = null,
    bool IncludeArchived = false,
    bool ArchivedOnly = false,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    int? CsatRating = null,
    string? SortBy = "lastActivityAt",
    bool SortDescending = true,
    int PageNumber = 1,
    int PageSize = 20
) : IRequest<(SupportSummaryDto Summary, PagedResult<SupportTicketListItemDto> Tickets)>;

public sealed class GetSupportTicketsQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<GetSupportTicketsQuery, (SupportSummaryDto Summary, PagedResult<SupportTicketListItemDto> Tickets)>
{
    public async Task<(SupportSummaryDto Summary, PagedResult<SupportTicketListItemDto> Tickets)> Handle(GetSupportTicketsQuery request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        var userId = currentUserService.UserId!;
        var isStaff = SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms);
        if (!isStaff)
        {
            throw AppException.Forbidden("Support staff permission is required.");
        }

        var baseQuery = context.SupportTickets.AsNoTracking();
        if (!isAdmin && !perms.Contains(Permissions.Support.ViewAll))
        {
            var canAssigned = perms.Contains(Permissions.Support.ViewAssigned);
            var canUnassigned = perms.Contains(Permissions.Support.ViewUnassigned);
            baseQuery = baseQuery.Where(t =>
                (canAssigned && t.AssignedAgentId == userId) ||
                (canUnassigned && t.AssignedAgentId == null));
        }

        // Summary counts (non-archived active scope)
        var nonArchived = baseQuery.Where(t => !t.IsArchived);
        var totalTickets = await nonArchived.CountAsync(ct);
        var openTickets = await nonArchived.CountAsync(t => t.Status != TicketStatus.Closed && t.Status != TicketStatus.Resolved, ct);
        var unassignedTickets = await nonArchived.CountAsync(t => t.AssignedAgentId == null && t.Status != TicketStatus.Closed, ct);
        var slaBreachedTickets = await nonArchived.CountAsync(t => (t.FirstResponseBreached || t.ResolutionBreached) && t.Status != TicketStatus.Closed, ct);
        var resolvedTickets = await nonArchived.CountAsync(t => t.Status == TicketStatus.Resolved, ct);
        var myTickets = await nonArchived.CountAsync(t => t.AssignedAgentId == userId && t.Status != TicketStatus.Closed, ct);

        // Compute unread tickets count efficiently
        var readStates = await context.SupportTicketReadStates
            .AsNoTracking()
            .Where(r => r.UserId == userId)
            .ToDictionaryAsync(r => r.TicketId, r => r.LastReadAtUtc, ct);

        var unreadTicketsCount = await nonArchived
            .CountAsync(t =>
                !context.SupportTicketMessages.Any(m => m.TicketId == t.Id) ? false :
                context.SupportTicketMessages.Any(m =>
                    m.TicketId == t.Id &&
                    m.SenderUserId != userId &&
                    (!context.SupportTicketReadStates.Any(r => r.TicketId == t.Id && r.UserId == userId) ||
                     m.CreatedAtUtc > context.SupportTicketReadStates
                         .Where(r => r.TicketId == t.Id && r.UserId == userId)
                         .Select(r => r.LastReadAtUtc)
                         .FirstOrDefault())), ct);

        var summary = new SupportSummaryDto(totalTickets, openTickets, unassignedTickets, slaBreachedTickets, resolvedTickets, myTickets, unreadTicketsCount);

        // Apply filters
        var query = baseQuery;
        if (request.ArchivedOnly || string.Equals(request.QuickView, "Archived", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(t => t.IsArchived);
        }
        else if (!request.IncludeArchived)
        {
            query = query.Where(t => !t.IsArchived);
        }

        switch (request.QuickView?.ToLowerInvariant())
        {
            case "my":
                query = query.Where(t => t.AssignedAgentId == userId && t.Status != TicketStatus.Closed);
                break;
            case "unassigned":
                query = query.Where(t => t.AssignedAgentId == null && t.Status != TicketStatus.Closed);
                break;
            case "slabreached":
                query = query.Where(t => (t.FirstResponseBreached || t.ResolutionBreached) && t.Status != TicketStatus.Closed);
                break;
            case "resolved":
                query = query.Where(t => t.Status == TicketStatus.Resolved);
                break;
            case "unread":
                query = query.Where(t => context.SupportTicketMessages.Any(m =>
                    m.TicketId == t.Id &&
                    m.SenderUserId != userId &&
                    (!context.SupportTicketReadStates.Any(r => r.TicketId == t.Id && r.UserId == userId) ||
                     m.CreatedAtUtc > context.SupportTicketReadStates
                         .Where(r => r.TicketId == t.Id && r.UserId == userId)
                         .Select(r => r.LastReadAtUtc)
                         .FirstOrDefault())));
                break;
        }

        if (request.Status.HasValue) query = query.Where(t => t.Status == request.Status.Value);
        if (request.Priority.HasValue) query = query.Where(t => t.Priority == request.Priority.Value);
        if (request.CategoryId.HasValue) query = query.Where(t => t.CategoryId == request.CategoryId.Value);
        if (request.Source.HasValue) query = query.Where(t => t.Source == request.Source.Value);
        if (!string.IsNullOrWhiteSpace(request.AssignedAgentId)) query = query.Where(t => t.AssignedAgentId == request.AssignedAgentId);
        if (request.AssignedTeamId.HasValue) query = query.Where(t => t.AssignedTeamId == request.AssignedTeamId.Value);
        if (request.SlaBreached == true) query = query.Where(t => t.FirstResponseBreached || t.ResolutionBreached);
        if (request.UnreadOnly == true)
        {
            query = query.Where(t => context.SupportTicketMessages.Any(m =>
                m.TicketId == t.Id &&
                m.SenderUserId != userId &&
                (!context.SupportTicketReadStates.Any(r => r.TicketId == t.Id && r.UserId == userId) ||
                 m.CreatedAtUtc > context.SupportTicketReadStates
                     .Where(r => r.TicketId == t.Id && r.UserId == userId)
                     .Select(r => r.LastReadAtUtc)
                     .FirstOrDefault())));
        }
        if (request.StartDate.HasValue)
        {
            var startUtc = request.StartDate.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(t => t.CreatedAtUtc >= startUtc);
        }
        if (request.EndDate.HasValue)
        {
            var endUtc = request.EndDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(t => t.CreatedAtUtc < endUtc);
        }
        if (request.CsatRating.HasValue)
        {
            query = query.Where(t => context.SupportTicketCsats.Any(c => c.TicketId == t.Id && c.Rating == request.CsatRating.Value));
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(t =>
                t.TicketNumber.ToLower().Contains(term) ||
                t.Subject.ToLower().Contains(term) ||
                context.ApplicationUsers.Any(u => u.Id == t.OwnerUserId &&
                    ((u.FullName != null && u.FullName.ToLower().Contains(term)) ||
                     (u.Email != null && u.Email.ToLower().Contains(term)) ||
                     (u.PhoneNumber != null && u.PhoneNumber.Contains(term)))) ||
                (t.TenantId.HasValue && context.Tenants.Any(tn => tn.Id == t.TenantId.Value && tn.Name.ToLower().Contains(term))) ||
                context.SupportTicketMessages.Any(m => m.TicketId == t.Id && !m.IsRedacted && m.Body.ToLower().Contains(term)));
        }

        var page = Math.Max(1, request.PageNumber);
        var size = Math.Clamp(request.PageSize, 1, 100);
        var total = await query.CountAsync(ct);

        query = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("createdat", false) => query.OrderBy(t => t.CreatedAtUtc),
            ("createdat", true) => query.OrderByDescending(t => t.CreatedAtUtc),
            ("priority", false) => query.OrderBy(t => t.Priority),
            ("priority", true) => query.OrderByDescending(t => t.Priority),
            ("status", false) => query.OrderBy(t => t.Status),
            ("status", true) => query.OrderByDescending(t => t.Status),
            ("ticketnumber", false) => query.OrderBy(t => t.TicketNumber),
            ("ticketnumber", true) => query.OrderByDescending(t => t.TicketNumber),
            (_, false) => query.OrderBy(t => t.LastActivityAtUtc),
            _ => query.OrderByDescending(t => t.LastActivityAtUtc)
        };

        var rows = await query.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var ticketIds = rows.Select(r => r.Id).ToList();

        var catMap = await context.SupportCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);
        var teamMap = await context.SupportTeams.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);
        var userIds = rows.Select(r => r.OwnerUserId)
            .Concat(rows.Where(r => r.AssignedAgentId != null).Select(r => r.AssignedAgentId!))
            .Distinct()
            .ToList();
        var userMap = await context.ApplicationUsers.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Email })
            .ToDictionaryAsync(u => u.Id, ct);

        var tenantIds = rows.Where(r => r.TenantId.HasValue).Select(r => r.TenantId!.Value).Distinct().ToList();
        var tenantMap = await context.Tenants.AsNoTracking()
            .Where(t => tenantIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        var latestMessages = await context.SupportTicketMessages
            .AsNoTracking()
            .Where(m => ticketIds.Contains(m.TicketId))
            .GroupBy(m => m.TicketId)
            .Select(g => g.OrderByDescending(m => m.CreatedAtUtc).FirstOrDefault())
            .ToListAsync(ct);
        var lastMsgMap = latestMessages.Where(m => m != null).ToDictionary(m => m!.TicketId, m => m!);

        var allUnreadCounts = await context.SupportTicketMessages
            .AsNoTracking()
            .Where(m => ticketIds.Contains(m.TicketId) && m.SenderUserId != userId)
            .Select(m => new { m.TicketId, m.CreatedAtUtc })
            .ToListAsync(ct);

        var items = rows.Select(t =>
        {
            catMap.TryGetValue(t.CategoryId, out var cat);
            userMap.TryGetValue(t.OwnerUserId, out var owner);
            string? agentName = null;
            if (t.AssignedAgentId != null && userMap.TryGetValue(t.AssignedAgentId, out var ag))
            {
                agentName = ag.FullName ?? ag.Email;
            }
            SupportTeam? team = null;
            if (t.AssignedTeamId.HasValue) teamMap.TryGetValue(t.AssignedTeamId.Value, out team);

            string? tenantName = null;
            if (t.TenantId.HasValue) tenantMap.TryGetValue(t.TenantId.Value, out tenantName);

            lastMsgMap.TryGetValue(t.Id, out var lastMsg);
            var preview = lastMsg == null ? null : (lastMsg.IsRedacted ? "[REDACTED]" : (lastMsg.Body.Length > 100 ? lastMsg.Body[..100] + "..." : lastMsg.Body));

            readStates.TryGetValue(t.Id, out var lastReadAt);
            var unread = allUnreadCounts.Count(m => m.TicketId == t.Id && (lastReadAt == default || m.CreatedAtUtc > lastReadAt));

            return new SupportTicketListItemDto(
                t.Id, t.TicketNumber, t.Subject, t.Source, t.Priority, t.Status,
                t.CategoryId, cat?.NameEn ?? string.Empty, cat?.NameAr ?? string.Empty,
                t.OwnerUserId, owner?.FullName ?? owner?.Email ?? t.OwnerUserId, owner?.Email ?? string.Empty,
                t.AssignedAgentId, agentName,
                t.AssignedTeamId, team?.NameEn, team?.NameAr,
                t.TenantId, tenantName,
                preview, lastMsg?.MessageType == TicketMessageType.InternalNote,
                unread,
                t.FirstResponseBreached, t.ResolutionBreached,
                t.FirstResponseDueAtUtc, t.ResolutionDueAtUtc,
                t.IsArchived, t.CreatedAtUtc, t.LastActivityAtUtc);
        }).ToList();

        return (summary, new PagedResult<SupportTicketListItemDto>(items, page, size, total));
    }
}

public sealed record GetSupportTicketByIdQuery(Guid TicketId) : IRequest<SupportTicketDetailDto>;

public sealed class GetSupportTicketByIdQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<GetSupportTicketByIdQuery, SupportTicketDetailDto>
{
    public async Task<SupportTicketDetailDto> Handle(GetSupportTicketByIdQuery request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        var userId = currentUserService.UserId!;

        var ticket = await context.SupportTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        var isStaff = SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms);
        var isTenantMember = ticket.TenantId.HasValue && await context.TenantMembers
            .AsNoTracking()
            .AnyAsync(m => m.TenantId == ticket.TenantId.Value && m.UserId == userId && m.IsActive, ct);

        if (!SupportAuthorizationHelper.CanViewTicket(ticket, userId, isAdmin, perms, isTenantMember))
        {
            throw AppException.Forbidden("You do not have access to this support ticket.");
        }

        var cat = await context.SupportCategories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == ticket.CategoryId, ct);
        var team = ticket.AssignedTeamId.HasValue
            ? await context.SupportTeams.AsNoTracking().FirstOrDefaultAsync(t => t.Id == ticket.AssignedTeamId.Value, ct)
            : null;

        var uIds = new[] { ticket.OwnerUserId, ticket.CreatedByUserId, ticket.AssignedAgentId }
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct()
            .ToList();
        var users = await context.ApplicationUsers.AsNoTracking()
            .Where(u => uIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Email, u.PhoneNumber })
            .ToDictionaryAsync(u => u.Id, ct);

        users.TryGetValue(ticket.OwnerUserId, out var owner);
        users.TryGetValue(ticket.CreatedByUserId, out var creator);
        var agent = ticket.AssignedAgentId != null && users.TryGetValue(ticket.AssignedAgentId, out var a) ? a : null;

        var tenantName = ticket.TenantId.HasValue
            ? await context.Tenants.AsNoTracking().Where(t => t.Id == ticket.TenantId.Value).Select(t => t.Name).FirstOrDefaultAsync(ct)
            : null;
        var branchName = ticket.BranchId.HasValue
            ? await context.Branches.AsNoTracking().Where(b => b.Id == ticket.BranchId.Value).Select(b => b.Name).FirstOrDefaultAsync(ct)
            : null;

        // Linked entities (navigation links only if staff has permission)
        var links = isStaff
            ? (await context.SupportTicketLinks.AsNoTracking().Where(l => l.TicketId == ticket.Id).ToListAsync(ct))
                .Select(l =>
                {
                    var (canNav, route) = l.EntityType switch
                    {
                        TicketLinkEntityType.User => (isAdmin || perms.Contains(Permissions.Users.View), $"/users?search={Uri.EscapeDataString(l.EntityId)}"),
                        TicketLinkEntityType.Tenant => (isAdmin || perms.Contains(Permissions.Tenants.View), $"/tenants?search={Uri.EscapeDataString(l.EntityId)}"),
                        TicketLinkEntityType.Subscription => (isAdmin || perms.Contains(Permissions.Subscriptions.View), $"/subscriptions?search={Uri.EscapeDataString(l.EntityId)}"),
                        TicketLinkEntityType.Plan => (isAdmin || perms.Contains(Permissions.Plans.View), "/plans"),
                        _ => (false, (string?)null)
                    };
                    return new SupportTicketLinkDto(l.Id, l.EntityType, l.EntityId, l.DisplayLabel, canNav, canNav ? route : null);
                }).ToList()
            : [];

        // Related tickets (staff only sees all; customers never see other users' tickets!)
        List<SupportRelatedTicketDto> relatedDtos = [];
        if (isStaff)
        {
            var rels = await context.SupportRelatedTickets.AsNoTracking().Where(r => r.TicketId == ticket.Id).ToListAsync(ct);
            var relIds = rels.Select(r => r.RelatedTicketId).ToList();
            var relTickets = await context.SupportTickets.AsNoTracking()
                .Where(t => relIds.Contains(t.Id))
                .ToDictionaryAsync(t => t.Id, ct);
            relatedDtos = rels.Where(r => relTickets.ContainsKey(r.RelatedTicketId))
                .Select(r =>
                {
                    var rt = relTickets[r.RelatedTicketId];
                    return new SupportRelatedTicketDto(r.Id, rt.Id, rt.TicketNumber, rt.Subject, rt.Status, r.RelationType);
                }).ToList();
        }

        // Temporary access requests (staff or tenant owner)
        var tempReqs = (isStaff || isTenantMember)
            ? await context.SupportTemporaryAccessRequests.AsNoTracking()
                .Where(r => r.TicketId == ticket.Id)
                .OrderByDescending(r => r.RequestedAtUtc)
                .ToListAsync(ct)
            : [];
        var reqAgentIds = tempReqs.Select(r => r.RequestingAgentId).Distinct().ToList();
        var reqAgentMap = reqAgentIds.Count > 0
            ? await context.ApplicationUsers.AsNoTracking()
                .Where(u => reqAgentIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName ?? u.Email ?? u.Id, ct)
            : [];
        var tempDtos = tempReqs.Select(r => new SupportTempAccessDto(
            r.Id, r.TicketId, r.RequestingAgentId, reqAgentMap.GetValueOrDefault(r.RequestingAgentId, r.RequestingAgentId),
            r.TenantId, tenantName, r.RequestedScopes, r.Reason, r.DurationMinutes,
            r.Status, r.RequestedAtUtc, r.ReviewedAtUtc, r.ExpiresAtUtc, r.RevokedAtUtc, r.ReviewNote)).ToList();

        var csat = await context.SupportTicketCsats.AsNoTracking()
            .Where(c => c.TicketId == ticket.Id)
            .Select(c => new SupportCsatDto(c.Id, c.Rating, c.Comment, c.SubmittedAtUtc))
            .FirstOrDefaultAsync(ct);

        // Timeline projection from AuditLogs (internal events hidden from customers!)
        var ticketIdStr = ticket.Id.ToString();
        var auditRows = await context.AuditLogs.AsNoTracking()
            .Where(a => a.EntityType == "SupportTicket" && a.EntityId == ticketIdStr)
            .OrderByDescending(a => a.CreatedAt)
            .Take(50)
            .ToListAsync(ct);

        var timeline = auditRows
            .Where(a => isStaff || !IsInternalTimelineEvent(a.EventKey))
            .Select(a => new SupportTimelineItemDto(
                a.Id,
                a.EventKey ?? a.Action,
                a.Action,
                a.ActorNameSnapshot ?? a.ActorEmailSnapshot ?? "System",
                a.CreatedAt,
                IsInternalTimelineEvent(a.EventKey)))
            .ToList();

        return new SupportTicketDetailDto(
            ticket.Id, ticket.TicketNumber, ticket.Subject, ticket.Description,
            ticket.Source, ticket.Priority, ticket.Status,
            ticket.CategoryId, cat?.NameEn ?? string.Empty, cat?.NameAr ?? string.Empty,
            ticket.OwnerUserId, owner?.FullName ?? owner?.Email ?? ticket.OwnerUserId, owner?.Email ?? string.Empty, owner?.PhoneNumber,
            ticket.CreatedByUserId, creator?.FullName ?? creator?.Email ?? ticket.CreatedByUserId,
            ticket.AssignedAgentId, agent?.FullName ?? agent?.Email,
            ticket.AssignedTeamId, team?.NameEn, team?.NameAr,
            ticket.TenantId, tenantName, ticket.BranchId, branchName,
            ticket.MergedIntoTicketId, ticket.IsArchived,
            ticket.CreatedAtUtc, ticket.LastActivityAtUtc, ticket.FirstResponseAtUtc,
            ticket.ResolvedAtUtc, ticket.ClosedAtUtc, ticket.AutoCloseAtUtc,
            ticket.ReopenedAtUtc, ticket.ReopenCount,
            ticket.FirstResponseDueAtUtc, ticket.ResolutionDueAtUtc, ticket.ResolutionPausedAtUtc,
            ticket.FirstResponseBreached, ticket.ResolutionBreached, ticket.ConcurrencyStamp,
            links, relatedDtos, tempDtos, csat, timeline);
    }

    private static bool IsInternalTimelineEvent(string? eventKey) =>
        eventKey is "support.ticket_assigned" or "support.ticket_unassigned" or "support.ticket_transferred"
            or "support.ticket_escalated" or "support.ticket_sla_breached" or "support.ticket_content_redacted"
            or "support.temp_access_requested" or "support.temp_access_decided" or "support.temp_access_revoked" or "support.temp_access_used";
}

public sealed record GetTicketMessagesQuery(Guid TicketId, DateTime? BeforeUtc = null, int Limit = 50) : IRequest<(IReadOnlyList<SupportMessageDto> Messages, bool HasMore)>;

public sealed class GetTicketMessagesQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<GetTicketMessagesQuery, (IReadOnlyList<SupportMessageDto> Messages, bool HasMore)>
{
    public async Task<(IReadOnlyList<SupportMessageDto> Messages, bool HasMore)> Handle(GetTicketMessagesQuery request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        var userId = currentUserService.UserId!;

        var ticket = await context.SupportTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        var isStaff = SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms);
        var isTenantMember = ticket.TenantId.HasValue && await context.TenantMembers
            .AsNoTracking()
            .AnyAsync(m => m.TenantId == ticket.TenantId.Value && m.UserId == userId && m.IsActive, ct);

        if (!SupportAuthorizationHelper.CanViewTicket(ticket, userId, isAdmin, perms, isTenantMember))
        {
            throw AppException.Forbidden("You do not have access to this support ticket.");
        }

        var query = context.SupportTicketMessages
            .AsNoTracking()
            .Include(m => m.Attachments)
            .Where(m => m.TicketId == ticket.Id);

        // Strict InternalNote isolation: non-staff NEVER receive internal notes!
        if (!isStaff)
        {
            query = query.Where(m => m.MessageType == TicketMessageType.PublicReply);
        }

        if (request.BeforeUtc.HasValue)
        {
            query = query.Where(m => m.CreatedAtUtc < request.BeforeUtc.Value);
        }

        var take = Math.Clamp(request.Limit, 1, 100);
        var rows = await query
            .OrderByDescending(m => m.CreatedAtUtc)
            .Take(take + 1)
            .ToListAsync(ct);

        var hasMore = rows.Count > take;
        if (hasMore) rows = rows.Take(take).ToList();
        rows.Reverse(); // chronological ascending

        var senderIds = rows.Select(r => r.SenderUserId).Distinct().ToList();
        var senderMap = await context.ApplicationUsers.AsNoTracking()
            .Where(u => senderIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Email })
            .ToDictionaryAsync(u => u.Id, ct);

        var dtos = rows.Select(m =>
        {
            senderMap.TryGetValue(m.SenderUserId, out var sender);
            return new SupportMessageDto(
                m.Id, m.TicketId, m.SenderUserId,
                sender?.FullName ?? sender?.Email ?? m.SenderUserId,
                isStaff ? sender?.Email : null,
                m.SenderUserId != ticket.OwnerUserId,
                m.MessageType, m.Body, m.ReplyToMessageId, m.IsRedacted, m.CreatedAtUtc,
                m.Attachments
                    .Where(a => isStaff || !a.IsInternalOnly)
                    .Select(a => new SupportAttachmentDto(
                        a.Id, a.OriginalFileName, a.ContentType, a.AttachmentType, a.SizeBytes, a.IsRedacted, a.IsExpired, a.CreatedAtUtc))
                    .ToList());
        }).ToList();

        return (dtos, hasMore);
    }
}

public sealed record SyncTicketUpdatesQuery(Guid TicketId, DateTime SinceUtc) : IRequest<IReadOnlyList<SupportMessageDto>>;

public sealed class SyncTicketUpdatesQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<SyncTicketUpdatesQuery, IReadOnlyList<SupportMessageDto>>
{
    public async Task<IReadOnlyList<SupportMessageDto>> Handle(SyncTicketUpdatesQuery request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        var userId = currentUserService.UserId!;

        var ticket = await context.SupportTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        var isStaff = SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms);
        var isTenantMember = ticket.TenantId.HasValue && await context.TenantMembers
            .AsNoTracking()
            .AnyAsync(m => m.TenantId == ticket.TenantId.Value && m.UserId == userId && m.IsActive, ct);

        if (!SupportAuthorizationHelper.CanViewTicket(ticket, userId, isAdmin, perms, isTenantMember))
        {
            throw AppException.Forbidden("You do not have access to this support ticket.");
        }

        var query = context.SupportTicketMessages
            .AsNoTracking()
            .Include(m => m.Attachments)
            .Where(m => m.TicketId == ticket.Id && m.CreatedAtUtc > request.SinceUtc);

        if (!isStaff)
        {
            query = query.Where(m => m.MessageType == TicketMessageType.PublicReply);
        }

        var rows = await query.OrderBy(m => m.CreatedAtUtc).Take(200).ToListAsync(ct);
        var senderIds = rows.Select(r => r.SenderUserId).Distinct().ToList();
        var senderMap = await context.ApplicationUsers.AsNoTracking()
            .Where(u => senderIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Email })
            .ToDictionaryAsync(u => u.Id, ct);

        return rows.Select(m =>
        {
            senderMap.TryGetValue(m.SenderUserId, out var sender);
            return new SupportMessageDto(
                m.Id, m.TicketId, m.SenderUserId,
                sender?.FullName ?? sender?.Email ?? m.SenderUserId,
                isStaff ? sender?.Email : null,
                m.SenderUserId != ticket.OwnerUserId,
                m.MessageType, m.Body, m.ReplyToMessageId, m.IsRedacted, m.CreatedAtUtc,
                m.Attachments.Where(a => isStaff || !a.IsInternalOnly).Select(a => new SupportAttachmentDto(
                    a.Id, a.OriginalFileName, a.ContentType, a.AttachmentType, a.SizeBytes, a.IsRedacted, a.IsExpired, a.CreatedAtUtc)).ToList());
        }).ToList();
    }
}

public sealed record GetDuplicateTicketSuggestionsQuery(string Subject, string? OwnerUserId = null) : IRequest<IReadOnlyList<SupportTicketListItemDto>>;

public sealed class GetDuplicateTicketSuggestionsQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<GetDuplicateTicketSuggestionsQuery, IReadOnlyList<SupportTicketListItemDto>>
{
    public async Task<IReadOnlyList<SupportTicketListItemDto>> Handle(GetDuplicateTicketSuggestionsQuery request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        var userId = currentUserService.UserId!;
        var targetOwner = !string.IsNullOrWhiteSpace(request.OwnerUserId) && SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms)
            ? request.OwnerUserId
            : userId;

        if (string.IsNullOrWhiteSpace(request.Subject) || request.Subject.Trim().Length < 3)
        {
            return [];
        }

        var term = request.Subject.Trim().ToLower();
        var matches = await context.SupportTickets
            .AsNoTracking()
            .Where(t => t.OwnerUserId == targetOwner &&
                        t.Status != TicketStatus.Closed &&
                        !t.IsArchived &&
                        t.Subject.ToLower().Contains(term))
            .OrderByDescending(t => t.LastActivityAtUtc)
            .Take(5)
            .ToListAsync(ct);

        return matches.Select(t => new SupportTicketListItemDto(
            t.Id, t.TicketNumber, t.Subject, t.Source, t.Priority, t.Status,
            t.CategoryId, string.Empty, string.Empty,
            t.OwnerUserId, string.Empty, string.Empty,
            t.AssignedAgentId, null, t.AssignedTeamId, null, null,
            t.TenantId, null, null, false, 0,
            t.FirstResponseBreached, t.ResolutionBreached,
            t.FirstResponseDueAtUtc, t.ResolutionDueAtUtc,
            t.IsArchived, t.CreatedAtUtc, t.LastActivityAtUtc)).ToList();
    }
}

public sealed record GetSupportCategoriesQuery(TicketSource? Source = null, bool IncludeInactive = false) : IRequest<IReadOnlyList<SupportCategoryDto>>;

public sealed class GetSupportCategoriesQueryHandler(IApplicationDbContext context) : IRequestHandler<GetSupportCategoriesQuery, IReadOnlyList<SupportCategoryDto>>
{
    public async Task<IReadOnlyList<SupportCategoryDto>> Handle(GetSupportCategoriesQuery request, CancellationToken ct)
    {
        var query = context.SupportCategories.AsNoTracking();
        if (!request.IncludeInactive) query = query.Where(c => c.IsActive);
        if (request.Source == TicketSource.MobileApp) query = query.Where(c => c.AllowMobileApp);
        else if (request.Source == TicketSource.BusinessDashboard) query = query.Where(c => c.AllowBusinessDashboard);
        else if (request.Source == TicketSource.PlatformAdmin) query = query.Where(c => c.AllowPlatformAdmin);

        return await query
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.NameEn)
            .Select(c => new SupportCategoryDto(
                c.Id, c.Code, c.NameEn, c.NameAr, c.DescriptionEn, c.DescriptionAr,
                c.DisplayOrder, c.IsActive, c.AllowMobileApp, c.AllowBusinessDashboard, c.AllowPlatformAdmin))
            .ToListAsync(ct);
    }
}

public sealed record GetSupportTeamsQuery(bool IncludeInactive = false) : IRequest<IReadOnlyList<SupportTeamDto>>;

public sealed class GetSupportTeamsQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<GetSupportTeamsQuery, IReadOnlyList<SupportTeamDto>>
{
    public async Task<IReadOnlyList<SupportTeamDto>> Handle(GetSupportTeamsQuery request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(context, currentUserService, permissionService, ct);
        if (!SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms))
            throw AppException.Forbidden("You do not have permission to access platform support resources.");

        var query = context.SupportTeams.AsNoTracking()
            .Include(t => t.Members)
            .Include(t => t.Categories)
            .AsQueryable();
        if (!request.IncludeInactive) query = query.Where(t => t.IsActive);

        var teams = await query.OrderBy(t => t.NameEn).ToListAsync(ct);
        var memberIds = teams.SelectMany(t => t.Members).Select(m => m.AgentUserId).Distinct().ToList();
        var userMap = await context.ApplicationUsers.AsNoTracking()
            .Where(u => memberIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Email })
            .ToDictionaryAsync(u => u.Id, ct);

        var activeCounts = await context.SupportTickets.AsNoTracking()
            .Where(t => t.AssignedTeamId != null && !t.IsArchived && !t.MergedIntoTicketId.HasValue
                && t.Status != TicketStatus.Closed && t.Status != TicketStatus.Resolved)
            .GroupBy(t => t.AssignedTeamId!.Value)
            .Select(g => new { TeamId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TeamId, x => x.Count, ct);

        return teams.Select(t => new SupportTeamDto(
            t.Id, t.Code, t.NameEn, t.NameAr, t.DescriptionEn, t.DescriptionAr,
            t.IsActive, t.WorkingHoursJson, t.EscalationTargetTeamId,
            t.Members.Select(m =>
            {
                userMap.TryGetValue(m.AgentUserId, out var u);
                return new SupportTeamMemberDto(m.AgentUserId, u?.FullName ?? u?.Email ?? m.AgentUserId, u?.Email ?? string.Empty, m.IsTeamLead);
            }).ToList(),
            t.Categories.Select(c => c.CategoryId).ToList(),
            activeCounts.GetValueOrDefault(t.Id, 0))).ToList();
    }
}

public sealed record GetSupportAgentsQuery : IRequest<IReadOnlyList<SupportAgentDto>>;

public sealed class GetSupportAgentsQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<GetSupportAgentsQuery, IReadOnlyList<SupportAgentDto>>
{
    public async Task<IReadOnlyList<SupportAgentDto>> Handle(GetSupportAgentsQuery request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(context, currentUserService, permissionService, ct);
        if (!SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms))
            throw AppException.Forbidden("You do not have permission to access platform support resources.");

        var profiles = await context.SupportAgentProfiles.AsNoTracking().Include(p => p.Specializations).ToListAsync(ct);
        var profileMap = profiles.ToDictionary(p => p.UserId);

        // Eligible platform users (those in any role with support permissions or existing agent profiles)
        var supportRoleIds = await context.RoleClaims.AsNoTracking()
            .Where(rc => rc.ClaimType == Permissions.ClaimType && rc.ClaimValue != null && rc.ClaimValue.StartsWith("Platform.Support."))
            .Select(rc => rc.RoleId)
            .Distinct()
            .ToListAsync(ct);

        var adminRoleIds = await context.Roles.AsNoTracking()
            .Where(r => r.Name == "PlatformAdmin" || r.Name == "Admin")
            .Select(r => r.Id)
            .ToListAsync(ct);

        var allRoleIds = supportRoleIds.Concat(adminRoleIds).Distinct().ToList();
        var userIdsFromRoles = await context.UserRoles.AsNoTracking()
            .Where(ur => allRoleIds.Contains(ur.RoleId))
            .Select(ur => ur.UserId)
            .Distinct()
            .ToListAsync(ct);

        var allCandidateIds = userIdsFromRoles.Concat(profiles.Select(p => p.UserId)).Distinct().ToList();
        var users = await context.ApplicationUsers.AsNoTracking()
            .Where(u => allCandidateIds.Contains(u.Id) && !u.IsDeleted)
            .Select(u => new { u.Id, u.FullName, u.Email })
            .ToListAsync(ct);

        var teamMemberships = await context.SupportTeamMembers.AsNoTracking().ToListAsync(ct);
        var activeCounts = await context.SupportTickets.AsNoTracking()
            .Where(t => t.AssignedAgentId != null && t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed)
            .GroupBy(t => t.AssignedAgentId!)
            .Select(g => new { AgentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.AgentId, x => x.Count, ct);

        return users.Select(u =>
        {
            profileMap.TryGetValue(u.Id, out var p);
            return new SupportAgentDto(
                u.Id,
                u.FullName ?? u.Email ?? u.Id,
                u.Email ?? string.Empty,
                p?.IsEligible ?? true,
                p?.MaxActiveTickets ?? 15,
                activeCounts.GetValueOrDefault(u.Id, 0),
                p?.PresenceStatus ?? SupportPresenceStatus.Offline,
                p?.WorkingHoursJson,
                teamMemberships.Where(tm => tm.AgentUserId == u.Id).Select(tm => tm.TeamId).ToList(),
                p?.Specializations.Select(s => s.CategoryId).ToList() ?? []);
        }).OrderBy(a => a.FullName).ToList();
    }
}

public sealed record GetSupportSettingsQuery : IRequest<SupportSettingsDto>;

public sealed class GetSupportSettingsQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<GetSupportSettingsQuery, SupportSettingsDto>
{
    public async Task<SupportSettingsDto> Handle(GetSupportSettingsQuery request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(context, currentUserService, permissionService, ct);
        if (!SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms))
            throw AppException.Forbidden("You do not have permission to access platform support resources.");

        var s = await context.SupportSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? SupportSettings.CreateDefault();
        return new SupportSettingsDto(
            s.AutoCloseResolvedHours, s.ArchiveAfterClosedDays, s.AttachmentRetentionDays,
            s.AutoAssignmentEnabled, s.TimezoneId, s.WorkingHoursJson, s.HolidaysJson,
            s.SlaTargetsJson, s.SlaWarningThresholdPercent, s.AutoEscalationEnabled,
            s.MaxImageMb, s.MaxDocumentMb, s.MaxVideoMb, s.MaxAudioMb, s.MaxAttachmentsPerMessage,
            s.MaxNewTicketsPerDay, s.MaxSimultaneousActiveTickets, s.MaxMessagesPerMinute, s.MaxMessageLength, s.MaxSubjectLength,
            s.CsatEnabled, s.CsatWindowDays, s.MaxTempAccessHours,
            s.InAppNotificationsEnabled, s.EmailNotificationsEnabled, s.SuppressEmailWhenViewing,
            s.ConcurrencyStamp);
    }
}

public sealed record GetMySupportPresenceQuery : IRequest<SupportPresenceStatus>;

public sealed class GetMySupportPresenceQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<GetMySupportPresenceQuery, SupportPresenceStatus>
{
    public async Task<SupportPresenceStatus> Handle(GetMySupportPresenceQuery request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(context, currentUserService, permissionService, ct);
        if (!SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms))
            throw AppException.Forbidden("You do not have permission to access platform support resources.");

        var userId = currentUserService.UserId!;
        var profile = await context.SupportAgentProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);

        if (profile == null)
        {
            return SupportPresenceStatus.Available;
        }

        if (profile.PresenceStatus == SupportPresenceStatus.Offline &&
            profile.PreferredPresenceStatus != SupportPresenceStatus.Offline)
        {
            return profile.PreferredPresenceStatus;
        }

        return profile.PresenceStatus;
    }
}

public sealed record GetCannedResponsesQuery(Guid? CategoryId = null, string? Search = null) : IRequest<IReadOnlyList<SupportCannedResponseDto>>;

public sealed class GetCannedResponsesQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService) : IRequestHandler<GetCannedResponsesQuery, IReadOnlyList<SupportCannedResponseDto>>
{
    public async Task<IReadOnlyList<SupportCannedResponseDto>> Handle(GetCannedResponsesQuery request, CancellationToken ct)
    {
        var userId = currentUserService.UserId ?? throw AppException.Unauthorized("Authentication is required.");
        var query = context.SupportCannedResponses.AsNoTracking()
            .Where(c => c.OwnerUserId == null || c.OwnerUserId == userId);

        if (request.CategoryId.HasValue)
        {
            query = query.Where(c => c.CategoryId == null || c.CategoryId == request.CategoryId.Value);
        }
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(c =>
                c.TitleEn.ToLower().Contains(term) || c.TitleAr.ToLower().Contains(term) ||
                c.BodyEn.ToLower().Contains(term) || c.BodyAr.ToLower().Contains(term));
        }

        return await query.OrderBy(c => c.TitleEn)
            .Select(c => new SupportCannedResponseDto(
                c.Id, c.OwnerUserId, c.OwnerUserId == null, c.CategoryId,
                c.TitleEn, c.TitleAr, c.BodyEn, c.BodyAr, c.IsActive))
            .ToListAsync(ct);
    }
}

public sealed record GetSavedViewsQuery : IRequest<IReadOnlyList<SupportSavedViewDto>>;

public sealed class GetSavedViewsQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService) : IRequestHandler<GetSavedViewsQuery, IReadOnlyList<SupportSavedViewDto>>
{
    public async Task<IReadOnlyList<SupportSavedViewDto>> Handle(GetSavedViewsQuery request, CancellationToken ct)
    {
        var userId = currentUserService.UserId ?? throw AppException.Unauthorized("Authentication is required.");
        return await context.SupportSavedViews.AsNoTracking()
            .Where(v => v.OwnerUserId == userId)
            .OrderBy(v => v.Name)
            .Select(v => new SupportSavedViewDto(v.Id, v.Name, v.FiltersJson, v.PreferredView, v.IsDefault))
            .ToListAsync(ct);
    }
}

public sealed record GetSupportAgentPreferenceQuery : IRequest<SupportAgentPreferenceDto>;

public sealed class GetSupportAgentPreferenceQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService) : IRequestHandler<GetSupportAgentPreferenceQuery, SupportAgentPreferenceDto>
{
    public async Task<SupportAgentPreferenceDto> Handle(GetSupportAgentPreferenceQuery request, CancellationToken ct)
    {
        var userId = currentUserService.UserId ?? throw AppException.Unauthorized("Authentication is required.");
        var pref = await context.SupportAgentPreferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        return pref == null
            ? new SupportAgentPreferenceDto(SupportPreferredView.Inbox, false)
            : new SupportAgentPreferenceDto(pref.PreferredView, pref.DetailsPanelCollapsed);
    }
}

public sealed record GetSupportUsersLookupQuery(string Search) : IRequest<IReadOnlyList<SupportUserLookupDto>>;

public sealed class GetSupportUsersLookupQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<GetSupportUsersLookupQuery, IReadOnlyList<SupportUserLookupDto>>
{
    public async Task<IReadOnlyList<SupportUserLookupDto>> Handle(GetSupportUsersLookupQuery request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        if (!isAdmin &&
            !perms.Contains(Permissions.Support.CreateOnBehalf) &&
            !perms.Contains(Permissions.Support.ManageAgents))
        {
            throw AppException.Forbidden("You do not have permission to search platform users for support.");
        }

        var query = context.ApplicationUsers.AsNoTracking().Where(u => !u.IsDeleted);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(u =>
                (u.FullName != null && u.FullName.ToLower().Contains(term)) ||
                (u.Email != null && u.Email.ToLower().Contains(term)) ||
                (u.PhoneNumber != null && u.PhoneNumber.Contains(term)));
        }

        return await query.OrderBy(u => u.FullName).Take(20)
            .Select(u => new SupportUserLookupDto(u.Id, u.FullName ?? u.Email ?? u.Id, u.Email ?? string.Empty, u.PhoneNumber))
            .ToListAsync(ct);
    }
}

public sealed record GetMyCustomerTicketsQuery(int PageNumber = 1, int PageSize = 20) : IRequest<PagedResult<SupportTicketListItemDto>>;

public sealed class GetMyCustomerTicketsQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService) : IRequestHandler<GetMyCustomerTicketsQuery, PagedResult<SupportTicketListItemDto>>
{
    public async Task<PagedResult<SupportTicketListItemDto>> Handle(GetMyCustomerTicketsQuery request, CancellationToken ct)
    {
        var userId = currentUserService.UserId;
        if (string.IsNullOrWhiteSpace(userId) || !currentUserService.IsAuthenticated)
        {
            throw AppException.Unauthorized("Authentication is required.");
        }

        var page = Math.Max(1, request.PageNumber);
        var size = Math.Clamp(request.PageSize, 1, 50);
        var query = context.SupportTickets.AsNoTracking().Where(t => t.OwnerUserId == userId);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(t => t.LastActivityAtUtc).Skip((page - 1) * size).Take(size).ToListAsync(ct);

        var catMap = await context.SupportCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);
        var items = rows.Select(t =>
        {
            catMap.TryGetValue(t.CategoryId, out var cat);
            return new SupportTicketListItemDto(
                t.Id, t.TicketNumber, t.Subject, t.Source, t.Priority, t.Status,
                t.CategoryId, cat?.NameEn ?? string.Empty, cat?.NameAr ?? string.Empty,
                t.OwnerUserId, string.Empty, string.Empty,
                null, null, null, null, null,
                t.TenantId, null, null, false, 0,
                t.FirstResponseBreached, t.ResolutionBreached,
                t.FirstResponseDueAtUtc, t.ResolutionDueAtUtc,
                t.IsArchived, t.CreatedAtUtc, t.LastActivityAtUtc);
        }).ToList();

        return new PagedResult<SupportTicketListItemDto>(items, page, size, total);
    }
}

public sealed record GetMyBusinessTicketsQuery(Guid TenantId, int PageNumber = 1, int PageSize = 20) : IRequest<PagedResult<SupportTicketListItemDto>>;

public sealed class GetMyBusinessTicketsQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService) : IRequestHandler<GetMyBusinessTicketsQuery, PagedResult<SupportTicketListItemDto>>
{
    public async Task<PagedResult<SupportTicketListItemDto>> Handle(GetMyBusinessTicketsQuery request, CancellationToken ct)
    {
        var userId = currentUserService.UserId;
        if (string.IsNullOrWhiteSpace(userId) || !currentUserService.IsAuthenticated)
        {
            throw AppException.Unauthorized("Authentication is required.");
        }

        var isMember = await context.TenantMembers.AsNoTracking()
            .AnyAsync(m => m.TenantId == request.TenantId && m.UserId == userId && m.IsActive, ct);
        if (!isMember)
        {
            throw AppException.Forbidden("You are not an active member of this tenant.");
        }

        var page = Math.Max(1, request.PageNumber);
        var size = Math.Clamp(request.PageSize, 1, 50);
        var query = context.SupportTickets.AsNoTracking()
            .Where(t => t.TenantId == request.TenantId && t.Source == TicketSource.BusinessDashboard);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(t => t.LastActivityAtUtc).Skip((page - 1) * size).Take(size).ToListAsync(ct);

        var catMap = await context.SupportCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);
        var items = rows.Select(t =>
        {
            catMap.TryGetValue(t.CategoryId, out var cat);
            return new SupportTicketListItemDto(
                t.Id, t.TicketNumber, t.Subject, t.Source, t.Priority, t.Status,
                t.CategoryId, cat?.NameEn ?? string.Empty, cat?.NameAr ?? string.Empty,
                t.OwnerUserId, string.Empty, string.Empty,
                null, null, null, null, null,
                t.TenantId, null, null, false, 0,
                t.FirstResponseBreached, t.ResolutionBreached,
                t.FirstResponseDueAtUtc, t.ResolutionDueAtUtc,
                t.IsArchived, t.CreatedAtUtc, t.LastActivityAtUtc);
        }).ToList();

        return new PagedResult<SupportTicketListItemDto>(items, page, size, total);
    }
}
