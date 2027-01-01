using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Support.Common;
using Taboor_Application.Features.Support.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Support.Commands;

public sealed record TransitionTicketStatusCommand(
    Guid TicketId,
    TicketStatus Status,
    string? Reason = null,
    string? ExpectedConcurrencyStamp = null
) : IRequest<Unit>;

public sealed class TransitionTicketStatusCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService,
    ISupportRealtimePublisher realtimePublisher,
    INotificationService notificationService) : IRequestHandler<TransitionTicketStatusCommand, Unit>
{
    public async Task<Unit> Handle(TransitionTicketStatusCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        var actorId = currentUserService.UserId!;
        var utcNow = DateTime.UtcNow;

        var ticket = await context.SupportTickets.FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        if (!string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) &&
            !string.Equals(ticket.ConcurrencyStamp, request.ExpectedConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict("This ticket was updated by another user. Please refresh and try again.");
        }

        var isStaff = SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms);
        var isOwnerAction = ticket.OwnerUserId == actorId &&
                            ((ticket.Status == TicketStatus.Resolved && request.Status is TicketStatus.Closed or TicketStatus.Reopened) ||
                             (ticket.Status == TicketStatus.Closed && request.Status == TicketStatus.Reopened));

        if (!isOwnerAction)
        {
            SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ChangeStatus);
        }

        var settings = await context.SupportSettings.AsNoTracking().FirstOrDefaultAsync(ct)
            ?? SupportSettings.CreateDefault();

        var previousStatus = ticket.Status;
        DateTime? extendedResolutionDue = null;
        if (request.Status == TicketStatus.Reopened)
        {
            var target = SupportSlaCalculator.GetTargets(ticket.Priority, settings.SlaTargetsJson);
            extendedResolutionDue = SupportSlaCalculator.CalculateDueDateUtc(
                utcNow, target.ResolutionMinutes, settings.TimezoneId, settings.WorkingHoursJson, settings.HolidaysJson);
        }

        try
        {
            ticket.TransitionStatus(request.Status, utcNow, settings.AutoCloseResolvedHours, request.Reason, extendedResolutionDue);
        }
        catch (InvalidOperationException ex)
        {
            throw AppException.Validation(ex.Message);
        }

        var eventKey = request.Status switch
        {
            TicketStatus.Resolved => HistoryEventKeys.SupportTicketResolved,
            TicketStatus.Closed => HistoryEventKeys.SupportTicketClosed,
            TicketStatus.Reopened => HistoryEventKeys.SupportTicketReopened,
            _ => HistoryEventKeys.SupportTicketStatusChanged
        };

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: $"Support.StatusChanged.{request.Status}",
            EntityType: "SupportTicket",
            EntityId: ticket.Id.ToString(),
            TargetUserId: ticket.OwnerUserId,
            EventKey: eventKey,
            ActionKey: HistoryActionKeys.Update,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: ticket.TicketNumber,
            Reason: request.Reason,
            PreviousValues: new Dictionary<string, object?> { ["status"] = previousStatus.ToString() },
            NewValues: new Dictionary<string, object?> { ["status"] = request.Status.ToString() }), saveChanges: false, ct);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict("This ticket was updated concurrently. Please refresh and try again.");
        }

        await realtimePublisher.PublishTicketUpdatedAsync(ticket, "StatusChanged", new
        {
            ticket.Id,
            Status = ticket.Status.ToString(),
            PreviousStatus = previousStatus.ToString(),
            ticket.ConcurrencyStamp
        }, ct);

        if (ticket.OwnerUserId != actorId && request.Status is TicketStatus.Resolved or TicketStatus.Closed)
        {
            await notificationService.NotifyAsync(new NotificationDispatchRequest(
                RecipientUserId: ticket.OwnerUserId,
                EventType: request.Status == TicketStatus.Resolved ? "support.ticket_resolved" : "support.ticket_closed",
                TitleEn: $"Ticket {ticket.TicketNumber} {request.Status}",
                TitleAr: request.Status == TicketStatus.Resolved ? $"تم حل التذكرة {ticket.TicketNumber}" : $"تم إغلاق التذكرة {ticket.TicketNumber}",
                BodyEn: ticket.Subject,
                BodyAr: ticket.Subject,
                ModuleKey: "support",
                DeepLink: $"/support-tickets?ticketId={ticket.Id}",
                EntityType: "SupportTicket",
                EntityId: ticket.Id.ToString(),
                SendEmail: true), ct);
        }

        return Unit.Value;
    }
}

