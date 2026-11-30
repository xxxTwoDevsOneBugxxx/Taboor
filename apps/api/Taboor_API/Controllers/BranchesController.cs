using System.Net;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Constants;
using Taboor_Application.Features.Branches.Commands.ActivateBranch;
using Taboor_Application.Features.Branches.Commands.CreateBranch;
using Taboor_Application.Features.Branches.Commands.DeactivateBranch;
using Taboor_Application.Features.Branches.Commands.DeleteBranch;
using Taboor_Application.Features.Branches.Commands.UpdateBranch;
using Taboor_Application.Features.Branches.DTOs;
using Taboor_Application.Features.Branches.Queries.GetBranchById;
using Taboor_Application.Features.Branches.Queries.GetBranches;
using Taboor_Application.Features.Branches.Queries.ResolveGoogleMapsUrl;
using Taboor_Application.Features.Branches.Requests;

namespace Taboor_API.Controllers;

/// <summary>
/// Business-facing endpoints for managing physical branches within the active tenant workspace.
/// Thin driving adapter delegating directly to MediatR slices.
/// </summary>
[Route("api/[controller]")]
[ApiController]
[Authorize(Roles = SD.Business)]
public class BranchesController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search = null,
        [FromQuery] bool? isActive = null,
        CancellationToken ct = default)
    {
        var branches = await sender.Send(new GetBranchesQuery(search, isActive), ct);
        return Ok(ApiResponse<IReadOnlyList<BranchDto>>.SuccessResponse(branches));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct = default)
    {
        var branch = await sender.Send(new GetBranchByIdQuery(id), ct);
        return Ok(ApiResponse<BranchDto>.SuccessResponse(branch));
    }

    [HttpGet("resolve-map-url")]
    public async Task<IActionResult> ResolveMapUrl([FromQuery] string url, CancellationToken ct = default)
    {
        var resolved = await sender.Send(new ResolveGoogleMapsUrlQuery(url), ct);
        return Ok(ApiResponse<ResolvedMapLocationDto>.SuccessResponse(resolved));
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateBranchCommand command,
        CancellationToken ct = default)
    {
        var branch = await sender.Send(command, ct);

        return CreatedAtAction(
            nameof(GetById),
            new { id = branch.Id },
            ApiResponse<BranchDto>.SuccessResponse(
                branch,
                "Branch created successfully.",
                HttpStatusCode.Created));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(
        [FromRoute] Guid id,
        [FromBody] UpdateBranchRequest request,
        CancellationToken ct = default)
    {
        var command = new UpdateBranchCommand(
            id,
            request.Name,
            request.Address,
            request.City,
            request.Phone,
            request.Latitude,
            request.Longitude,
            request.GoogleMapsUrl,
            request.WorkingHours);

        var branch = await sender.Send(command, ct);
        return Ok(ApiResponse<BranchDto>.SuccessResponse(branch, "Branch updated successfully."));
    }

    [HttpPatch("{id:guid}/activate")]
    public async Task<IActionResult> Activate([FromRoute] Guid id, CancellationToken ct = default)
    {
        var branch = await sender.Send(new ActivateBranchCommand(id), ct);
        return Ok(ApiResponse<BranchDto>.SuccessResponse(branch, "Branch activated successfully."));
    }

    [HttpPatch("{id:guid}/deactivate")]
    public async Task<IActionResult> Deactivate([FromRoute] Guid id, CancellationToken ct = default)
    {
        var branch = await sender.Send(new DeactivateBranchCommand(id), ct);
        return Ok(ApiResponse<BranchDto>.SuccessResponse(branch, "Branch deactivated successfully."));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete([FromRoute] Guid id, CancellationToken ct = default)
    {
        await sender.Send(new DeleteBranchCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Branch deleted successfully."));
    }
}
