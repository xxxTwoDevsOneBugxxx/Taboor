using System.Net;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Roles.Commands.ActivateRole;
using Taboor_Application.Features.Roles.Commands.CreateRole;
using Taboor_Application.Features.Roles.Commands.DeactivateRole;
using Taboor_Application.Features.Roles.Commands.DeleteRole;
using Taboor_Application.Features.Roles.Commands.UpdateRole;
using Taboor_Application.Features.Roles.Commands.UpdateRolePermissions;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Application.Features.Roles.Queries.GetPlatformRoleById;
using Taboor_Application.Features.Roles.Queries.GetPlatformRoles;
using Taboor_Application.Features.Roles.Queries.GetRoleActivity;
using Taboor_Application.Features.Roles.Queries.GetRoleAssignedUsers;
using Taboor_Application.Features.Roles.Queries.GetRolePermissions;
using Taboor_Application.Features.Roles.Queries.GetRolesSummary;
using Taboor_Application.Features.Roles.Requests;

namespace Taboor_API.Controllers;

/// <summary>
/// Platform-scoped endpoints for managing platform roles, lifecycle states, and permission claims.
/// </summary>
[Route("api/platform/roles")]
[ApiController]
[Authorize]
public class PlatformRolesController(ISender sender) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = Permissions.Roles.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? search = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] bool? isSystemRole = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] bool sortDescending = false,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetPlatformRolesQuery(pageNumber, pageSize, search, isActive, isSystemRole, sortBy, sortDescending),
            ct);

        return Ok(ApiResponse<IReadOnlyList<RoleListItemDto>>.PagedSuccess(
            result.Items,
            result.PageNumber,
            result.PageSize,
            result.TotalCount));
    }

    [HttpGet("summary")]
    [Authorize(Policy = Permissions.Roles.View)]
    public async Task<IActionResult> GetSummary(CancellationToken ct = default)
    {
        var summary = await sender.Send(new GetRolesSummaryQuery(), ct);
        return Ok(ApiResponse<RolesSummaryDto>.SuccessResponse(summary));
    }

    [HttpGet("{id}")]
    [Authorize(Policy = Permissions.Roles.View)]
    public async Task<IActionResult> GetById([FromRoute] string id, CancellationToken ct = default)
    {
        var role = await sender.Send(new GetPlatformRoleByIdQuery(id), ct);
        return Ok(ApiResponse<RoleDetailDto>.SuccessResponse(role));
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Roles.Create)]
    public async Task<IActionResult> Create(
        [FromBody] CreateRoleCommand command,
        CancellationToken ct = default)
    {
        var role = await sender.Send(command, ct);
        return CreatedAtAction(
            nameof(GetById),
            new { id = role.Id },
            ApiResponse<RoleDetailDto>.SuccessResponse(role, "Role created successfully.", HttpStatusCode.Created));
    }

    [HttpPut("{id}")]
    [Authorize(Policy = Permissions.Roles.Edit)]
    public async Task<IActionResult> Update(
        [FromRoute] string id,
        [FromBody] UpdateRoleRequest request,
        CancellationToken ct = default)
    {
        var role = await sender.Send(new UpdateRoleCommand(id, request.Name, request.Description), ct);
        return Ok(ApiResponse<RoleDetailDto>.SuccessResponse(role, "Role updated successfully."));
    }

    [HttpPatch("{id}/activate")]
    [Authorize(Policy = Permissions.Roles.Activate)]
    public async Task<IActionResult> Activate([FromRoute] string id, CancellationToken ct = default)
    {
        await sender.Send(new ActivateRoleCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Role activated successfully."));
    }

    [HttpPatch("{id}/deactivate")]
    [Authorize(Policy = Permissions.Roles.Deactivate)]
    public async Task<IActionResult> Deactivate([FromRoute] string id, CancellationToken ct = default)
    {
        await sender.Send(new DeactivateRoleCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Role deactivated successfully."));
    }

    [HttpDelete("{id}")]
    [Authorize(Policy = Permissions.Roles.Delete)]
    public async Task<IActionResult> Delete([FromRoute] string id, CancellationToken ct = default)
    {
        await sender.Send(new DeleteRoleCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Role deleted successfully."));
    }

    [HttpGet("{id}/permissions")]
    [Authorize(Policy = Permissions.Roles.View)]
    public async Task<IActionResult> GetPermissions([FromRoute] string id, CancellationToken ct = default)
    {
        var permissions = await sender.Send(new GetRolePermissionsQuery(id), ct);
        return Ok(ApiResponse<IReadOnlyList<string>>.SuccessResponse(permissions));
    }

    [HttpPut("{id}/permissions")]
    [Authorize(Policy = Permissions.Roles.ManagePermissions)]
    public async Task<IActionResult> UpdatePermissions(
        [FromRoute] string id,
        [FromBody] UpdateRolePermissionsRequest request,
        CancellationToken ct = default)
    {
        var permissions = await sender.Send(new UpdateRolePermissionsCommand(id, request.Permissions), ct);
        return Ok(ApiResponse<IReadOnlyList<string>>.SuccessResponse(permissions, "Role permissions updated successfully."));
    }

    [HttpGet("{id}/users")]
    [Authorize(Policy = Permissions.Roles.ViewAssignedUsers)]
    public async Task<IActionResult> GetAssignedUsers(
        [FromRoute] string id,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetRoleAssignedUsersQuery(id, pageNumber, pageSize, search), ct);
        return Ok(ApiResponse<IReadOnlyList<RoleAssignedUserDto>>.PagedSuccess(
            result.Items,
            result.PageNumber,
            result.PageSize,
            result.TotalCount));
    }

    [HttpGet("{id}/activity")]
    [Authorize(Policy = Permissions.Roles.View)]
    public async Task<IActionResult> GetActivity(
        [FromRoute] string id,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetRoleActivityQuery(id, pageNumber, pageSize), ct);
        return Ok(ApiResponse<IReadOnlyList<RoleActivityDto>>.PagedSuccess(
            result.Items,
            result.PageNumber,
            result.PageSize,
            result.TotalCount));
    }
}
