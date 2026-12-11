using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Constants;
using Taboor_Application.Features.Features.DTOs;
using Taboor_Application.Features.Features.Queries.GetMyTenantFeatures;
using Taboor_Application.Features.Tenants.Commands.UpdateMyTenant;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Application.Features.Tenants.Queries.GetMyTenants;

namespace Taboor_API.Controllers;

/// <summary>
/// Business-facing endpoints for resolving and updating the authenticated user's active tenant workspace.
/// Thin driving adapter delegating directly to MediatR slices.
/// </summary>
[Route("api/tenants/me")]
[ApiController]
[Authorize(Roles = SD.Business)]
public class MyTenantController(ISender sender) : ControllerBase
{
    /// <summary>
    /// Returns all active tenant workspaces accessible to the currently authenticated business user.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetMyTenants(CancellationToken ct = default)
    {
        var tenants = await sender.Send(new GetMyTenantsQuery(), ct);
        return Ok(ApiResponse<IReadOnlyList<MyTenantDto>>.SuccessResponse(tenants));
    }

    /// <summary>
    /// Updates the currently active tenant's commercial profile (Owner only; Slug remains immutable).
    /// </summary>
    [HttpPut]
    public async Task<IActionResult> UpdateMyTenant(
        [FromBody] UpdateMyTenantCommand command,
        CancellationToken ct = default)
    {
        var tenant = await sender.Send(command, ct);
        return Ok(ApiResponse<MyTenantDto>.SuccessResponse(
            tenant,
            "Business profile updated successfully."));
    }

    /// <summary>
    /// Returns effective feature availability for the currently active tenant (and optional branch).
    /// </summary>
    [HttpGet("features")]
    public async Task<IActionResult> GetMyFeatures(
        [FromQuery] Guid? branchId = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetMyTenantFeaturesQuery(branchId), ct);
        return Ok(ApiResponse<BusinessFeaturesContractDto>.SuccessResponse(result));
    }
}