public sealed record ChangeTicketPriorityCommand(Guid TicketId, TicketPriority Priority) : IRequest<Unit>;

public sealed class ChangeTicketPriorityCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService,
    ISupportRealtimePublisher realtimePublisher) : IRequestHandler<ChangeTicketPriorityCommand, Unit>
{
    public async Task<Unit> Handle(ChangeTicketPriorityCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ChangePriority);

        var ticket = await context.SupportTickets.FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        if (ticket.Priority == request.Priority) return Unit.Value;

        var utcNow = DateTime.UtcNow;
        var prev = ticket.Priority;
        var settings = await context.SupportSettings.AsNoTracking().FirstOrDefaultAsync(ct)
            ?? SupportSettings.CreateDefault();
        var targets = SupportSlaCalculator.GetTargets(request.Priority, settings.SlaTargetsJson);

        // Recalculate remaining SLA from creation time without resetting elapsed time
        var newFirstDue = SupportSlaCalculator.CalculateDueDateUtc(
            ticket.CreatedAtUtc, targets.FirstResponseMinutes, settings.TimezoneId, settings.WorkingHoursJson, settings.HolidaysJson);
        var newResDue = SupportSlaCalculator.CalculateDueDateUtc(
            ticket.CreatedAtUtc, targets.ResolutionMinutes, settings.TimezoneId, settings.WorkingHoursJson, settings.HolidaysJson);

        ticket.ChangePriority(request.Priority, utcNow, newFirstDue, newResDue);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.PriorityChanged",
            EntityType: "SupportTicket",
            EntityId: ticket.Id.ToString(),
            TargetUserId: ticket.OwnerUserId,
            EventKey: HistoryEventKeys.SupportTicketPriorityChanged,
            ActionKey: HistoryActionKeys.Update,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: ticket.TicketNumber,
            PreviousValues: new Dictionary<string, object?> { ["priority"] = prev.ToString() },
            NewValues: new Dictionary<string, object?> { ["priority"] = request.Priority.ToString() }), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);
        await realtimePublisher.PublishTicketUpdatedAsync(ticket, "PriorityChanged", ct: ct);
        return Unit.Value;
    }
}

public sealed record ChangeTicketCategoryCommand(Guid TicketId, Guid CategoryId) : IRequest<Unit>;

public sealed class ChangeTicketCategoryCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService,
    ISupportRealtimePublisher realtimePublisher) : IRequestHandler<ChangeTicketCategoryCommand, Unit>
{
    public async Task<Unit> Handle(ChangeTicketCategoryCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ChangeCategory);

        var ticket = await context.SupportTickets.FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        var newCat = await context.SupportCategories.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CategoryId && c.IsActive, ct)
            ?? throw AppException.Validation("Selected category is invalid or inactive.");

        if (ticket.CategoryId == newCat.Id) return Unit.Value;

        var prevCatId = ticket.CategoryId;
        ticket.ChangeCategory(newCat.Id, DateTime.UtcNow);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.CategoryChanged",
            EntityType: "SupportTicket",
            EntityId: ticket.Id.ToString(),
            TargetUserId: ticket.OwnerUserId,
            EventKey: HistoryEventKeys.SupportTicketCategoryChanged,
            ActionKey: HistoryActionKeys.Update,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: ticket.TicketNumber,
            PreviousValues: new Dictionary<string, object?> { ["categoryId"] = prevCatId },
            NewValues: new Dictionary<string, object?> { ["categoryId"] = newCat.Id, ["categoryName"] = newCat.NameEn }), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);
        await realtimePublisher.PublishTicketUpdatedAsync(ticket, "CategoryChanged", ct: ct);
        return Unit.Value;
    }
}

public sealed record AssignTicketCommand(Guid TicketId, string? AgentUserId, Guid? TeamId, string? ExpectedConcurrencyStamp = null) : IRequest<Unit>;

