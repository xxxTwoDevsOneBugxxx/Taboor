using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.Legal;
using Taboor_Domain.Entities.Settings;

namespace Taboor_API.Controllers;

[Route("api/platform/settings/legal")]
[ApiController]
[Authorize(Policy = Permissions.Settings.Legal.View)]
public class PlatformLegalController(
    ILegalDocumentsService legalService,
    ICurrentUserService currentUserService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken ct = default)
    {
        var result = await legalService.GetAllSummariesAsync(ct);
        return Ok(ApiResponse<IReadOnlyList<LegalDocumentSummaryDto>>.SuccessResponse(result));
    }

    [HttpGet("{category}")]
    public async Task<IActionResult> GetDetail([FromRoute] LegalDocumentCategory category, CancellationToken ct = default)
    {
        var result = await legalService.GetDetailAsync(category, ct);
        return Ok(ApiResponse<LegalDocumentDetailDto>.SuccessResponse(result));
    }

    [HttpPut("{category}/draft")]
    [Authorize(Policy = Permissions.Settings.Legal.Manage)]
    public async Task<IActionResult> SaveDraft(
        [FromRoute] LegalDocumentCategory category,
        [FromBody] SaveLegalDraftRequest request,
        CancellationToken ct = default)
    {
        var result = await legalService.SaveDraftAsync(
            category, request, currentUserService.UserId, User.Identity?.Name, ct);
        return Ok(ApiResponse<LegalDocumentDetailDto>.SuccessResponse(result));
    }

    [HttpPost("{category}/publish")]
    [Authorize(Policy = Permissions.Settings.Legal.Publish)]
    public async Task<IActionResult> Publish(
        [FromRoute] LegalDocumentCategory category,
        [FromBody] PublishLegalDocumentRequest request,
        CancellationToken ct = default)
    {
        var result = await legalService.PublishAsync(
            category, request.ExpectedConcurrencyStamp, currentUserService.UserId, User.Identity?.Name, ct);
        return Ok(ApiResponse<LegalDocumentDetailDto>.SuccessResponse(result));
    }

    [HttpGet("{category}/versions")]
    [Authorize(Policy = Permissions.Settings.Legal.ViewHistory)]
    public async Task<IActionResult> GetHistory([FromRoute] LegalDocumentCategory category, CancellationToken ct = default)
    {
        var result = await legalService.GetHistoryAsync(category, ct);
        return Ok(ApiResponse<IReadOnlyList<LegalDocumentVersionDto>>.SuccessResponse(result));
    }

    [HttpPost("{category}/versions/{versionId:guid}/restore-draft")]
    [Authorize(Policy = Permissions.Settings.Legal.RestoreVersion)]
    public async Task<IActionResult> RestoreVersion(
        [FromRoute] LegalDocumentCategory category,
        [FromRoute] Guid versionId,
        [FromBody] PublishLegalDocumentRequest request,
        CancellationToken ct = default)
    {
        var result = await legalService.RestoreVersionToDraftAsync(
            category, versionId, request.ExpectedConcurrencyStamp, currentUserService.UserId, User.Identity?.Name, ct);
        return Ok(ApiResponse<LegalDocumentDetailDto>.SuccessResponse(result));
    }
}

[Route("api/public/legal")]
[ApiController]
[AllowAnonymous]
public class PublicLegalController(ILegalDocumentsService legalService) : ControllerBase
{
    [HttpGet("{categoryOrSlug}")]
    public async Task<IActionResult> GetPublished([FromRoute] string categoryOrSlug, CancellationToken ct = default)
    {
        var result = await legalService.GetPublicDocumentAsync(categoryOrSlug, ct);
        return Ok(ApiResponse<PublicLegalDocumentDto>.SuccessResponse(result));
    }
}

[Route("api/legal")]
[ApiController]
[Authorize]
public class LegalAcceptanceController(
    ILegalDocumentsService legalService,
    ICurrentUserService currentUserService) : ControllerBase
{
    [HttpPost("{categoryOrSlug}/accept")]
    public async Task<IActionResult> Accept(
        [FromRoute] string categoryOrSlug,
        [FromBody] RecordLegalAcceptanceRequest? request,
        CancellationToken ct = default)
    {
        var userId = currentUserService.UserId ?? throw AppException.Unauthorized("Authentication is required.");
        var result = await legalService.RecordAcceptanceAsync(categoryOrSlug, userId, request?.Source, ct);
        return Ok(ApiResponse<LegalAcceptanceDto>.SuccessResponse(result));
    }
}
