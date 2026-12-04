using System.Net;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Constants;
using Taboor_Application.Features.Services.Commands.ActivateService;
using Taboor_Application.Features.Services.Commands.CreateService;
using Taboor_Application.Features.Services.Commands.DeactivateService;
using Taboor_Application.Features.Services.Commands.DeleteService;
using Taboor_Application.Features.Services.Commands.SetServiceBranchAssignment;
using Taboor_Application.Features.Services.Commands.UpdateService;
using Taboor_Application.Features.Services.DTOs;
using Taboor_Application.Features.Services.Queries.GetServiceById;
using Taboor_Application.Features.Services.Queries.GetServices;
using Taboor_Application.Features.Services.Requests;

namespace Taboor_API.Controllers;

/// <summary>
/// Business-facing endpoints for managing the service catalog and branch assignments
/// within the active tenant workspace. Thin driving adapter delegating directly to MediatR slices.
/// </summary>
[Route("api/[controller]")]
[ApiController]
[Authorize(Roles = SD.Business)]
public class ServicesController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] Guid? branchId = null,
        CancellationToken ct = default)
    {
        var services = await sender.Send(new GetServicesQuery(search, isActive, branchId), ct);
        return Ok(ApiResponse<IReadOnlyList<ServiceDto>>.SuccessResponse(services));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct = default)
    {
        var service = await sender.Send(new GetServiceByIdQuery(id), ct);
        return Ok(ApiResponse<ServiceDto>.SuccessResponse(service));
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateServiceCommand command,
        CancellationToken ct = default)
    {
        var service = await sender.Send(command, ct);

        return CreatedAtAction(
            nameof(GetById),
            new { id = service.Id },
            ApiResponse<ServiceDto>.SuccessResponse(
                service,
                "Service created successfully.",
                HttpStatusCode.Created));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(
        [FromRoute] Guid id,
        [FromBody] UpdateServiceRequest request,
        CancellationToken ct = default)
    {
        var command = new UpdateServiceCommand(
            id,
            request.Name,
            request.Description,
            request.TicketPrefix,
            request.EstimatedDurationMinutes,
            request.Price,
            request.BranchIds);

        var service = await sender.Send(command, ct);
        return Ok(ApiResponse<ServiceDto>.SuccessResponse(service, "Service updated successfully."));
    }

    [HttpPatch("{id:guid}/activate")]
    public async Task<IActionResult> Activate([FromRoute] Guid id, CancellationToken ct = default)
    {
        var service = await sender.Send(new ActivateServiceCommand(id), ct);
        return Ok(ApiResponse<ServiceDto>.SuccessResponse(service, "Service activated successfully."));
    }

    [HttpPatch("{id:guid}/deactivate")]
    public async Task<IActionResult> Deactivate([FromRoute] Guid id, CancellationToken ct = default)
    {
        var service = await sender.Send(new DeactivateServiceCommand(id), ct);
        return Ok(ApiResponse<ServiceDto>.SuccessResponse(service, "Service deactivated successfully."));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete([FromRoute] Guid id, CancellationToken ct = default)
    {
        await sender.Send(new DeleteServiceCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Service deleted successfully."));
    }

    [HttpPut("{id:guid}/branches/{branchId:guid}")]
    public async Task<IActionResult> SetBranchAssignment(
        [FromRoute] Guid id,
        [FromRoute] Guid branchId,
        [FromBody] SetServiceBranchAssignmentRequest request,
        CancellationToken ct = default)
    {
        var service = await sender.Send(
            new SetServiceBranchAssignmentCommand(id, branchId, request.IsActive),
            ct);

        return Ok(ApiResponse<ServiceDto>.SuccessResponse(service, "Service branch assignment updated successfully."));
    }
}
