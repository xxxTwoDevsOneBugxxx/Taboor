using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Support.Common;
using Taboor_Application.Features.Support.DTOs;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Support.Commands.UploadSupportAttachment;

public sealed record UploadSupportAttachmentCommand(
    Guid TicketId,
    Stream FileStream,
    string FileName,
    string ContentType) : IRequest<SupportAttachmentDto>;

public sealed class UploadSupportAttachmentCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    ISupportAttachmentStorage attachmentStorage)
    : IRequestHandler<UploadSupportAttachmentCommand, SupportAttachmentDto>
{
    public async Task<SupportAttachmentDto> Handle(UploadSupportAttachmentCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(context, currentUserService, permissionService, ct);
        var userId = currentUserService.UserId!;

        var ticket = await context.SupportTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        var isTenantMember = ticket.TenantId.HasValue && await context.TenantMembers
            .AsNoTracking()
            .AnyAsync(m => m.TenantId == ticket.TenantId.Value && m.UserId == userId && m.IsActive, ct);

        if (!SupportAuthorizationHelper.CanViewTicket(ticket, userId, isAdmin, perms, isTenantMember))
        {
            throw AppException.Forbidden("You do not have access to upload attachments to this ticket.");
        }

        var settings = await context.SupportSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? SupportSettings.CreateDefault();
        var saved = await attachmentStorage.SaveAsync(request.FileStream, request.FileName, request.ContentType, settings, ct);

        var attachment = SupportTicketAttachment.Create(
            ticket.Id,
            userId,
            saved.SafeFileName,
            saved.StorageKey,
            saved.ContentType,
            saved.AttachmentType,
            saved.SizeBytes,
            DateTime.UtcNow.AddDays(settings.AttachmentRetentionDays));

        context.SupportTicketAttachments.Add(attachment);
        await context.SaveChangesAsync(ct);

        return new SupportAttachmentDto(
            attachment.Id,
            attachment.OriginalFileName,
            attachment.ContentType,
            attachment.AttachmentType,
            attachment.SizeBytes,
            attachment.IsRedacted,
            attachment.IsExpired,
            attachment.CreatedAtUtc);
    }
}