public sealed class AssignTicketCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService,
    ISupportRealtimePublisher realtimePublisher,
    INotificationService notificationService) : IRequestHandler<AssignTicketCommand, Unit>
{
    public async Task<Unit> Handle(AssignTicketCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.Assign);

        var ticket = await context.SupportTickets.FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        if (!string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) &&
            !string.Equals(ticket.ConcurrencyStamp, request.ExpectedConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict("Ticket assignment conflicted with a concurrent update.");
        }

        var utcNow = DateTime.UtcNow;
        var prevAgent = ticket.AssignedAgentId;
        var prevTeam = ticket.AssignedTeamId;

        if (!string.IsNullOrWhiteSpace(request.AgentUserId))
        {
            var agentExists = await context.ApplicationUsers.AsNoTracking()
                .AnyAsync(u => u.Id == request.AgentUserId && !u.IsDeleted && !u.IsBlocked, ct);
            if (!agentExists) throw AppException.NotFound("Selected support agent not found or inactive.");
        }

        if (request.TeamId.HasValue)
        {
            var teamExists = await context.SupportTeams.AsNoTracking().AnyAsync(t => t.Id == request.TeamId.Value && t.IsActive, ct);
            if (!teamExists) throw AppException.NotFound("Selected support team not found or inactive.");
        }

        ticket.AssignTeam(request.TeamId, clearAgent: string.IsNullOrWhiteSpace(request.AgentUserId), utcNow);
        if (!string.IsNullOrWhiteSpace(request.AgentUserId))
        {
            ticket.AssignAgent(request.AgentUserId.Trim(), request.TeamId, utcNow);
        }

        var isTransfer = !string.IsNullOrWhiteSpace(prevAgent) && prevAgent != ticket.AssignedAgentId;
        var eventKey = string.IsNullOrWhiteSpace(ticket.AssignedAgentId)
            ? HistoryEventKeys.SupportTicketUnassigned
            : isTransfer ? HistoryEventKeys.SupportTicketTransferred : HistoryEventKeys.SupportTicketAssigned;

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.TicketAssigned",
            EntityType: "SupportTicket",
            EntityId: ticket.Id.ToString(),
            TargetUserId: ticket.OwnerUserId,
            EventKey: eventKey,
            ActionKey: HistoryActionKeys.Update,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: ticket.TicketNumber,
            PreviousValues: new Dictionary<string, object?> { ["agentId"] = prevAgent, ["teamId"] = prevTeam },
            NewValues: new Dictionary<string, object?> { ["agentId"] = ticket.AssignedAgentId, ["teamId"] = ticket.AssignedTeamId }), saveChanges: false, ct);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict("Ticket assignment conflicted with a concurrent update.");
        }

        await realtimePublisher.PublishTicketUpdatedAsync(ticket, "AssignmentChanged", ct: ct);

        if (!string.IsNullOrWhiteSpace(ticket.AssignedAgentId) && ticket.AssignedAgentId != currentUserService.UserId)
        {
            await notificationService.NotifyAsync(new NotificationDispatchRequest(
                RecipientUserId: ticket.AssignedAgentId,
                EventType: "support.ticket_assigned",
                TitleEn: $"Assigned ticket {ticket.TicketNumber}",
                TitleAr: $"تم إسناد التذكرة {ticket.TicketNumber} إليك",
                BodyEn: ticket.Subject,
                BodyAr: ticket.Subject,
                ModuleKey: "support",
                DeepLink: $"/support-tickets?ticketId={ticket.Id}",
                EntityType: "SupportTicket",
                EntityId: ticket.Id.ToString(),
                SendEmail: true), ct);
        }

        return Unit.Value;
    }
}

public sealed record ClaimTicketCommand(Guid TicketId, string? ExpectedConcurrencyStamp = null) : IRequest<Unit>;

