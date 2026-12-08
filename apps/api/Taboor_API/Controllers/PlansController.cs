using System.Net;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Plans.Commands.ActivatePlan;
using Taboor_Application.Features.Plans.Commands.CreatePlan;
using Taboor_Application.Features.Plans.Commands.DeactivatePlan;
using Taboor_Application.Features.Plans.Commands.DeletePlan;
using Taboor_Application.Features.Plans.Commands.UpdatePlan;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Application.Features.Plans.Queries.GetAllPlans;
using Taboor_Application.Features.Plans.Queries.GetPlanActivity;
using Taboor_Application.Features.Plans.Queries.GetPlanById;
using Taboor_Application.Features.Plans.Queries.GetPlanDeleteEligibility;
using Taboor_Application.Features.Plans.Queries.GetPlansSummary;
using Taboor_Application.Features.Plans.Queries.GetPlanSubscribers;
using Taboor_Domain.Entities;

namespace Taboor_API.Controllers;

/// <summary>
/// Controller for Platform Admin to define and manage subscription plans.
/// Thin driving adapter that delegates all operations directly to MediatR slices.
/// </summary>
[Route("api/[controller]")]
[ApiController]
[Authorize]
public class PlansController(ISender sender) : ControllerBase
{
    /// <summary>
    /// Retrieves paginated subscription plans with filtering and sorting.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = Permissions.Plans.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] bool onlyActivated = false,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        [FromQuery] string? billing = null,
        [FromQuery] string? sortBy = "createdAt",
        [FromQuery] bool sortDescending = true,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetAllPlansQuery(onlyActivated, pageNumber, pageSize, search, status, billing, sortBy, sortDescending),
            ct);
        return Ok(ApiResponse<PagedResult<PlanDto>>.SuccessResponse(result));
    }

    /// <summary>
    /// Retrieves global plan summary counts (with active subscribers if authorized).
    /// </summary>
    [HttpGet("summary")]
    [Authorize(Policy = Permissions.Plans.View)]
    public async Task<IActionResult> GetSummary(CancellationToken ct = default)
    {
        var summary = await sender.Send(new GetPlansSummaryQuery(), ct);
        return Ok(ApiResponse<PlansSummaryDto>.SuccessResponse(summary));
    }

    /// <summary>
    /// Retrieves a single plan by its ID.
    /// </summary>
    [HttpGet("{id:int}")]
    [Authorize(Policy = Permissions.Plans.View)]
    public async Task<IActionResult> GetById([FromRoute] int id, CancellationToken ct = default)
    {
        var plan = await sender.Send(new GetPlanByIdQuery(id), ct);
        return Ok(ApiResponse<PlanDto>.SuccessResponse(plan));
    }

    /// <summary>
    /// Checks permanent deletion eligibility for a plan.
    /// </summary>
    [HttpGet("{id:int}/delete-eligibility")]
    [Authorize(Policy = Permissions.Plans.Delete)]
    public async Task<IActionResult> GetDeleteEligibility([FromRoute] int id, CancellationToken ct = default)
    {
        var eligibility = await sender.Send(new GetPlanDeleteEligibilityQuery(id), ct);
        return Ok(ApiResponse<PlanDeletionEligibilityDto>.SuccessResponse(eligibility));
    }

    /// <summary>
    /// Retrieves paginated subscribers linked to a plan.
    /// </summary>
    [HttpGet("{id:int}/subscribers")]
    [Authorize(Policy = Permissions.Plans.ViewSubscribers)]
    public async Task<IActionResult> GetSubscribers(
        [FromRoute] int id,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? search = null,
        [FromQuery] SubscriptionStatus? status = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetPlanSubscribersQuery(id, pageNumber, pageSize, search, status), ct);
        return Ok(ApiResponse<PagedResult<PlanSubscriberDto>>.SuccessResponse(result));
    }

    /// <summary>
    /// Retrieves paginated audit activity for a plan.
    /// </summary>
    [HttpGet("{id:int}/activity")]
    [Authorize(Policy = Permissions.Plans.ViewActivity)]
    public async Task<IActionResult> GetActivity(
        [FromRoute] int id,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetPlanActivityQuery(id, pageNumber, pageSize), ct);
        return Ok(ApiResponse<PagedResult<PlanActivityDto>>.SuccessResponse(result));
    }

    /// <summary>
    /// Creates a new subscription plan.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Plans.Create)]
    public async Task<IActionResult> Create([FromBody] CreatePlanCommand command, CancellationToken ct = default)
    {
        var plan = await sender.Send(command, ct);
        return CreatedAtAction(
            nameof(GetById),
            new { id = plan.Id },
            ApiResponse<PlanDto>.SuccessResponse(plan, "Plan created successfully.", HttpStatusCode.Created));
    }

    /// <summary>
    /// Updates an existing subscription plan (field-level permissions govern Pricing and Limits).
    /// </summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Permissions.Plans.Edit)]
    public async Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdatePlanRequest request, CancellationToken ct = default)
    {
        var command = new UpdatePlanCommand(
            id,
            request.Name,
            request.Description,
            request.Prices,
            request.Limits,
            request.ConcurrencyStamp);

        var plan = await sender.Send(command, ct);
        return Ok(ApiResponse<PlanDto>.SuccessResponse(plan, "Plan updated successfully."));
    }

    /// <summary>
    /// Activates a subscription plan.
    /// </summary>
    [HttpPatch("{id:int}/activate")]
    [Authorize(Policy = Permissions.Plans.Activate)]
    public async Task<IActionResult> Activate([FromRoute] int id, CancellationToken ct = default)
    {
        await sender.Send(new ActivatePlanCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Plan activated successfully."));
    }

    /// <summary>
    /// Deactivates a subscription plan.
    /// </summary>
    [HttpPatch("{id:int}/deactivate")]
    [Authorize(Policy = Permissions.Plans.Deactivate)]
    public async Task<IActionResult> Deactivate([FromRoute] int id, CancellationToken ct = default)
    {
        await sender.Send(new DeactivatePlanCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Plan deactivated successfully."));
    }

    /// <summary>
    /// Permanently deletes an eligible inactive, unreferenced subscription plan.
    /// </summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = Permissions.Plans.Delete)]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken ct = default)
    {
        await sender.Send(new DeletePlanCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Plan deleted successfully."));
    }
}

public record UpdatePlanRequest(
    string Name,
    string? Description,
    IReadOnlyList<PlanPriceInput>? Prices = null,
    PlanLimitsInput? Limits = null,
    string? ConcurrencyStamp = null
);
