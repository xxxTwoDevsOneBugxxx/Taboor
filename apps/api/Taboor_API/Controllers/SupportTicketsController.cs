using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Support.Commands;
using Taboor_Application.Features.Support.Common;
using Taboor_Application.Features.Support.DTOs;
using Taboor_Application.Features.Support.Queries;
using Taboor_Application.Features.Support.Reports;
using Taboor_Domain.Entities.Support;

namespace Taboor_API.Controllers;

[Route("api/platform/support")]
[ApiController]
[Authorize]
public sealed class PlatformSupportController(ISender sender) : ControllerBase
{
    [HttpGet("tickets")]
    public async Task<IActionResult> GetTickets(
        [FromQuery] string? quickView = "All",
        [FromQuery] string? search = null,
        [FromQuery] TicketStatus? status = null,
        [FromQuery] TicketPriority? priority = null,
        [FromQuery] Guid? categoryId = null,
        [FromQuery] TicketSource? source = null,
        [FromQuery] string? assignedAgentId = null,
        [FromQuery] Guid? assignedTeamId = null,
        [FromQuery] bool? slaBreached = null,
        [FromQuery] bool? unreadOnly = null,
        [FromQuery] bool includeArchived = false,
        [FromQuery] bool archivedOnly = false,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] int? csatRating = null,
        [FromQuery] string? sortBy = "lastActivityAt",
        [FromQuery] bool sortDescending = true,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var (summary, tickets) = await sender.Send(new GetSupportTicketsQuery(
            quickView, search, status, priority, categoryId, source,
            assignedAgentId, assignedTeamId, slaBreached, unreadOnly,
            includeArchived, archivedOnly, startDate, endDate, csatRating,
            sortBy, sortDescending, pageNumber, pageSize), ct);