public sealed class ClaimTicketCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService,
    ISupportRealtimePublisher realtimePublisher) : IRequestHandler<ClaimTicketCommand, Unit>
{
    public async Task<Unit> Handle(ClaimTicketCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.SelfAssign);

        var agentId = currentUserService.UserId!;
        var utcNow = DateTime.UtcNow;

        var ticket = await context.SupportTickets.FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        if (!string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) &&
            !string.Equals(ticket.ConcurrencyStamp, request.ExpectedConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict("This ticket was already claimed by another agent.");
        }

        if (!string.IsNullOrWhiteSpace(ticket.AssignedAgentId))
        {
            throw AppException.Conflict(ticket.AssignedAgentId == agentId
                ? "You have already claimed this ticket."
                : "This ticket has already been claimed by another agent.");
        }

        ticket.AssignAgent(agentId, ticket.AssignedTeamId, utcNow);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.TicketClaimed",
            EntityType: "SupportTicket",
            EntityId: ticket.Id.ToString(),
            TargetUserId: ticket.OwnerUserId,
            EventKey: HistoryEventKeys.SupportTicketAssigned,
            ActionKey: HistoryActionKeys.Update,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: ticket.TicketNumber,
            NewValues: new Dictionary<string, object?> { ["agentId"] = agentId, ["mode"] = "self_assign" }), saveChanges: false, ct);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict("This ticket was claimed concurrently by another agent.");
        }

        await realtimePublisher.PublishTicketUpdatedAsync(ticket, "AssignmentChanged", ct: ct);
        return Unit.Value;
    }
}

public sealed record UnassignTicketCommand(Guid TicketId) : IRequest<Unit>;

public sealed class UnassignTicketCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService,
    ISupportRealtimePublisher realtimePublisher) : IRequestHandler<UnassignTicketCommand, Unit>
{
    public async Task<Unit> Handle(UnassignTicketCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.Unassign);

        var ticket = await context.SupportTickets.FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        if (ticket.AssignedAgentId == null) return Unit.Value;
        var prev = ticket.AssignedAgentId;
        ticket.Unassign(DateTime.UtcNow);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.TicketUnassigned",
            EntityType: "SupportTicket",
            EntityId: ticket.Id.ToString(),
            TargetUserId: ticket.OwnerUserId,
            EventKey: HistoryEventKeys.SupportTicketUnassigned,
            ActionKey: HistoryActionKeys.Update,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: ticket.TicketNumber,
            PreviousValues: new Dictionary<string, object?> { ["agentId"] = prev }), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);
        await realtimePublisher.PublishTicketUpdatedAsync(ticket, "AssignmentChanged", ct: ct);
        return Unit.Value;
    }
}

public sealed record EscalateTicketCommand(Guid TicketId, Guid TargetTeamId, string? TargetAgentId, string Reason) : IRequest<Unit>;

public sealed class EscalateTicketCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService,
    ISupportRealtimePublisher realtimePublisher,
    INotificationService notificationService) : IRequestHandler<EscalateTicketCommand, Unit>
{
    public async Task<Unit> Handle(EscalateTicketCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.Escalate);

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw AppException.Validation("Escalation reason is required.");
        }

        var ticket = await context.SupportTickets.FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        var team = await context.SupportTeams.AsNoTracking()
            .Include(t => t.Members)
            .FirstOrDefaultAsync(t => t.Id == request.TargetTeamId && t.IsActive, ct)
            ?? throw AppException.NotFound("Target support team not found or inactive.");

        var prevTeam = ticket.AssignedTeamId;
        var prevAgent = ticket.AssignedAgentId;
        var utcNow = DateTime.UtcNow;

        // Preserve responsible agent if specified, otherwise explicitly unassigned on team transfer
        ticket.Escalate(team.Id, string.IsNullOrWhiteSpace(request.TargetAgentId) ? null : request.TargetAgentId.Trim(), utcNow);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.TicketEscalated",
            EntityType: "SupportTicket",
            EntityId: ticket.Id.ToString(),
            TargetUserId: ticket.OwnerUserId,
            EventKey: HistoryEventKeys.SupportTicketEscalated,
            ActionKey: HistoryActionKeys.Update,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: ticket.TicketNumber,
            Reason: request.Reason.Trim(),
            PreviousValues: new Dictionary<string, object?> { ["teamId"] = prevTeam, ["agentId"] = prevAgent },
            NewValues: new Dictionary<string, object?> { ["teamId"] = team.Id, ["teamName"] = team.NameEn, ["agentId"] = ticket.AssignedAgentId }), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);
        await realtimePublisher.PublishTicketUpdatedAsync(ticket, "Escalated", ct: ct);

        foreach (var member in team.Members.Where(m => m.AgentUserId != currentUserService.UserId))
        {
            await notificationService.NotifyAsync(new NotificationDispatchRequest(
                RecipientUserId: member.AgentUserId,
                EventType: "support.ticket_escalated",
                TitleEn: $"Escalated ticket {ticket.TicketNumber} to {team.NameEn}",
                TitleAr: $"تم تصعيد التذكرة {ticket.TicketNumber} إلى {team.NameAr}",
                BodyEn: request.Reason.Trim(),
                BodyAr: request.Reason.Trim(),
                ModuleKey: "support",
                DeepLink: $"/support-tickets?ticketId={ticket.Id}",
                EntityType: "SupportTicket",
                EntityId: ticket.Id.ToString(),
                SendEmail: true), ct);
        }

        return Unit.Value;
    }
}

