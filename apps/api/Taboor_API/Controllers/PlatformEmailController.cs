using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.Email;
using Taboor_Domain.Entities.Settings;

namespace Taboor_API.Controllers;

public sealed record SaveEmailTemplateDraftBody(
    string? SubjectEn,
    string? HtmlEn,
    string? VisualBlocksEnJson,
    string? SubjectAr,
    string? HtmlAr,
    string? VisualBlocksArJson,
    string? ExpectedConcurrencyStamp);

public sealed record PublishEmailTemplateBody(
    string ExpectedDraftConcurrencyStamp,
    string? PublicationNote);

public sealed record RestoreEmailTemplateVersionBody(
    string? ExpectedDraftConcurrencyStamp);

public sealed record ActivateBundledDefaultBody(
    string? ExpectedTemplateConcurrencyStamp,
    string? Reason);

public sealed record PreviewEmailTemplateBody(
    string Language,
    string SourceMode,
    string? DraftSubject,
    string? DraftHtml);

public sealed record SendTestEmailBody(
    string RecipientEmail,
    string Language,
    string SourceMode,
    string? DraftSubject,
    string? DraftHtml);

[Route("api/platform/settings/email")]
[ApiController]
[Authorize(Policy = Permissions.Settings.View)]
public sealed class PlatformEmailController(ISender sender) : ControllerBase
{
    [HttpGet("status")]
    [Authorize(Policy = Permissions.Settings.Email.View)]
    public async Task<IActionResult> GetStatus(CancellationToken ct = default)
    {
        var result = await sender.Send(new GetEmailServiceStatusQuery(), ct);
        return Ok(ApiResponse<EmailServiceStatusDto>.SuccessResponse(result));
    }

    [HttpPost("test-connection")]
    [Authorize(Policy = Permissions.Settings.Email.TestConnection)]
    public async Task<IActionResult> TestConnection(CancellationToken ct = default)
    {
        var result = await sender.Send(new TestEmailConnectionCommand(), ct);
        return Ok(ApiResponse<EmailConnectionTestResultDto>.SuccessResponse(result));
    }

    [HttpGet("templates")]
    [Authorize(Policy = Permissions.Settings.Email.ViewTemplates)]
    public async Task<IActionResult> GetTemplates(CancellationToken ct = default)
    {
        var result = await sender.Send(new GetEmailTemplatesCatalogQuery(), ct);
        return Ok(ApiResponse<IReadOnlyList<EmailTemplateCatalogItemDto>>.SuccessResponse(result));
    }

    [HttpGet("templates/{templateKey}")]
    [Authorize(Policy = Permissions.Settings.Email.ViewTemplates)]
    public async Task<IActionResult> GetTemplateDetail([FromRoute] string templateKey, CancellationToken ct = default)
    {
        var result = await sender.Send(new GetEmailTemplateDetailQuery(templateKey), ct);
        return Ok(ApiResponse<EmailTemplateDetailDto>.SuccessResponse(result));
    }

