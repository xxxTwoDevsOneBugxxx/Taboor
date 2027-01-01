using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Features.Notifications;

namespace Taboor_API.Controllers;

[Route("api/notifications")]
[ApiController]
[Authorize]
public sealed class NotificationsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetMyNotifications(
        [FromQuery] bool unreadOnly = false,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var (unreadCount, items) = await sender.Send(new GetMyNotificationsQuery(unreadOnly, pageNumber, pageSize), ct);
        return Ok(ApiResponse<object>.SuccessResponse(new { unreadCount, items }));
    }

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> MarkRead([FromRoute] Guid id, CancellationToken ct = default)
    {
        await sender.Send(new MarkNotificationReadCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null));
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct = default)
    {
        var count = await sender.Send(new MarkAllNotificationsReadCommand(), ct);
        return Ok(ApiResponse<int>.SuccessResponse(count));
    }

    [HttpGet("preferences")]
    public async Task<IActionResult> GetPreferences(CancellationToken ct = default)
    {
        var prefs = await sender.Send(new GetNotificationPreferencesQuery(), ct);
        return Ok(ApiResponse<IReadOnlyList<NotificationPreferenceDto>>.SuccessResponse(prefs));
    }

    [HttpPut("preferences")]
    public async Task<IActionResult> UpdatePreference([FromBody] UpdateNotificationPreferenceCommand command, CancellationToken ct = default)
    {
        var pref = await sender.Send(command, ct);
        return Ok(ApiResponse<NotificationPreferenceDto>.SuccessResponse(pref));
    }
}