public sealed record MergeTicketsCommand(Guid PrimaryTicketId, Guid SecondaryTicketId, string Reason) : IRequest<Unit>;

public sealed class MergeTicketsCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService,
    ISupportRealtimePublisher realtimePublisher) : IRequestHandler<MergeTicketsCommand, Unit>
{
    public async Task<Unit> Handle(MergeTicketsCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.MergeTickets);

        if (request.PrimaryTicketId == request.SecondaryTicketId)
        {
            throw AppException.Validation("Cannot merge a ticket into itself.");
        }

        var primary = await context.SupportTickets.FirstOrDefaultAsync(t => t.Id == request.PrimaryTicketId, ct)
            ?? throw AppException.NotFound("Primary ticket not found.");
        var secondary = await context.SupportTickets.FirstOrDefaultAsync(t => t.Id == request.SecondaryTicketId, ct)
            ?? throw AppException.NotFound("Secondary ticket not found.");

        if (primary.MergedIntoTicketId.HasValue || secondary.MergedIntoTicketId.HasValue)
        {
            throw AppException.Conflict("One of the tickets has already been merged.");
        }

        if (primary.OwnerUserId != secondary.OwnerUserId || primary.TenantId != secondary.TenantId)
        {
            throw AppException.Validation("Merged tickets must belong to the same user and tenant scope.");
        }

        var utcNow = DateTime.UtcNow;

        // Move messages & attachments cleanly without altering visibility rules
        var messages = await context.SupportTicketMessages.Where(m => m.TicketId == secondary.Id).ToListAsync(ct);
        foreach (var msg in messages)
        {
            msg.ReassignTicket(primary.Id);
        }
        var attachments = await context.SupportTicketAttachments.Where(a => a.TicketId == secondary.Id).ToListAsync(ct);
        foreach (var att in attachments)
        {
            att.ReassignTicket(primary.Id);
        }

        secondary.MarkMergedInto(primary.Id, utcNow);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.TicketsMerged",
            EntityType: "SupportTicket",
            EntityId: primary.Id.ToString(),
            TargetUserId: primary.OwnerUserId,
            EventKey: HistoryEventKeys.SupportTicketMerged,
            ActionKey: HistoryActionKeys.Update,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: primary.TicketNumber,
            Reason: string.IsNullOrWhiteSpace(request.Reason) ? "Duplicate ticket merge" : request.Reason.Trim(),
            NewValues: new Dictionary<string, object?>
            {
                ["primaryTicketNumber"] = primary.TicketNumber,
                ["secondaryTicketId"] = secondary.Id,
                ["secondaryTicketNumber"] = secondary.TicketNumber,
                ["movedMessages"] = messages.Count
            }), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);
        await realtimePublisher.PublishTicketUpdatedAsync(primary, "Merged", ct: ct);
        await realtimePublisher.PublishTicketUpdatedAsync(secondary, "MergedInto", new { primaryTicketId = primary.Id }, ct);
        return Unit.Value;
    }
}

public sealed record LinkTicketEntityCommand(Guid TicketId, TicketLinkEntityType EntityType, string EntityId, string DisplayLabel) : IRequest<SupportTicketLinkDto>;

public sealed class LinkTicketEntityCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<LinkTicketEntityCommand, SupportTicketLinkDto>
{
    public async Task<SupportTicketLinkDto> Handle(LinkTicketEntityCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        if (!SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms))
        {
            throw AppException.Forbidden("Only support staff can link entities.");
        }

