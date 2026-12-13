using System.Text.Json;
using System.Text.RegularExpressions;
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

public sealed record CreateSupportTicketCommand(
    string Subject,
    string Description,
    Guid CategoryId,
    TicketSource Source,
    string? OwnerUserId = null,
    TicketPriority? Priority = null,
    Guid? TenantId = null,
    Guid? BranchId = null,
    string? AssignedAgentId = null,
    Guid? AssignedTeamId = null,
    bool OverrideAbuseLimits = false,
    string? OverrideReason = null
) : IRequest<SupportTicketDetailDto>;

public sealed class CreateSupportTicketValidator : AbstractValidator<CreateSupportTicketCommand>
{
    public CreateSupportTicketValidator()
    {
        RuleFor(x => x.Subject).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(20000);
        RuleFor(x => x.CategoryId).NotEmpty();
        RuleFor(x => x.Source).IsInEnum();
    }
}

public sealed class CreateSupportTicketCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService,
    ISupportRealtimePublisher realtimePublisher,
    INotificationService notificationService,
    ISender sender) : IRequestHandler<CreateSupportTicketCommand, SupportTicketDetailDto>
{
    public async Task<SupportTicketDetailDto> Handle(CreateSupportTicketCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, actorName) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        var actorId = currentUserService.UserId!;
        var utcNow = DateTime.UtcNow;

        var settings = await context.SupportSettings.AsNoTracking().FirstOrDefaultAsync(ct)
            ?? SupportSettings.CreateDefault();

        if (request.Subject.Trim().Length > settings.MaxSubjectLength)
        {
            throw AppException.Validation($"Subject exceeds the maximum allowed length of {settings.MaxSubjectLength} characters.");
        }
        if (request.Description.Trim().Length > settings.MaxMessageLength)
        {
            throw AppException.Validation($"Description exceeds the maximum allowed length of {settings.MaxMessageLength} characters.");
        }

        var isStaffCreate = request.Source == TicketSource.PlatformAdmin ||
                            (!string.IsNullOrWhiteSpace(request.OwnerUserId) && request.OwnerUserId != actorId);
        var ownerUserId = actorId;
        if (isStaffCreate)
        {
            SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.CreateOnBehalf);
            if (string.IsNullOrWhiteSpace(request.OwnerUserId))
            {
                throw AppException.Validation("An existing registered user must be selected as ticket owner.");
            }
            ownerUserId = request.OwnerUserId.Trim();
        }

        var ownerExists = await context.ApplicationUsers
            .AsNoTracking()
            .AnyAsync(u => u.Id == ownerUserId && !u.IsDeleted, ct);
        if (!ownerExists)
        {
            throw AppException.NotFound("Selected ticket owner user was not found.");
        }

        var category = await context.SupportCategories
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CategoryId && c.IsActive, ct)
            ?? throw AppException.Validation("Selected support category is invalid or inactive.");

        if (!category.SupportsSource(request.Source))
        {
            throw AppException.Validation("Selected category is not available for this support source.");
        }

        // Validate Tenant & Branch context
        Guid? resolvedTenantId = request.TenantId;
        Guid? resolvedBranchId = request.BranchId;
        if (request.Source == TicketSource.BusinessDashboard)
        {
            if (!resolvedTenantId.HasValue)
            {
                throw AppException.Validation("Tenant context is required for Business Dashboard tickets.");
            }
            var isMember = await context.TenantMembers
                .AsNoTracking()
                .AnyAsync(m => m.TenantId == resolvedTenantId.Value && m.UserId == actorId && m.IsActive, ct);
            if (!isMember && !isAdmin && !perms.Contains(Permissions.Support.CreateOnBehalf))
            {
                throw AppException.Forbidden("You are not an active member of this tenant.");
            }
        }

        if (resolvedTenantId.HasValue)
        {
            var tenantExists = await context.Tenants.AsNoTracking().AnyAsync(t => t.Id == resolvedTenantId.Value && !t.IsDeleted, ct);
            if (!tenantExists) throw AppException.NotFound("Tenant not found.");
        }
        if (resolvedBranchId.HasValue)
        {
            var branchOk = await context.Branches.AsNoTracking()
                .AnyAsync(b => b.Id == resolvedBranchId.Value &&
                               (!resolvedTenantId.HasValue || b.TenantId == resolvedTenantId.Value), ct);
            if (!branchOk) throw AppException.Validation("Branch does not belong to the specified tenant.");
        }

        // Abuse prevention limits (unless authorized staff overrides with reason)
        var canOverrideLimits = request.OverrideAbuseLimits &&
                                (isAdmin || perms.Contains(Permissions.Support.CreateOnBehalf));
        if (!canOverrideLimits)
        {
            var dayStartUtc = utcNow.AddHours(-24);
            var dailyCount = await context.SupportTickets
                .AsNoTracking()
                .CountAsync(t => t.OwnerUserId == ownerUserId && t.CreatedAtUtc >= dayStartUtc, ct);
            if (dailyCount >= settings.MaxNewTicketsPerDay)
            {
                throw AppException.Validation($"Daily ticket creation limit ({settings.MaxNewTicketsPerDay}) reached.");
            }

            var activeCount = await context.SupportTickets
                .AsNoTracking()
                .CountAsync(t => t.OwnerUserId == ownerUserId &&
                                 t.Status != TicketStatus.Resolved &&
                                 t.Status != TicketStatus.Closed, ct);
            if (activeCount >= settings.MaxSimultaneousActiveTickets)
            {
                throw AppException.Validation($"Simultaneous active ticket limit ({settings.MaxSimultaneousActiveTickets}) reached.");
            }
        }
        else if (string.IsNullOrWhiteSpace(request.OverrideReason))
        {
            throw AppException.Validation("A reason is required when overriding ticket creation limits.");
        }

        // Priority: only staff with ChangePriority may choose non-default priority
        var priority = TicketPriority.Medium;
        if (request.Priority.HasValue && request.Priority.Value != TicketPriority.Medium)
        {
            if (isAdmin || perms.Contains(Permissions.Support.ChangePriority))
            {
                priority = request.Priority.Value;
            }
        }

        var slaTarget = SupportSlaCalculator.GetTargets(priority, settings.SlaTargetsJson);
        var firstRespDue = SupportSlaCalculator.CalculateDueDateUtc(
            utcNow, slaTarget.FirstResponseMinutes, settings.TimezoneId, settings.WorkingHoursJson, settings.HolidaysJson);
        var resolutionDue = SupportSlaCalculator.CalculateDueDateUtc(
            utcNow, slaTarget.ResolutionMinutes, settings.TimezoneId, settings.WorkingHoursJson, settings.HolidaysJson);

        SupportTicket? ticket = null;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var ticketNumber = await SupportAssignmentService.GenerateUniqueTicketNumberAsync(context, utcNow, ct);
            ticket = SupportTicket.Create(
                ticketNumber,
                request.Subject,
                request.Description,
                ownerUserId,
                actorId,
                request.Source,
                category.Id,
                priority,
                resolvedTenantId,
                resolvedBranchId,
                firstRespDue,
                resolutionDue,
                utcNow);

            // Staff explicit assignment OR auto-assignment
            if ((isAdmin || perms.Contains(Permissions.Support.Assign)) &&
                (!string.IsNullOrWhiteSpace(request.AssignedAgentId) || request.AssignedTeamId.HasValue))
            {
                if (request.AssignedTeamId.HasValue)
                {
                    ticket.AssignTeam(request.AssignedTeamId.Value, clearAgent: false, utcNow);
                }
                if (!string.IsNullOrWhiteSpace(request.AssignedAgentId))
                {
                    ticket.AssignAgent(request.AssignedAgentId.Trim(), request.AssignedTeamId, utcNow);
                }
            }
            else if (settings.AutoAssignmentEnabled)
            {
                var (autoAgent, autoTeam) = await SupportAssignmentService.TrySelectAutoAssignmentAsync(
                    context, permissionService, category.Id, request.AssignedTeamId, settings, utcNow, ct);
                if (autoTeam.HasValue) ticket.AssignTeam(autoTeam.Value, clearAgent: false, utcNow);
                if (!string.IsNullOrWhiteSpace(autoAgent)) ticket.AssignAgent(autoAgent, autoTeam, utcNow);
            }

            context.SupportTickets.Add(ticket);
            try
            {
                await context.SaveChangesAsync(ct);
                break;
            }
            catch (DbUpdateException) when (attempt < 4)
            {
                // TicketNumber collision under concurrent creation; retry with next sequence
            }
        }

        if (ticket == null)
        {
            throw AppException.Conflict("Could not allocate a unique ticket number. Please try again.");
        }

        // Initial conversation message (created by actual creator, never impersonating owner)
        var initialMsg = SupportTicketMessage.Create(
            ticket.Id,
            actorId,
            TicketMessageType.PublicReply,
            request.Description,
            createdAtUtc: utcNow);
        context.SupportTicketMessages.Add(initialMsg);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.TicketCreated",
            EntityType: "SupportTicket",
            EntityId: ticket.Id.ToString(),
            TargetUserId: ownerUserId,
            EventKey: HistoryEventKeys.SupportTicketCreated,
            ActionKey: HistoryActionKeys.Create,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            ResourceNameSnapshot: ticket.TicketNumber,
            TenantId: resolvedTenantId,
            BranchId: resolvedBranchId,
            Reason: request.OverrideReason,
            NewValues: new Dictionary<string, object?>
            {
                ["ticketNumber"] = ticket.TicketNumber,
                ["source"] = ticket.Source.ToString(),
                ["priority"] = ticket.Priority.ToString(),
                ["category"] = category.NameEn,
                ["assignedAgentId"] = ticket.AssignedAgentId,
                ["overrideAbuseLimits"] = canOverrideLimits
            }), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);

        await realtimePublisher.PublishTicketCreatedAsync(ticket, ct);

        if (ownerUserId != actorId)
        {
            await notificationService.NotifyAsync(new NotificationDispatchRequest(
                RecipientUserId: ownerUserId,
                EventType: "support.ticket_created",
                TitleEn: $"Support ticket {ticket.TicketNumber} opened",
                TitleAr: $"تم فتح تذكرة الدعم {ticket.TicketNumber}",
                BodyEn: ticket.Subject,
                BodyAr: ticket.Subject,
                ModuleKey: "support",
                DeepLink: $"/support-tickets?ticketId={ticket.Id}",
                EntityType: "SupportTicket",
                EntityId: ticket.Id.ToString(),
                DeduplicationKey: $"ticket_created:{ticket.Id}:{ownerUserId}",
                SendEmail: true), ct);
        }

        if (!string.IsNullOrWhiteSpace(ticket.AssignedAgentId) && ticket.AssignedAgentId != actorId)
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
                DeduplicationKey: $"ticket_assigned:{ticket.Id}:{ticket.AssignedAgentId}:{utcNow:yyyyMMddHHmmss}",
                SendEmail: true), ct);
        }

        return await sender.Send(new Queries.GetSupportTicketByIdQuery(ticket.Id), ct);
    }
}

