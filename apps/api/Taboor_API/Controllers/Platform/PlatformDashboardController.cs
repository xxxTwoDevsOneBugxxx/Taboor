using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.PlatformDashboard.DTOs;
using Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardActions;
using Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardActivity;
using Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardHealth;
using Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardSummary;
using Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardTrends;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/dashboard")]
[ApiController]
[Authorize(Policy = Permissions.Dashboard.View)]
public sealed class PlatformDashboardController(ISender sender) : ControllerBase
{
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] string? period = null,
        [FromQuery] string? environment = null,
        [FromQuery] string? currency = null,
        [FromQuery] string? interactionId = null,
        [FromQuery] string? previousEnvironment = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetPlatformDashboardSummaryQuery(period, environment, currency, interactionId, previousEnvironment),
            ct);
        return Ok(ApiResponse<PlatformDashboardSummaryDto>.SuccessResponse(result));
    }

    [HttpGet("actions")]
    public async Task<IActionResult> GetActions(
        [FromQuery] string? environment = null,
        [FromQuery] string? currency = null,
        [FromQuery] int limit = 10,
        [FromQuery] string? interactionId = null,
        [FromQuery] string? previousEnvironment = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetPlatformDashboardActionsQuery(environment, currency, limit, interactionId, previousEnvironment),
            ct);
        return Ok(ApiResponse<PlatformDashboardActionsDto>.SuccessResponse(result));
    }

    [HttpGet("trends")]
    public async Task<IActionResult> GetTrends(
        [FromQuery] string? period = null,
        [FromQuery] string? environment = null,
        [FromQuery] string? currency = null,
        [FromQuery] string? interactionId = null,
        [FromQuery] string? previousEnvironment = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetPlatformDashboardTrendsQuery(period, environment, currency, interactionId, previousEnvironment),
            ct);
        return Ok(ApiResponse<PlatformDashboardTrendsDto>.SuccessResponse(result));
    }

    [HttpGet("activity")]
    public async Task<IActionResult> GetActivity(
        [FromQuery] int limit = 5,
        [FromQuery] string? environment = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetPlatformDashboardActivityQuery(limit, environment),
            ct);
        return Ok(ApiResponse<PlatformDashboardActivityDto>.SuccessResponse(result));
    }

    [HttpGet("health")]
    public async Task<IActionResult> GetHealth(CancellationToken ct = default)
    {
        var result = await sender.Send(new GetPlatformDashboardHealthQuery(), ct);
        return Ok(ApiResponse<PlatformDashboardHealthDto>.SuccessResponse(result));
    }
}
