using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Credits.Commands.AdjustAccountCredit;
using Taboor_Application.Features.Billing.Credits.Commands.ApplyAccountCreditsToInvoice;
using Taboor_Application.Features.Billing.Credits.DTOs;
using Taboor_Application.Features.Billing.Credits.Queries.GetTenantAccountCredits;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/billing")]
[ApiController]
[Authorize(Policy = Permissions.Billing.View)]
public sealed class PlatformBillingCreditsController(ISender sender) : ControllerBase
{
    [HttpGet("tenants/{tenantId:guid}/credits")]
    public async Task<IActionResult> GetCredits(
        [FromRoute] Guid tenantId,
        [FromQuery] BillingEnvironment? environment = null,
        [FromQuery] string? currency = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetTenantAccountCreditsQuery(tenantId, environment, currency), ct);
        return Ok(ApiResponse<TenantAccountCreditSummaryDto>.SuccessResponse(result));
    }

    [HttpPost("tenants/{tenantId:guid}/credits/adjust")]
    [Authorize(Policy = Permissions.Billing.Override)]
    public async Task<IActionResult> AdjustCredit(
        [FromRoute] Guid tenantId,
        [FromBody] AdjustCreditRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new AdjustAccountCreditCommand(tenantId, request.Amount, request.SourceType, request.Reason, request.Currency),
            ct);
        return Ok(ApiResponse<TenantAccountCreditSummaryDto>.SuccessResponse(result, "Account credit adjusted."));
    }

    [HttpPost("invoices/{invoiceId:guid}/apply-credits")]
    [Authorize(Policy = Permissions.Billing.Collect)]
    public async Task<IActionResult> ApplyToInvoice(
        [FromRoute] Guid invoiceId,
        [FromBody] ApplyCreditsRequest? request = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ApplyAccountCreditsToInvoiceCommand(invoiceId, request?.MaxAmountToApply), ct);
        return Ok(ApiResponse<BillingInvoiceDetailDto>.SuccessResponse(result, "Account credits applied to invoice."));
    }

    public sealed record AdjustCreditRequest(
        decimal Amount,
        AccountCreditSourceType SourceType,
        string Reason,
        string? Currency = null);

    public sealed record ApplyCreditsRequest(decimal? MaxAmountToApply = null);
}