public sealed record SendTicketMessageCommand(
    Guid TicketId,
    TicketMessageType MessageType,
    string Body,
    Guid? ReplyToMessageId = null,
    string? IdempotencyKey = null,
    IReadOnlyList<Guid>? AttachmentIds = null
) : IRequest<SupportMessageDto>;

public sealed class SendTicketMessageValidator : AbstractValidator<SendTicketMessageCommand>
{
    public SendTicketMessageValidator()
    {
        RuleFor(x => x.TicketId).NotEmpty();
        RuleFor(x => x.MessageType).IsInEnum();
        RuleFor(x => x.Body).NotEmpty().MaximumLength(20000);
    }
}

public sealed partial class SendTicketMessageCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    ISupportRealtimePublisher realtimePublisher,
    INotificationService notificationService) : IRequestHandler<SendTicketMessageCommand, SupportMessageDto>
{
    [GeneratedRegex(@"@([a-zA-Z0-9._%+\-]+@[a-zA-Z0-9.\-]+\.[a-zA-Z]{2,}|[a-zA-Z0-9._\-]{3,64})", RegexOptions.Compiled)]
    private static partial Regex MentionRegex();

    public async Task<SupportMessageDto> Handle(SendTicketMessageCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, senderName) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        var senderId = currentUserService.UserId!;
        var utcNow = DateTime.UtcNow;

        var ticket = await context.SupportTickets.FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        if (ticket.MergedIntoTicketId.HasValue)
        {
            throw AppException.Conflict("This ticket has been merged into another ticket. Please reply on the primary ticket.");
        }

        // Idempotency check (return existing message if retry)
        if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            var key = request.IdempotencyKey.Trim();
            var existing = await context.SupportTicketMessages
                .AsNoTracking()
                .Include(m => m.Attachments)
                .FirstOrDefaultAsync(m => m.TicketId == ticket.Id && m.SenderUserId == senderId && m.IdempotencyKey == key, ct);
            if (existing != null)
            {
                return new SupportMessageDto(
                    existing.Id, existing.TicketId, existing.SenderUserId, senderName, null,
                    SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms),
                    existing.MessageType, existing.Body, existing.ReplyToMessageId, existing.IsRedacted, existing.CreatedAtUtc,
                    existing.Attachments.Select(a => new SupportAttachmentDto(
                        a.Id, a.OriginalFileName, a.ContentType, a.AttachmentType, a.SizeBytes, a.IsRedacted, a.IsExpired, a.CreatedAtUtc)).ToList());
            }
        }

        var isStaff = SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms);
        var isTenantMember = ticket.TenantId.HasValue && await context.TenantMembers
            .AsNoTracking()
            .AnyAsync(m => m.TenantId == ticket.TenantId.Value && m.UserId == senderId && m.IsActive, ct);

        if (!SupportAuthorizationHelper.CanViewTicket(ticket, senderId, isAdmin, perms, isTenantMember))
        {
            throw AppException.Forbidden("You do not have access to this support ticket.");
        }

        if (request.MessageType == TicketMessageType.InternalNote)
        {
            SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.CreateInternalNote);
        }
        else if (isStaff && ticket.OwnerUserId != senderId)
        {
            SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.ReplyPublic);
        }
        else if (ticket.Status == TicketStatus.Closed)
        {
            throw AppException.Validation("Closed tickets cannot receive new customer replies. Please reopen the ticket if needed.");
        }

        var settings = await context.SupportSettings.AsNoTracking().FirstOrDefaultAsync(ct)
            ?? SupportSettings.CreateDefault();

        var body = request.Body.Trim();
        if (body.Length > settings.MaxMessageLength)
        {
            throw AppException.Validation($"Message exceeds the maximum length of {settings.MaxMessageLength} characters.");
        }

        if (!isStaff)
        {
            var oneMinuteAgo = utcNow.AddMinutes(-1);
            var recentMsgCount = await context.SupportTicketMessages
                .AsNoTracking()
                .CountAsync(m => m.SenderUserId == senderId && m.CreatedAtUtc >= oneMinuteAgo, ct);
            if (recentMsgCount >= settings.MaxMessagesPerMinute)
            {
                throw AppException.Validation("Too many messages sent in a short period. Please wait a moment.");
            }
        }

        if (request.ReplyToMessageId.HasValue)
        {
            var replyTarget = await context.SupportTicketMessages
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == request.ReplyToMessageId.Value && m.TicketId == ticket.Id, ct)
                ?? throw AppException.Validation("Reply target message was not found on this ticket.");

            if (request.MessageType == TicketMessageType.PublicReply && replyTarget.MessageType == TicketMessageType.InternalNote)
            {
                throw AppException.Validation("Public replies cannot reference internal notes.");
            }
        }

        // Resolve @mentions for internal notes
        List<string> mentionedUserIds = [];
        if (request.MessageType == TicketMessageType.InternalNote)
        {
            var tokens = MentionRegex().Matches(body).Select(m => m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (tokens.Count > 0)
            {
                var staffUsers = await context.ApplicationUsers
                    .AsNoTracking()
                    .Where(u => !u.IsDeleted && !u.IsBlocked && u.Email != null)
                    .Select(u => new { u.Id, u.Email, u.FullName })
                    .ToListAsync(ct);

                foreach (var token in tokens)
                {
                    var match = staffUsers.FirstOrDefault(u =>
                        string.Equals(u.Email, token, StringComparison.OrdinalIgnoreCase) ||
                        (u.Email != null && u.Email.StartsWith(token + "@", StringComparison.OrdinalIgnoreCase)));
                    if (match != null && match.Id != senderId && !mentionedUserIds.Contains(match.Id))
                    {
                        mentionedUserIds.Add(match.Id);
                    }
                }
            }
        }

        var message = SupportTicketMessage.Create(
            ticket.Id,
            senderId,
            request.MessageType,
            body,
            request.ReplyToMessageId,
            request.IdempotencyKey,
            mentionedUserIds.Count > 0 ? JsonSerializer.Serialize(mentionedUserIds) : null,
            utcNow);

        context.SupportTicketMessages.Add(message);

        // Link uploaded attachments
        List<SupportTicketAttachment> linkedAttachments = [];
        if (request.AttachmentIds is { Count: > 0 })
        {
            if (request.AttachmentIds.Count > settings.MaxAttachmentsPerMessage)
            {
                throw AppException.Validation($"Maximum {settings.MaxAttachmentsPerMessage} attachments per message allowed.");
            }

            linkedAttachments = await context.SupportTicketAttachments
                .Where(a => request.AttachmentIds.Contains(a.Id) && a.TicketId == ticket.Id && a.UploadedByUserId == senderId && a.MessageId == null)
                .ToListAsync(ct);

            foreach (var att in linkedAttachments)
            {
                att.AttachToMessage(message.Id, request.MessageType == TicketMessageType.InternalNote);
            }
        }

        if (request.MessageType == TicketMessageType.InternalNote)
        {
            ticket.RecordInternalNoteActivity(utcNow);
        }
        else if (isStaff && ticket.OwnerUserId != senderId)
        {
            ticket.RecordAgentPublicReply(utcNow);
        }
        else
        {
            ticket.RecordCustomerPublicReply(utcNow);
        }

        await context.SaveChangesAsync(ct);

        var attSummaries = linkedAttachments
            .Select(a => new SupportAttachmentSummary(a.Id, a.OriginalFileName, a.ContentType, a.AttachmentType, a.SizeBytes, a.IsRedacted, a.IsExpired))
            .ToList();

        await realtimePublisher.PublishMessageCreatedAsync(ticket, message, senderName, attSummaries, ct);

        if (request.MessageType == TicketMessageType.InternalNote)
        {
            foreach (var mentionedId in mentionedUserIds)
            {
                await notificationService.NotifyAsync(new NotificationDispatchRequest(
                    RecipientUserId: mentionedId,
                    EventType: "support.internal_mention",
                    TitleEn: $"Mentioned in {ticket.TicketNumber}",
                    TitleAr: $"تمت الإشارة إليك في التذكرة {ticket.TicketNumber}",
                    BodyEn: $"{senderName} mentioned you in an internal note.",
                    BodyAr: $"أشار إليك {senderName} في ملاحظة داخلية.",
                    ModuleKey: "support",
                    DeepLink: $"/support-tickets?ticketId={ticket.Id}",
                    EntityType: "SupportTicket",
                    EntityId: ticket.Id.ToString(),
                    ActiveViewingTicketId: ticket.Id,
                    SendEmail: true), ct);
            }
        }
        else
        {
            var notifyRecipient = isStaff && ticket.OwnerUserId != senderId
                ? ticket.OwnerUserId
                : ticket.AssignedAgentId;
            if (!string.IsNullOrWhiteSpace(notifyRecipient) && notifyRecipient != senderId)
            {
                await notificationService.NotifyAsync(new NotificationDispatchRequest(
                    RecipientUserId: notifyRecipient,
                    EventType: "support.public_message",
                    TitleEn: $"New reply on {ticket.TicketNumber}",
                    TitleAr: $"رد جديد على التذكرة {ticket.TicketNumber}",
                    BodyEn: $"{senderName}: {(body.Length > 120 ? body[..120] + "..." : body)}",
                    BodyAr: $"{senderName}: {(body.Length > 120 ? body[..120] + "..." : body)}",
                    ModuleKey: "support",
                    DeepLink: $"/support-tickets?ticketId={ticket.Id}",
                    EntityType: "SupportTicket",
                    EntityId: ticket.Id.ToString(),
                    ActiveViewingTicketId: ticket.Id,
                    SendEmail: true), ct);
            }
        }

        return new SupportMessageDto(
            message.Id,
            message.TicketId,
            message.SenderUserId,
            senderName,
            null,
            isStaff,
            message.MessageType,
            message.Body,
            message.ReplyToMessageId,
            message.IsRedacted,
            message.CreatedAtUtc,
            linkedAttachments.Select(a => new SupportAttachmentDto(
                a.Id, a.OriginalFileName, a.ContentType, a.AttachmentType, a.SizeBytes, a.IsRedacted, a.IsExpired, a.CreatedAtUtc)).ToList());
    }
}

