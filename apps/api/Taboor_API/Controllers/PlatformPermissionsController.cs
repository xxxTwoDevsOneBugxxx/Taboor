using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Application.Features.Roles.Queries.GetAvailablePermissions;
using Taboor_Application.Features.Roles.Queries.GetMyEffectivePermissions;

namespace Taboor_API.Controllers;

/// <summary>
/// Platform-scoped endpoints for retrieving localized permission metadata
/// and the authenticated user's effective platform permissions.
/// </summary>
[Route("api/platform/permissions")]
[ApiController]
[Authorize]
public class PlatformPermissionsController(ISender sender) : ControllerBase
{
    /// <summary>
    /// Returns the localized flat list of supported platform permissions based on Accept-Language.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = Permissions.Roles.View)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetAll(CancellationToken ct = default)
    {
        Response.Headers.Vary = "Accept-Language";
        var permissions = await sender.Send(new GetAvailablePermissionsQuery(), ct);
        return Ok(ApiResponse<IReadOnlyList<PermissionItemDto>>.SuccessResponse(permissions));
    }

    /// <summary>
    /// Returns the localized permission catalog grouped by functional module.
    /// </summary>
    [HttpGet("grouped")]
    [Authorize(Policy = Permissions.Roles.View)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetGrouped(CancellationToken ct = default)
    {
        Response.Headers.Vary = "Accept-Language";
        var groups = await sender.Send(new GetGroupedPermissionsQuery(), ct);
        return Ok(ApiResponse<IReadOnlyList<PermissionGroupDto>>.SuccessResponse(groups));
    }

    /// <summary>
    /// Returns the currently authenticated user's effective platform permissions.
    /// Non-platform users (e.g., Business tenants, Customers) receive an empty list.
    /// </summary>
    [HttpGet("me")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetMyPermissions(CancellationToken ct = default)
    {
        var permissions = await sender.Send(new GetMyEffectivePermissionsQuery(), ct);
        return Ok(ApiResponse<IReadOnlyList<string>>.SuccessResponse(permissions));
    }
}
