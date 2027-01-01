using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Commands.RecordIntentionalView;
using Taboor_Application.Features.History.DTOs;
using Taboor_Application.Features.History.Queries.GetHistory;
using Taboor_Application.Features.History.Queries.GetHistoryById;
using Taboor_Application.Features.History.Queries.GetHistoryFilters;
using Taboor_Application.Features.History.Queries.GetHistorySummary;
using Taboor_Application.Features.History.Queries.SearchHistoryActors;

namespace Taboor_API.Controllers;

[Route("api/platform/history")]
[ApiController]
[Authorize]
public class HistoryController(ISender sender) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = Permissions.History.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search = null,
        [FromQuery] string? moduleKey = null,
        [FromQuery] string? actionKey = null,
        [FromQuery] string? actorUserId = null,
        [FromQuery] string? datePreset = null,
        [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? toUtc = null,
        [FromQuery] int tzOffsetMinutes = 0,
        [FromQuery] bool? viewsOnly = null,
        [FromQuery] string sortBy = "createdAt",
        [FromQuery] string sortDirection = "desc",
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetHistoryQuery(
            search,
            moduleKey,
            actionKey,
            actorUserId,
            datePreset,
            fromUtc,
            toUtc,
            tzOffsetMinutes,
            viewsOnly,
            sortBy,
            sortDirection,
            pageNumber,
            pageSize), ct);

        return Ok(ApiResponse<HistoryPagedResponseDto>.SuccessResponse(result));
    }

    [HttpGet("summary")]
    [Authorize(Policy = Permissions.History.View)]
    public async Task<IActionResult> GetSummary(
        [FromQuery] int tzOffsetMinutes = 0,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetHistorySummaryQuery(tzOffsetMinutes), ct);
        return Ok(ApiResponse<HistorySummaryDto>.SuccessResponse(result));
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = Permissions.History.View)]
    public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct = default)
    {
        var result = await sender.Send(new GetHistoryByIdQuery(id), ct);
        return Ok(ApiResponse<HistoryDetailDto>.SuccessResponse(result));
    }

    [HttpGet("filters")]
    [Authorize(Policy = Permissions.History.View)]
    public async Task<IActionResult> GetFilters(CancellationToken ct = default)
    {
        var result = await sender.Send(new GetHistoryFiltersQuery(), ct);
        return Ok(ApiResponse<HistoryFiltersDto>.SuccessResponse(result));
    }

    [HttpGet("actors")]
    [Authorize(Policy = Permissions.History.View)]
    public async Task<IActionResult> SearchActors([FromQuery] string? search = null, CancellationToken ct = default)
    {
        var result = await sender.Send(new SearchHistoryActorsQuery(search), ct);
        return Ok(ApiResponse<IReadOnlyList<HistoryActorOptionDto>>.SuccessResponse(result));
    }

    [HttpPost("views")]
    public async Task<IActionResult> RecordView([FromBody] RecordHistoryViewRequest request, CancellationToken ct = default)
    {
        var recorded = await sender.Send(new RecordIntentionalViewCommand(
            request.ModuleKey,
            request.EntityType,
            request.EntityId,
            request.ResourceName,
            request.InteractionId,
            request.TargetUserId,
            request.TenantId), ct);

        return Ok(ApiResponse<object>.SuccessResponse(new { recorded }));
    }
}