        return Ok(ApiResponse<object>.SuccessResponse(new { summary, tickets }));
    }

    [HttpGet("tickets/{id:guid}")]
    public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct = default)
    {
        var ticket = await sender.Send(new GetSupportTicketByIdQuery(id), ct);
        return Ok(ApiResponse<SupportTicketDetailDto>.SuccessResponse(ticket));
    }

    [HttpPost("tickets")]
    public async Task<IActionResult> CreateOnBehalf([FromBody] CreateSupportTicketCommand command, CancellationToken ct = default)
    {
        var ticket = await sender.Send(command with { Source = TicketSource.PlatformAdmin }, ct);
        return Ok(ApiResponse<SupportTicketDetailDto>.SuccessResponse(ticket, "Support ticket created."));
    }

    [HttpGet("tickets/{id:guid}/messages")]
    public async Task<IActionResult> GetMessages([FromRoute] Guid id, [FromQuery] DateTime? beforeUtc = null, [FromQuery] int limit = 50, CancellationToken ct = default)
    {
        var (messages, hasMore) = await sender.Send(new GetTicketMessagesQuery(id, beforeUtc, limit), ct);
        return Ok(ApiResponse<object>.SuccessResponse(new { messages, hasMore }));
    }

    [HttpGet("tickets/{id:guid}/sync")]
    public async Task<IActionResult> SyncMessages([FromRoute] Guid id, [FromQuery] DateTime sinceUtc, CancellationToken ct = default)
    {
        var messages = await sender.Send(new SyncTicketUpdatesQuery(id, sinceUtc), ct);
        return Ok(ApiResponse<IReadOnlyList<SupportMessageDto>>.SuccessResponse(messages));
    }

    [HttpPost("tickets/{id:guid}/messages")]
    public async Task<IActionResult> SendMessage([FromRoute] Guid id, [FromBody] SendTicketMessageRequest body, CancellationToken ct = default)
    {
        var msg = await sender.Send(new SendTicketMessageCommand(
            id, body.MessageType, body.Body, body.ReplyToMessageId, body.IdempotencyKey, body.AttachmentIds), ct);
        return Ok(ApiResponse<SupportMessageDto>.SuccessResponse(msg));
    }

    [HttpPost("tickets/{id:guid}/read")]
    public async Task<IActionResult> MarkRead([FromRoute] Guid id, [FromBody] MarkReadRequest? body, CancellationToken ct = default)
    {
        await sender.Send(new MarkTicketReadCommand(id, body?.LastReadMessageId), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPatch("tickets/{id:guid}/status")]
    public async Task<IActionResult> ChangeStatus([FromRoute] Guid id, [FromBody] TransitionStatusRequest body, CancellationToken ct = default)
    {
        await sender.Send(new TransitionTicketStatusCommand(id, body.Status, body.Reason, body.ExpectedConcurrencyStamp), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPatch("tickets/{id:guid}/priority")]
    public async Task<IActionResult> ChangePriority([FromRoute] Guid id, [FromBody] ChangePriorityRequest body, CancellationToken ct = default)
    {
        await sender.Send(new ChangeTicketPriorityCommand(id, body.Priority), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPatch("tickets/{id:guid}/category")]
    public async Task<IActionResult> ChangeCategory([FromRoute] Guid id, [FromBody] ChangeCategoryRequest body, CancellationToken ct = default)
    {
        await sender.Send(new ChangeTicketCategoryCommand(id, body.CategoryId), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPost("tickets/{id:guid}/assign")]
    public async Task<IActionResult> Assign([FromRoute] Guid id, [FromBody] AssignTicketRequest body, CancellationToken ct = default)
    {
        await sender.Send(new AssignTicketCommand(id, body.AgentUserId, body.TeamId, body.ExpectedConcurrencyStamp), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPost("tickets/{id:guid}/claim")]
    public async Task<IActionResult> Claim([FromRoute] Guid id, [FromBody] ClaimTicketRequest? body, CancellationToken ct = default)
    {
        await sender.Send(new ClaimTicketCommand(id, body?.ExpectedConcurrencyStamp), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPost("tickets/{id:guid}/unassign")]
    public async Task<IActionResult> Unassign([FromRoute] Guid id, CancellationToken ct = default)
    {
        await sender.Send(new UnassignTicketCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPost("tickets/{id:guid}/escalate")]
    public async Task<IActionResult> Escalate([FromRoute] Guid id, [FromBody] EscalateTicketRequest body, CancellationToken ct = default)
    {
        await sender.Send(new EscalateTicketCommand(id, body.TargetTeamId, body.TargetAgentId, body.Reason), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPost("tickets/merge")]
    public async Task<IActionResult> Merge([FromBody] MergeTicketsCommand command, CancellationToken ct = default)
    {
        await sender.Send(command, ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPost("tickets/{id:guid}/links")]
    public async Task<IActionResult> AddLink([FromRoute] Guid id, [FromBody] AddTicketLinkRequest body, CancellationToken ct = default)
    {
        var link = await sender.Send(new LinkTicketEntityCommand(id, body.EntityType, body.EntityId, body.DisplayLabel), ct);
        return Ok(ApiResponse<SupportTicketLinkDto>.SuccessResponse(link));
    }

    [HttpPost("tickets/{id:guid}/related")]
    public async Task<IActionResult> AddRelated([FromRoute] Guid id, [FromBody] AddRelatedTicketRequest body, CancellationToken ct = default)
    {
        await sender.Send(new LinkRelatedTicketCommand(id, body.RelatedTicketId, body.RelationType ?? "Related"), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpDelete("tickets/{id:guid}/related/{relatedId:guid}")]
    public async Task<IActionResult> RemoveRelated([FromRoute] Guid id, [FromRoute] Guid relatedId, CancellationToken ct = default)
    {
        await sender.Send(new UnlinkRelatedTicketCommand(id, relatedId), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPost("tickets/{id:guid}/messages/{messageId:guid}/redact")]
    public async Task<IActionResult> RedactMessage([FromRoute] Guid id, [FromRoute] Guid messageId, [FromBody] RedactMessageRequest body, CancellationToken ct = default)
    {
        await sender.Send(new RedactTicketMessageCommand(id, messageId, body.Reason), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPost("tickets/{id:guid}/temp-access")]
    public async Task<IActionResult> RequestTempAccess([FromRoute] Guid id, [FromBody] RequestTempAccessBody body, CancellationToken ct = default)
    {
        var res = await sender.Send(new RequestTempAccessCommand(id, body.TenantId, body.RequestedScopes, body.Reason, body.DurationMinutes), ct);
        return Ok(ApiResponse<SupportTempAccessDto>.SuccessResponse(res));
    }

    [HttpGet("categories")]
    public async Task<IActionResult> GetCategories([FromQuery] bool includeInactive = true, CancellationToken ct = default)
    {
        var list = await sender.Send(new GetSupportCategoriesQuery(null, includeInactive), ct);
        return Ok(ApiResponse<IReadOnlyList<SupportCategoryDto>>.SuccessResponse(list));
    }

    [HttpPost("categories")]
    public async Task<IActionResult> SaveCategory([FromBody] SaveSupportCategoryCommand command, CancellationToken ct = default)
    {
        var cat = await sender.Send(command, ct);
        return Ok(ApiResponse<SupportCategoryDto>.SuccessResponse(cat));
    }

    [HttpDelete("categories/{id:guid}")]
    public async Task<IActionResult> DeleteCategory([FromRoute] Guid id, CancellationToken ct = default)
    {
        await sender.Send(new DeleteSupportCategoryCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpGet("teams")]
    public async Task<IActionResult> GetTeams([FromQuery] bool includeInactive = true, CancellationToken ct = default)
    {
        var list = await sender.Send(new GetSupportTeamsQuery(includeInactive), ct);
        return Ok(ApiResponse<IReadOnlyList<SupportTeamDto>>.SuccessResponse(list));
    }

    [HttpPost("teams")]
    public async Task<IActionResult> SaveTeam([FromBody] SaveSupportTeamCommand command, CancellationToken ct = default)
    {
        var id = await sender.Send(command, ct);
        return Ok(ApiResponse<Guid>.SuccessResponse(id));
    }

    [HttpGet("agents")]
    public async Task<IActionResult> GetAgents(CancellationToken ct = default)
    {
        var list = await sender.Send(new GetSupportAgentsQuery(), ct);
        return Ok(ApiResponse<IReadOnlyList<SupportAgentDto>>.SuccessResponse(list));
    }

    [HttpPut("agents/{userId}")]
    public async Task<IActionResult> UpdateAgent([FromRoute] string userId, [FromBody] UpdateSupportAgentBody body, CancellationToken ct = default)
    {
        await sender.Send(new UpdateSupportAgentCommand(userId, body.IsEligible, body.MaxActiveTickets, body.WorkingHoursJson, body.TeamIds, body.CategoryIds), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpGet("presence/me")]
    public async Task<IActionResult> GetMyPresence(CancellationToken ct = default)
    {
        var status = await sender.Send(new GetMySupportPresenceQuery(), ct);
        return Ok(ApiResponse<SupportPresenceStatus>.SuccessResponse(status));
    }

    [HttpPut("presence")]
    public async Task<IActionResult> SetPresence([FromBody] SetPresenceBody body, CancellationToken ct = default)
    {
        var status = await sender.Send(new SetSupportPresenceCommand(body.Status), ct);
        return Ok(ApiResponse<SupportPresenceStatus>.SuccessResponse(status));
    }

    [HttpGet("preferences")]
    public async Task<IActionResult> GetPreference(CancellationToken ct = default)
    {
        var pref = await sender.Send(new GetSupportAgentPreferenceQuery(), ct);
        return Ok(ApiResponse<SupportAgentPreferenceDto>.SuccessResponse(pref));
    }

    [HttpPut("preferences")]
    public async Task<IActionResult> SavePreference([FromBody] SaveSupportPreferenceCommand command, CancellationToken ct = default)
    {
        var pref = await sender.Send(command, ct);
        return Ok(ApiResponse<SupportAgentPreferenceDto>.SuccessResponse(pref));
    }

    [HttpGet("canned-responses")]
    public async Task<IActionResult> GetCannedResponses([FromQuery] Guid? categoryId = null, [FromQuery] string? search = null, CancellationToken ct = default)
    {
        var list = await sender.Send(new GetCannedResponsesQuery(categoryId, search), ct);
        return Ok(ApiResponse<IReadOnlyList<SupportCannedResponseDto>>.SuccessResponse(list));
    }

    [HttpPost("canned-responses")]
    public async Task<IActionResult> SaveCannedResponse([FromBody] SaveCannedResponseCommand command, CancellationToken ct = default)
    {
        var item = await sender.Send(command, ct);
        return Ok(ApiResponse<SupportCannedResponseDto>.SuccessResponse(item));
    }

    [HttpDelete("canned-responses/{id:guid}")]
    public async Task<IActionResult> DeleteCannedResponse([FromRoute] Guid id, CancellationToken ct = default)
    {
        await sender.Send(new DeleteCannedResponseCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpGet("saved-views")]
    public async Task<IActionResult> GetSavedViews(CancellationToken ct = default)
    {
        var list = await sender.Send(new GetSavedViewsQuery(), ct);
        return Ok(ApiResponse<IReadOnlyList<SupportSavedViewDto>>.SuccessResponse(list));
    }

    [HttpPost("saved-views")]
    public async Task<IActionResult> SaveView([FromBody] SaveSupportViewCommand command, CancellationToken ct = default)
    {
        var view = await sender.Send(command, ct);
        return Ok(ApiResponse<SupportSavedViewDto>.SuccessResponse(view));
    }

    [HttpDelete("saved-views/{id:guid}")]
    public async Task<IActionResult> DeleteView([FromRoute] Guid id, CancellationToken ct = default)
    {
        await sender.Send(new DeleteSupportViewCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings(CancellationToken ct = default)
    {
        var s = await sender.Send(new GetSupportSettingsQuery(), ct);
        return Ok(ApiResponse<SupportSettingsDto>.SuccessResponse(s));
    }

    [HttpPut("settings")]
    public async Task<IActionResult> UpdateSettings([FromBody] UpdateSupportSettingsCommand command, CancellationToken ct = default)
    {
        var s = await sender.Send(command, ct);
        return Ok(ApiResponse<SupportSettingsDto>.SuccessResponse(s));
    }

    [HttpGet("users-lookup")]
    public async Task<IActionResult> UsersLookup([FromQuery] string search = "", CancellationToken ct = default)
    {
        var list = await sender.Send(new GetSupportUsersLookupQuery(search), ct);
        return Ok(ApiResponse<IReadOnlyList<SupportUserLookupDto>>.SuccessResponse(list));
    }

    [HttpGet("reports")]
    public async Task<IActionResult> GetReports([FromQuery] string? preset = "Last30Days", [FromQuery] DateOnly? startDate = null, [FromQuery] DateOnly? endDate = null, CancellationToken ct = default)
    {
        var report = await sender.Send(new GetSupportReportQuery(preset, startDate, endDate), ct);
        return Ok(ApiResponse<SupportReportDto>.SuccessResponse(report));
    }
}

[Route("api/support")]
[ApiController]
[Authorize]
public sealed class SupportClientController(
    ISender sender,
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    ISupportAttachmentStorage attachmentStorage) : ControllerBase
{
    // ── Attachments (Authenticated & Access-Validated) ──────────────────────

    [HttpPost("tickets/{ticketId:guid}/attachments")]
    [RequestSizeLimit(55 * 1024 * 1024)]
    public async Task<IActionResult> UploadAttachment([FromRoute] Guid ticketId, IFormFile file, CancellationToken ct = default)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(context, currentUserService, permissionService, ct);
        var userId = currentUserService.UserId!;

        var ticket = await context.SupportTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw AppException.NotFound("Support ticket not found.");

        var isTenantMember = ticket.TenantId.HasValue && await context.TenantMembers
            .AsNoTracking()
            .AnyAsync(m => m.TenantId == ticket.TenantId.Value && m.UserId == userId && m.IsActive, ct);

        if (!SupportAuthorizationHelper.CanViewTicket(ticket, userId, isAdmin, perms, isTenantMember))
        {
            throw AppException.Forbidden("You do not have access to upload attachments to this ticket.");
        }

        if (file == null || file.Length == 0)
        {
            throw AppException.Validation("Attachment file is required.");
        }

        var settings = await context.SupportSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? SupportSettings.CreateDefault();
        await using var stream = file.OpenReadStream();
        var saved = await attachmentStorage.SaveAsync(stream, file.FileName, file.ContentType, settings, ct);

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

        return Ok(ApiResponse<SupportAttachmentDto>.SuccessResponse(new SupportAttachmentDto(
            attachment.Id, attachment.OriginalFileName, attachment.ContentType, attachment.AttachmentType,
            attachment.SizeBytes, attachment.IsRedacted, attachment.IsExpired, attachment.CreatedAtUtc)));
    }

    [HttpGet("attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadAttachment([FromRoute] Guid attachmentId, CancellationToken ct = default)
    {
        var (isAdmin, perms, _) = await SupportAuthorizationHelper.ResolveUserAsync(context, currentUserService, permissionService, ct);
        var userId = currentUserService.UserId!;

        var att = await context.SupportTicketAttachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == attachmentId, ct)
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

        return File(stream, att.ContentType, att.OriginalFileName);
    }

    // ── Authenticated Customer APIs ─────────────────────────────────────────

    [HttpGet("customer/categories")]
    public async Task<IActionResult> GetCustomerCategories(CancellationToken ct = default)
    {
        var cats = await sender.Send(new GetSupportCategoriesQuery(TicketSource.MobileApp, false), ct);
        return Ok(ApiResponse<IReadOnlyList<SupportCategoryDto>>.SuccessResponse(cats));
    }

    [HttpGet("customer/tickets")]
    public async Task<IActionResult> GetCustomerTickets([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var result = await sender.Send(new GetMyCustomerTicketsQuery(pageNumber, pageSize), ct);
        return Ok(ApiResponse<IReadOnlyList<SupportTicketListItemDto>>.PagedSuccess(result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpPost("customer/tickets")]
    public async Task<IActionResult> CreateCustomerTicket([FromBody] CreateClientTicketRequest body, CancellationToken ct = default)
    {
        var ticket = await sender.Send(new CreateSupportTicketCommand(
            body.Subject, body.Description, body.CategoryId, TicketSource.MobileApp), ct);
        return Ok(ApiResponse<SupportTicketDetailDto>.SuccessResponse(ticket));
    }

    [HttpGet("customer/tickets/{id:guid}")]
    public async Task<IActionResult> GetCustomerTicket([FromRoute] Guid id, CancellationToken ct = default)
    {
        var ticket = await sender.Send(new GetSupportTicketByIdQuery(id), ct);
        return Ok(ApiResponse<SupportTicketDetailDto>.SuccessResponse(ticket));
    }

    [HttpGet("customer/tickets/{id:guid}/messages")]
    public async Task<IActionResult> GetCustomerMessages([FromRoute] Guid id, [FromQuery] DateTime? beforeUtc = null, [FromQuery] int limit = 50, CancellationToken ct = default)
    {
        var (messages, hasMore) = await sender.Send(new GetTicketMessagesQuery(id, beforeUtc, limit), ct);
        return Ok(ApiResponse<object>.SuccessResponse(new { messages, hasMore }));
    }

    [HttpGet("customer/tickets/{id:guid}/sync")]
    public async Task<IActionResult> SyncCustomerMessages([FromRoute] Guid id, [FromQuery] DateTime sinceUtc, CancellationToken ct = default)
    {
        var messages = await sender.Send(new SyncTicketUpdatesQuery(id, sinceUtc), ct);
        return Ok(ApiResponse<IReadOnlyList<SupportMessageDto>>.SuccessResponse(messages));
    }

    [HttpPost("customer/tickets/{id:guid}/messages")]
    public async Task<IActionResult> SendCustomerReply([FromRoute] Guid id, [FromBody] SendCustomerReplyRequest body, CancellationToken ct = default)
    {
        var msg = await sender.Send(new SendTicketMessageCommand(
            id, TicketMessageType.PublicReply, body.Body, body.ReplyToMessageId, body.IdempotencyKey, body.AttachmentIds), ct);
        return Ok(ApiResponse<SupportMessageDto>.SuccessResponse(msg));
    }

    [HttpPost("customer/tickets/{id:guid}/confirm-resolution")]
    public async Task<IActionResult> ConfirmResolution([FromRoute] Guid id, CancellationToken ct = default)
    {
        await sender.Send(new TransitionTicketStatusCommand(id, TicketStatus.Closed, "Customer confirmed resolution."), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPost("customer/tickets/{id:guid}/reopen")]
    public async Task<IActionResult> ReopenTicket([FromRoute] Guid id, [FromBody] ReopenTicketRequest? body, CancellationToken ct = default)
    {
        await sender.Send(new TransitionTicketStatusCommand(id, TicketStatus.Reopened, body?.Reason ?? "Customer reopened ticket."), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPost("customer/tickets/{id:guid}/csat")]
    public async Task<IActionResult> SubmitCsat([FromRoute] Guid id, [FromBody] SubmitCsatRequest body, CancellationToken ct = default)
    {
        var res = await sender.Send(new SubmitTicketCsatCommand(id, body.Rating, body.Comment), ct);
        return Ok(ApiResponse<SupportCsatDto>.SuccessResponse(res));
    }

    [HttpGet("customer/suggestions")]
    public async Task<IActionResult> GetSuggestions([FromQuery] string subject, CancellationToken ct = default)
    {
        var list = await sender.Send(new GetDuplicateTicketSuggestionsQuery(subject), ct);
        return Ok(ApiResponse<IReadOnlyList<SupportTicketListItemDto>>.SuccessResponse(list));
    }

    // ── Authenticated Business APIs ─────────────────────────────────────────

    [HttpGet("business/categories")]
    public async Task<IActionResult> GetBusinessCategories(CancellationToken ct = default)
    {
        var cats = await sender.Send(new GetSupportCategoriesQuery(TicketSource.BusinessDashboard, false), ct);
        return Ok(ApiResponse<IReadOnlyList<SupportCategoryDto>>.SuccessResponse(cats));
    }

    [HttpGet("business/tenants/{tenantId:guid}/tickets")]
    public async Task<IActionResult> GetBusinessTickets([FromRoute] Guid tenantId, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var result = await sender.Send(new GetMyBusinessTicketsQuery(tenantId, pageNumber, pageSize), ct);
        return Ok(ApiResponse<IReadOnlyList<SupportTicketListItemDto>>.PagedSuccess(result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpPost("business/tickets")]
    public async Task<IActionResult> CreateBusinessTicket([FromBody] CreateBusinessTicketRequest body, CancellationToken ct = default)
    {
        var ticket = await sender.Send(new CreateSupportTicketCommand(
            body.Subject, body.Description, body.CategoryId, TicketSource.BusinessDashboard,
            TenantId: body.TenantId, BranchId: body.BranchId), ct);
        return Ok(ApiResponse<SupportTicketDetailDto>.SuccessResponse(ticket));
    }

    [HttpPost("temp-access/{requestId:guid}/decide")]
    public async Task<IActionResult> DecideTempAccess([FromRoute] Guid requestId, [FromBody] DecideTempAccessBody body, CancellationToken ct = default)
    {
        await sender.Send(new DecideTempAccessCommand(requestId, body.Approve, body.Note), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPost("temp-access/{requestId:guid}/revoke")]
    public async Task<IActionResult> RevokeTempAccess([FromRoute] Guid requestId, [FromBody] RevokeTempAccessBody? body, CancellationToken ct = default)
    {
        await sender.Send(new RevokeTempAccessCommand(requestId, body?.Reason), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }
}

public sealed record SendTicketMessageRequest(TicketMessageType MessageType, string Body, Guid? ReplyToMessageId = null, string? IdempotencyKey = null, IReadOnlyList<Guid>? AttachmentIds = null);
public sealed record MarkReadRequest(Guid? LastReadMessageId);
public sealed record TransitionStatusRequest(TicketStatus Status, string? Reason = null, string? ExpectedConcurrencyStamp = null);
public sealed record ChangePriorityRequest(TicketPriority Priority);
public sealed record ChangeCategoryRequest(Guid CategoryId);
public sealed record AssignTicketRequest(string? AgentUserId, Guid? TeamId, string? ExpectedConcurrencyStamp = null);
public sealed record ClaimTicketRequest(string? ExpectedConcurrencyStamp = null);
public sealed record EscalateTicketRequest(Guid TargetTeamId, string? TargetAgentId, string Reason);
public sealed record AddTicketLinkRequest(TicketLinkEntityType EntityType, string EntityId, string DisplayLabel);
public sealed record AddRelatedTicketRequest(Guid RelatedTicketId, string? RelationType = null);
public sealed record RedactMessageRequest(string Reason);
public sealed record RequestTempAccessBody(Guid TenantId, string RequestedScopes, string Reason, int DurationMinutes);
public sealed record UpdateSupportAgentBody(bool IsEligible, int MaxActiveTickets, string? WorkingHoursJson, IReadOnlyList<Guid> TeamIds, IReadOnlyList<Guid> CategoryIds);
public sealed record SetPresenceBody(SupportPresenceStatus Status);
public sealed record CreateClientTicketRequest(string Subject, string Description, Guid CategoryId);
public sealed record CreateBusinessTicketRequest(Guid TenantId, Guid? BranchId, string Subject, string Description, Guid CategoryId);
public sealed record SendCustomerReplyRequest(string Body, Guid? ReplyToMessageId = null, string? IdempotencyKey = null, IReadOnlyList<Guid>? AttachmentIds = null);
public sealed record ReopenTicketRequest(string? Reason = null);
public sealed record SubmitCsatRequest(int Rating, string? Comment = null);
public sealed record DecideTempAccessBody(bool Approve, string? Note = null);
public sealed record RevokeTempAccessBody(string? Reason = null);
