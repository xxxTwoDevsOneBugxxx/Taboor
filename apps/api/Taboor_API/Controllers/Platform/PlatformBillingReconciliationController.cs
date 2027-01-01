using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Reconciliation.Commands.ResolveReconciliationDiscrepancy;
using Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation;
using Taboor_Application.Features.Billing.Reconciliation.DTOs;
using Taboor_Application.Features.Billing.Reconciliation.Queries.GetReconciliationRuns;
using Taboor_Application.Features.Billing.Reconciliation.Queries.GetReconciliationSummary;
using Taboor_Domain.Entities.Billing;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/billing/reconciliation")]
[ApiController]
[Authorize(Policy = Permissions.Billing.View)]
public sealed class PlatformBillingReconciliationController(ISender sender) : ControllerBase
{
    [HttpGet("runs")]
    public async Task<IActionResult> GetRuns(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] BillingEnvironment? environment = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetReconciliationRunsQuery(pageNumber, pageSize, environment), ct);
        return Ok(ApiResponse<IReadOnlyList<ReconciliationRunDto>>.PagedSuccess(
            result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] BillingEnvironment? environment = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetReconciliationSummaryQuery(environment), ct);
        return Ok(ApiResponse<ReconciliationSummaryDto>.SuccessResponse(result));
    }

    [HttpPost("run")]
    [Authorize(Policy = Permissions.Billing.Reconcile)]
    public async Task<IActionResult> Run(
        [FromBody] RunReconciliationRequest? request = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new RunReconciliationCommand(
                request?.PeriodStartUtc,
                request?.PeriodEndUtc,
                request?.ProviderKey,
                Environment: request?.Environment),
            ct);
        return Ok(ApiResponse<ReconciliationRunDto>.SuccessResponse(result, "Reconciliation completed."));
    }

    [HttpPost("discrepancies/{id:guid}/resolve")]
    [Authorize(Policy = Permissions.Billing.Reconcile)]
    public async Task<IActionResult> ResolveDiscrepancy(
        [FromRoute] Guid id,
        [FromBody] ResolveDiscrepancyRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new ResolveReconciliationDiscrepancyCommand(id, request.Dismiss, request.ResolutionNotes, request.CreditEntryId),
            ct);
        return Ok(ApiResponse<ReconciliationDiscrepancyDto>.SuccessResponse(result, "Discrepancy resolved."));
    }

    public sealed record RunReconciliationRequest(
        DateTime? PeriodStartUtc = null,
        DateTime? PeriodEndUtc = null,
        string? ProviderKey = null,
        BillingEnvironment? Environment = null);
    public sealed record ResolveDiscrepancyRequest(bool Dismiss, string ResolutionNotes, Guid? CreditEntryId = null);
}