public sealed record MarkTicketReadCommand(Guid TicketId, Guid? LastReadMessageId) : IRequest<Unit>;

public sealed class MarkTicketReadCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    ISupportRealtimePublisher realtimePublisher) : IRequestHandler<MarkTicketReadCommand, Unit>
{
    public async Task<Unit> Handle(MarkTicketReadCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        var userId = currentUserService.UserId!;
        var utcNow = DateTime.UtcNow;

        var ticket = await context.SupportTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        var isTenantMember = ticket.TenantId.HasValue && await context.TenantMembers
            .AsNoTracking()
            .AnyAsync(m => m.TenantId == ticket.TenantId.Value && m.UserId == userId && m.IsActive, ct);

        if (!SupportAuthorizationHelper.CanViewTicket(ticket, userId, isAdmin, perms, isTenantMember))
        {
            throw AppException.Forbidden("You do not have access to this ticket.");
        }

        var readState = await context.SupportTicketReadStates
            .FirstOrDefaultAsync(r => r.TicketId == ticket.Id && r.UserId == userId, ct);

        if (readState == null)
        {
            readState = SupportTicketReadState.Create(ticket.Id, userId, request.LastReadMessageId, utcNow);
            context.SupportTicketReadStates.Add(readState);
        }
        else
        {
            readState.MarkRead(request.LastReadMessageId, utcNow);
        }

        await context.SaveChangesAsync(ct);

        var isStaff = SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms);
        await realtimePublisher.PublishReadReceiptAsync(ticket.Id, userId, readState.LastReadMessageId, utcNow, staffOnly: false, ct);
        if (isStaff)
        {
            await realtimePublisher.PublishReadReceiptAsync(ticket.Id, userId, readState.LastReadMessageId, utcNow, staffOnly: true, ct);
        }

