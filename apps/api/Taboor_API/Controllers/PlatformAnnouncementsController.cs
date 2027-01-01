using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.Announcements;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities.Settings;

namespace Taboor_API.Controllers;

[Route("api/platform/settings/announcements")]
[ApiController]
[Authorize(Policy = Permissions.Settings.Announcements.View)]
public class PlatformAnnouncementsController(
    IAnnouncementService announcementService,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetList(
        [FromQuery] AnnouncementStatus? status = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await announcementService.GetListAsync(status, pageNumber, pageSize, ct);
        return Ok(ApiResponse<PagedResult<AnnouncementSummaryDto>>.SuccessResponse(result));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct = default)
    {
        var canViewDeliveries = currentUserService.UserId is { } uid &&
            await permissionService.HasPermissionAsync(uid, Permissions.Settings.Announcements.ViewDeliveries, ct);
        var result = await announcementService.GetByIdAsync(id, canViewDeliveries, ct);
        return Ok(ApiResponse<AnnouncementDetailDto>.SuccessResponse(result));
    }

    [HttpPost("estimate")]
    public async Task<IActionResult> Estimate(
        [FromBody] EstimateAnnouncementAudienceRequest request,
        CancellationToken ct = default)
    {
        var result = await announcementService.EstimateAudienceAsync(request, ct);
        return Ok(ApiResponse<AnnouncementAudienceEstimateDto>.SuccessResponse(result));
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Settings.Announcements.Manage)]
    public async Task<IActionResult> CreateDraft(
        [FromBody] UpsertAnnouncementRequest request,
        CancellationToken ct = default)
    {
        var result = await announcementService.CreateDraftAsync(
            request, currentUserService.UserId, User.Identity?.Name, ct);
        return Ok(ApiResponse<AnnouncementDetailDto>.SuccessResponse(result));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Permissions.Settings.Announcements.Manage)]
    public async Task<IActionResult> UpdateDraft(
        [FromRoute] Guid id,
        [FromBody] UpsertAnnouncementRequest request,
        CancellationToken ct = default)
    {
        var result = await announcementService.UpdateDraftAsync(
            id, request, currentUserService.UserId, User.Identity?.Name, ct);
        return Ok(ApiResponse<AnnouncementDetailDto>.SuccessResponse(result));
    }

    [HttpPost("{id:guid}/publish")]
    [Authorize(Policy = Permissions.Settings.Announcements.Publish)]
    public async Task<IActionResult> Publish(
        [FromRoute] Guid id,
        [FromBody] AnnouncementActionRequest request,
        CancellationToken ct = default)
    {
        var result = await announcementService.PublishNowAsync(
            id, request.ExpectedConcurrencyStamp, currentUserService.UserId, User.Identity?.Name, ct);
        return Ok(ApiResponse<AnnouncementDetailDto>.SuccessResponse(result));
    }

    [HttpPost("{id:guid}/schedule")]
    [Authorize(Policy = Permissions.Settings.Announcements.Schedule)]
    public async Task<IActionResult> Schedule(
        [FromRoute] Guid id,
        [FromBody] ScheduleAnnouncementRequest request,
        CancellationToken ct = default)
    {
        var result = await announcementService.ScheduleAsync(
            id, request, currentUserService.UserId, User.Identity?.Name, ct);
        return Ok(ApiResponse<AnnouncementDetailDto>.SuccessResponse(result));
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = Permissions.Settings.Announcements.Schedule)]
    public async Task<IActionResult> Cancel(
        [FromRoute] Guid id,
        [FromBody] AnnouncementActionRequest request,
        CancellationToken ct = default)
    {
        var result = await announcementService.CancelAsync(
            id, request.ExpectedConcurrencyStamp, currentUserService.UserId, User.Identity?.Name, ct);
        return Ok(ApiResponse<AnnouncementDetailDto>.SuccessResponse(result));
    }
}
