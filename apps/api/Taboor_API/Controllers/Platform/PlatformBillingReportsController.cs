using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Reports.Queries.GetBillingCollectionsReport;
using Taboor_Application.Features.Billing.Reports.Queries.GetBillingOverview;
using Taboor_Domain.Entities.Billing;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/billing")]
[ApiController]
[Authorize(Policy = Permissions.Billing.View)]
public sealed class PlatformBillingReportsController(ISender sender) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<IActionResult> GetOverview(
        [FromQuery] BillingEnvironment? environment = null,
        [FromQuery] string? currency = null,
        [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? toUtc = null,
        [FromQuery] Guid? tenantId = null,
        [FromQuery] int? planId = null,
        [FromQuery] string? methodKey = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetBillingOverviewQuery(environment, currency, fromUtc, toUtc, tenantId, planId, methodKey),
            ct);
        return Ok(ApiResponse<BillingOverviewDto>.SuccessResponse(result));
    }

    [HttpGet("collections-report")]
    public async Task<IActionResult> GetCollectionsReport(
        [FromQuery] BillingEnvironment? environment = null,
        [FromQuery] string? currency = null,
        [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? toUtc = null,
        [FromQuery] Guid? tenantId = null,
        [FromQuery] int? planId = null,
        [FromQuery] string? methodKey = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetBillingCollectionsReportQuery(environment, currency, fromUtc, toUtc, tenantId, planId, methodKey),
            ct);
        return Ok(ApiResponse<BillingCollectionsReportDto>.SuccessResponse(result));
    }
}