        var ticket = await context.SupportTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        // Validate existing entity types
        if (request.EntityType == TicketLinkEntityType.Tenant && Guid.TryParse(request.EntityId, out var tid))
        {
            if (!await context.Tenants.AsNoTracking().AnyAsync(t => t.Id == tid && !t.IsDeleted, ct))
                throw AppException.NotFound("Linked tenant not found.");
        }
        else if (request.EntityType == TicketLinkEntityType.User)
        {
            if (!await context.ApplicationUsers.AsNoTracking().AnyAsync(u => u.Id == request.EntityId && !u.IsDeleted, ct))
                throw AppException.NotFound("Linked user not found.");
        }
        else if (request.EntityType == TicketLinkEntityType.Branch && Guid.TryParse(request.EntityId, out var bid))
        {
            if (!await context.Branches.AsNoTracking().AnyAsync(b => b.Id == bid, ct))
                throw AppException.NotFound("Linked branch not found.");
        }
        else if (request.EntityType == TicketLinkEntityType.Subscription && Guid.TryParse(request.EntityId, out var sid))
        {
            if (!await context.TenantSubscriptions.AsNoTracking().AnyAsync(s => s.Id == sid, ct))
                throw AppException.NotFound("Linked subscription not found.");
        }
        else if (request.EntityType == TicketLinkEntityType.Plan && int.TryParse(request.EntityId, out var pid))
        {
            if (!await context.Plans.AsNoTracking().AnyAsync(p => p.Id == pid, ct))
                throw AppException.NotFound("Linked plan not found.");
        }

        var exists = await context.SupportTicketLinks.AsNoTracking()
            .AnyAsync(l => l.TicketId == ticket.Id && l.EntityType == request.EntityType && l.EntityId == request.EntityId, ct);
        if (exists) throw AppException.Conflict("This entity is already linked to the ticket.");

        var link = SupportTicketLink.Create(ticket.Id, request.EntityType, request.EntityId, request.DisplayLabel, currentUserService.UserId!);
        context.SupportTicketLinks.Add(link);
        await context.SaveChangesAsync(ct);

        return new SupportTicketLinkDto(link.Id, link.EntityType, link.EntityId, link.DisplayLabel, true, null);
    }
}

public sealed record LinkRelatedTicketCommand(Guid TicketId, Guid RelatedTicketId, string RelationType = "Related") : IRequest<Unit>;

public sealed class LinkRelatedTicketCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService) : IRequestHandler<LinkRelatedTicketCommand, Unit>
{
    public async Task<Unit> Handle(LinkRelatedTicketCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ManageRelatedTickets);

        if (request.TicketId == request.RelatedTicketId)
        {
            throw AppException.Validation("Cannot link a ticket to itself.");
        }

        var ticket = await context.SupportTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");
        var related = await context.SupportTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.RelatedTicketId, ct)
            ?? throw AppException.NotFound("Related ticket not found.");

        var exists = await context.SupportRelatedTickets.AsNoTracking()
            .AnyAsync(r => r.TicketId == ticket.Id && r.RelatedTicketId == related.Id, ct);
        if (exists) return Unit.Value;

        context.SupportRelatedTickets.Add(SupportRelatedTicket.Create(ticket.Id, related.Id, request.RelationType, currentUserService.UserId!));

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.RelatedTicketLinked",
            EntityType: "SupportTicket",
            EntityId: ticket.Id.ToString(),
            EventKey: HistoryEventKeys.SupportTicketRelatedChanged,
            ActionKey: HistoryActionKeys.Update,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: ticket.TicketNumber,
            NewValues: new Dictionary<string, object?> { ["relatedTicketNumber"] = related.TicketNumber }), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public sealed record UnlinkRelatedTicketCommand(Guid TicketId, Guid RelatedTicketId) : IRequest<Unit>;

public sealed class UnlinkRelatedTicketCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : IRequestHandler<UnlinkRelatedTicketCommand, Unit>
{
    public async Task<Unit> Handle(UnlinkRelatedTicketCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ManageRelatedTickets);

        var row = await context.SupportRelatedTickets
            .FirstOrDefaultAsync(r => r.TicketId == request.TicketId && r.RelatedTicketId == request.RelatedTicketId, ct);
        if (row != null)
        {
            context.SupportRelatedTickets.Remove(row);
            await context.SaveChangesAsync(ct);
        }
        return Unit.Value;
    }
}