        return Unit.Value;
    }
}

public sealed record RedactTicketMessageCommand(Guid TicketId, Guid MessageId, string Reason) : IRequest<Unit>;

public sealed class RedactTicketMessageCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService) : IRequestHandler<RedactTicketMessageCommand, Unit>
{
    public async Task<Unit> Handle(RedactTicketMessageCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(
            context, currentUserService, permissionService, ct);
        SupportAuthorizationHelper.EnsurePermission(isAdmin, perms, Permissions.Support.RedactContent);

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw AppException.Validation("A reason is required to redact sensitive content.");
        }

        var message = await context.SupportTicketMessages
            .Include(m => m.Attachments)
            .FirstOrDefaultAsync(m => m.Id == request.MessageId && m.TicketId == request.TicketId, ct)
            ?? throw AppException.NotFound("Message not found.");

        var utcNow = DateTime.UtcNow;
        message.Redact(currentUserService.UserId!, request.Reason, utcNow);
        foreach (var att in message.Attachments)
        {
            att.MarkRedacted();
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Support.ContentRedacted",
            EntityType: "SupportTicket",
            EntityId: request.TicketId.ToString(),
            EventKey: HistoryEventKeys.SupportTicketContentRedacted,
            ActionKey: HistoryActionKeys.Security,
            ModuleKey: HistoryModuleKeys.Support,
            Scope: HistoryScope.Platform,
            Reason: request.Reason.Trim(),
            NewValues: new Dictionary<string, object?>
            {
                ["messageId"] = request.MessageId,
                ["redactedAttachmentsCount"] = message.Attachments.Count
            }), saveChanges: false, ct);

        await context.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public sealed record SubmitTicketCsatCommand(Guid TicketId, int Rating, string? Comment) : IRequest<SupportCsatDto>;

