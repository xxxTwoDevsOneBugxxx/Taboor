using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Support.Common;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Support.Queries.DownloadSupportAttachment;

public sealed record DownloadSupportAttachmentResult(Stream Stream, string ContentType, string FileName);

public sealed record DownloadSupportAttachmentQuery(Guid AttachmentId) : IRequest<DownloadSupportAttachmentResult>;

public sealed class DownloadSupportAttachmentQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    ISupportAttachmentStorage attachmentStorage)
    : IRequestHandler<DownloadSupportAttachmentQuery, DownloadSupportAttachmentResult>
{
    public async Task<DownloadSupportAttachmentResult> Handle(DownloadSupportAttachmentQuery request, CancellationToken ct)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(context, currentUserService, permissionService, ct);
        var userId = currentUserService.UserId!;

        var att = await context.SupportTicketAttachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == request.AttachmentId, ct)
            ?? throw AppException.NotFound("Attachment not found.");

        var ticket = await context.SupportTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == att.TicketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        var isStaff = SupportAuthorizationHelper.HasAnySupportStaffAccess(isAdmin, perms);
        var isTenantMember = ticket.TenantId.HasValue && await context.TenantMembers
            .AsNoTracking()
            .AnyAsync(m => m.TenantId == ticket.TenantId.Value && m.UserId == userId && m.IsActive, ct);

        if (!SupportAuthorizationHelper.CanViewTicket(ticket, userId, isAdmin, perms, isTenantMember))
        {
            throw AppException.Forbidden("You do not have access to this attachment.");
        }

        if (att.IsInternalOnly && !isStaff)
        {
            throw AppException.Forbidden("Internal attachments are restricted to support staff.");
        }
        if (att.IsRedacted)
        {
            throw AppException.NotFound("This attachment has been redacted.");
        }
        if (att.IsExpired || att.ExpiresAtUtc <= DateTime.UtcNow)
        {
            throw AppException.NotFound("This attachment has expired.");
        }
        if (att.ScanStatus != AttachmentScanStatus.Verified)
        {
            throw AppException.Forbidden("Unverified attachment is quarantined.");
        }

        var stream = await attachmentStorage.OpenReadAsync(att.StorageKey, ct)
            ?? throw AppException.NotFound("Attachment file is no longer available.");

        return new DownloadSupportAttachmentResult(stream, att.ContentType, att.OriginalFileName);
    }
}
