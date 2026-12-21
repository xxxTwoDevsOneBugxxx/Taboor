using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Jobs.Commands.RetryBillingJob;
using Taboor_Application.Features.Billing.Jobs.DTOs;
using Taboor_Application.Features.Billing.Jobs.Queries.GetBillingJobs;
using Taboor_Application.Features.Billing.Jobs.Queries.GetBillingJobsSummary;
using Taboor_Domain.Entities.Billing;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/billing/jobs")]
[ApiController]
[Authorize(Policy = Permissions.Billing.View)]
public sealed class PlatformBillingJobsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] BillingJobStatus? status = null,
        [FromQuery] BillingJobType? jobType = null,
        [FromQuery] BillingEnvironment? environment = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetBillingJobsQuery(pageNumber, pageSize, status, jobType, environment), ct);
        return Ok(ApiResponse<IReadOnlyList<BillingScheduledJobDto>>.PagedSuccess(
            result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] BillingEnvironment? environment = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetBillingJobsSummaryQuery(environment), ct);
        return Ok(ApiResponse<BillingJobsSummaryDto>.SuccessResponse(result));
    }

    [HttpPost("{id:guid}/retry")]
    [Authorize(Policy = Permissions.Billing.Override)]
    public async Task<IActionResult> Retry([FromRoute] Guid id, CancellationToken ct = default)
    {
        var result = await sender.Send(new RetryBillingJobCommand(id), ct);
        return Ok(ApiResponse<BillingScheduledJobDto>.SuccessResponse(result, "Billing job requeued for execution."));
    }
}