    [HttpPut("templates/{templateKey}/draft")]
    [Authorize(Policy = Permissions.Settings.Email.EditTemplates)]
    public async Task<IActionResult> SaveDraft(
        [FromRoute] string templateKey,
        [FromBody] SaveEmailTemplateDraftBody body,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new SaveEmailTemplateDraftCommand(
            templateKey,
            body.SubjectEn,
            body.HtmlEn,
            body.VisualBlocksEnJson,
            body.SubjectAr,
            body.HtmlAr,
            body.VisualBlocksArJson,
            body.ExpectedConcurrencyStamp), ct);
        return Ok(ApiResponse<EmailTemplateDetailDto>.SuccessResponse(result));
    }

    [HttpPost("templates/{templateKey}/publish")]
    [Authorize(Policy = Permissions.Settings.Email.PublishTemplates)]
    public async Task<IActionResult> Publish(
        [FromRoute] string templateKey,
        [FromBody] PublishEmailTemplateBody body,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new PublishEmailTemplateCommand(
            templateKey,
            body.ExpectedDraftConcurrencyStamp,
            body.PublicationNote), ct);
        return Ok(ApiResponse<EmailTemplateDetailDto>.SuccessResponse(result));
    }

    [HttpGet("templates/{templateKey}/versions")]
    [Authorize(Policy = Permissions.Settings.Email.ViewTemplateHistory)]
    public async Task<IActionResult> GetVersions([FromRoute] string templateKey, CancellationToken ct = default)
    {
        var result = await sender.Send(new GetEmailTemplateHistoryQuery(templateKey), ct);
        return Ok(ApiResponse<IReadOnlyList<EmailTemplateVersionSummaryDto>>.SuccessResponse(result));
    }

    [HttpGet("templates/{templateKey}/versions/{versionId:guid}")]
    [Authorize(Policy = Permissions.Settings.Email.ViewTemplateHistory)]
    public async Task<IActionResult> GetVersionDetail(
        [FromRoute] string templateKey,
        [FromRoute] Guid versionId,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetEmailTemplateVersionDetailQuery(templateKey, versionId), ct);
        return Ok(ApiResponse<EmailTemplateVersionDetailDto>.SuccessResponse(result));
    }

    [HttpPost("templates/{templateKey}/versions/{versionId:guid}/restore-draft")]
    [Authorize(Policy = Permissions.Settings.Email.RestoreTemplateVersion)]
    public async Task<IActionResult> RestoreVersionToDraft(
        [FromRoute] string templateKey,
        [FromRoute] Guid versionId,
        [FromBody] RestoreEmailTemplateVersionBody body,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new RestoreEmailTemplateVersionCommand(
            templateKey,
            versionId,
            body.ExpectedDraftConcurrencyStamp), ct);
        return Ok(ApiResponse<EmailTemplateDetailDto>.SuccessResponse(result));
    }

    [HttpPost("templates/{templateKey}/restore-default-draft")]
    [Authorize(Policy = Permissions.Settings.Email.EditTemplates)]
    public async Task<IActionResult> RestoreDefaultToDraft(
        [FromRoute] string templateKey,
        [FromBody] RestoreEmailTemplateVersionBody body,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new RestoreEmailTemplateDefaultToDraftCommand(
            templateKey,
            body.ExpectedDraftConcurrencyStamp), ct);
        return Ok(ApiResponse<EmailTemplateDetailDto>.SuccessResponse(result));
    }

    [HttpPost("templates/{templateKey}/activate-default")]
    [Authorize(Policy = Permissions.Settings.Email.RestoreDefaults)]
    public async Task<IActionResult> ActivateBundledDefault(
        [FromRoute] string templateKey,
        [FromBody] ActivateBundledDefaultBody body,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ActivateEmailTemplateBundledDefaultCommand(
            templateKey,
            body.ExpectedTemplateConcurrencyStamp,
            body.Reason), ct);
        return Ok(ApiResponse<EmailTemplateDetailDto>.SuccessResponse(result));
    }

    [HttpPost("templates/{templateKey}/preview")]
    [Authorize(Policy = Permissions.Settings.Email.ViewTemplates)]
    public async Task<IActionResult> Preview(
        [FromRoute] string templateKey,
        [FromBody] PreviewEmailTemplateBody body,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new PreviewEmailTemplateCommand(
            templateKey,
            body.Language,
            body.SourceMode,
            body.DraftSubject,
            body.DraftHtml), ct);
        return Ok(ApiResponse<EmailTemplatePreviewDto>.SuccessResponse(result));
    }

    [HttpPost("templates/{templateKey}/send-test")]
    [Authorize(Policy = Permissions.Settings.Email.SendTest)]
    public async Task<IActionResult> SendTest(
        [FromRoute] string templateKey,
        [FromBody] SendTestEmailBody body,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new SendTestEmailCommand(
            templateKey,
            body.RecipientEmail,
            body.Language,
            body.SourceMode,
            body.DraftSubject,
            body.DraftHtml), ct);
        return Ok(ApiResponse<EmailDeliveryLogItemDto>.SuccessResponse(result));
    }

    [HttpGet("delivery-logs")]
    [Authorize(Policy = Permissions.Settings.Email.ViewDeliveryLogs)]
    public async Task<IActionResult> GetDeliveryLogs(
        [FromQuery] string? templateKey = null,
        [FromQuery] string? language = null,
        [FromQuery] EmailDeliveryStatus? status = null,
        [FromQuery] bool? isTest = null,
        [FromQuery] bool? usedFallback = null,
        [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? toUtc = null,
        [FromQuery] string? search = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetEmailDeliveryLogsQuery(
            templateKey,
            language,
            status,
            isTest,
            usedFallback,
            fromUtc,
            toUtc,
            search,
            pageNumber,
            pageSize), ct);
        return Ok(ApiResponse<EmailDeliveryLogsPageDto>.SuccessResponse(result));
    }
}