public sealed class SubmitTicketCsatCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService) : IRequestHandler<SubmitTicketCsatCommand, SupportCsatDto>
{
    public async Task<SupportCsatDto> Handle(SubmitTicketCsatCommand request, CancellationToken ct)
    {
        var userId = currentUserService.UserId;
        if (string.IsNullOrWhiteSpace(userId) || !currentUserService.IsAuthenticated)
        {
            throw AppException.Unauthorized("Authentication is required.");
        }

        var settings = await context.SupportSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? SupportSettings.CreateDefault();
        if (!settings.CsatEnabled)
        {
            throw AppException.Validation("Customer satisfaction feedback is currently disabled.");
        }

        var ticket = await context.SupportTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        if (ticket.OwnerUserId != userId)
        {
            throw AppException.Forbidden("Only the ticket owner can submit feedback.");
        }

        if (ticket.Status != TicketStatus.Closed || !ticket.ClosedAtUtc.HasValue)
        {
            throw AppException.Validation("Feedback can only be submitted after the ticket is closed.");
        }

        var utcNow = DateTime.UtcNow;
        if (utcNow > ticket.ClosedAtUtc.Value.AddDays(settings.CsatWindowDays))
        {
            throw AppException.Validation($"The {settings.CsatWindowDays}-day feedback window for this ticket has expired.");
        }

        var exists = await context.SupportTicketCsats.AsNoTracking().AnyAsync(c => c.TicketId == ticket.Id, ct);
        if (exists)
        {
            throw AppException.Conflict("Feedback has already been submitted for this ticket.");
        }

        var csat = SupportTicketCsat.Create(ticket.Id, userId, request.Rating, request.Comment, utcNow);
        context.SupportTicketCsats.Add(csat);
        await context.SaveChangesAsync(ct);

        return new SupportCsatDto(csat.Id, csat.Rating, csat.Comment, csat.SubmittedAtUtc);
    }
}
