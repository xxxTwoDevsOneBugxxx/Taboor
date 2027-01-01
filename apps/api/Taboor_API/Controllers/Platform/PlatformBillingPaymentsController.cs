using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Payments.Commands.InitiateBillingPayment;
using Taboor_Application.Features.Billing.Payments.Commands.VerifyBillingPayment;
using Taboor_Application.Features.Billing.Payments.DTOs;
using Taboor_Application.Features.Billing.Payments.Queries.GetBillingPaymentById;
using Taboor_Application.Features.Billing.Payments.Queries.GetBillingPayments;
using Taboor_Application.Features.Billing.Payments.Queries.GetBillingPaymentsSummary;
using Taboor_Application.Features.Billing.Payments.Queries.GetPaymentProof;
using Taboor_Application.Features.Billing.Payments.Queries.GetPaymentResult;
using Taboor_Domain.Entities.Billing;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/billing/payments")]
[ApiController]
[Authorize(Policy = Permissions.Billing.View)]
public sealed class PlatformBillingPaymentsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? tenantId = null,
        [FromQuery] Guid? invoiceId = null,
        [FromQuery] string? search = null,
        [FromQuery] PaymentStatus? status = null,
        [FromQuery] BillingEnvironment? environment = null,
        [FromQuery] BillingWorkflowType? workflowType = null,
        [FromQuery] string? gatewayKey = null,
        [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? toUtc = null,
        [FromQuery] bool sortDescending = true,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetBillingPaymentsQuery(
                pageNumber, pageSize, tenantId, invoiceId, search,
                status, environment, workflowType, gatewayKey, fromUtc, toUtc, sortDescending),
            ct);

        return Ok(ApiResponse<IReadOnlyList<BillingPaymentListItemDto>>.PagedSuccess(
            result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] BillingEnvironment? environment = null,
        [FromQuery] string? currency = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetBillingPaymentsSummaryQuery(environment, currency), ct);
        return Ok(ApiResponse<BillingPaymentsSummaryDto>.SuccessResponse(result));
    }

    [HttpGet("result")]
    public async Task<IActionResult> GetResult(
        [FromQuery] Guid? paymentId = null,
        [FromQuery] string? reference = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetPaymentResultQuery(paymentId, reference), ct);
        return Ok(ApiResponse<PaymentRedirectResultDto>.SuccessResponse(result));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct = default)
    {
        var result = await sender.Send(new GetBillingPaymentByIdQuery(id), ct);
        return Ok(ApiResponse<BillingPaymentDetailDto>.SuccessResponse(result));
    }

    [HttpPost("initiate")]
    [Authorize(Policy = Permissions.Billing.Collect)]
    public async Task<IActionResult> Initiate(
        [FromBody] InitiateBillingPaymentCommand command,
        CancellationToken ct = default)
    {
        var result = await sender.Send(command, ct);
        return Ok(ApiResponse<InitiateBillingPaymentResultDto>.SuccessResponse(
            result, "Payment initiated successfully."));
    }

    [HttpPost("{id:guid}/verify")]
    [Authorize(Policy = Permissions.Billing.Collect)]
    public async Task<IActionResult> Verify([FromRoute] Guid id, CancellationToken ct = default)
    {
        var result = await sender.Send(new VerifyBillingPaymentCommand(id), ct);
        return Ok(ApiResponse<BillingPaymentDetailDto>.SuccessResponse(
            result, "Payment verification completed."));
    }

    [HttpGet("{id:guid}/proof")]
    public async Task<IActionResult> GetProof([FromRoute] Guid id, CancellationToken ct = default)
    {
        var proof = await sender.Send(new GetPaymentProofQuery(id), ct);
        return File(proof.Stream, proof.ContentType, proof.FileName);
    }
}
