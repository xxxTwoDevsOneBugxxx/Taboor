using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Refunds.Commands.ConfirmRefund;
using Taboor_Application.Features.Billing.Refunds.Commands.ExecuteRefund;
using Taboor_Application.Features.Billing.Refunds.DTOs;
using Taboor_Application.Features.Billing.Refunds.Queries.GetBillingRefunds;
using Taboor_Application.Features.Billing.Refunds.Queries.GetBillingRefundsSummary;
using Taboor_Application.Features.Billing.Refunds.Queries.GetPaymentUnresolvedRefunds;
using Taboor_Domain.Entities.Billing;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/billing")]
[ApiController]
[Authorize(Policy = Permissions.Billing.View)]
public sealed class PlatformBillingRefundsController(ISender sender) : ControllerBase
{
    [HttpGet("refunds")]
    public async Task<IActionResult> GetAll(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? tenantId = null,
        [FromQuery] Guid? paymentId = null,
        [FromQuery] RefundStatus? status = null,
        [FromQuery] BillingEnvironment? environment = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetBillingRefundsQuery(pageNumber, pageSize, tenantId, paymentId, status, environment),
            ct);
        return Ok(ApiResponse<IReadOnlyList<BillingRefundDto>>.PagedSuccess(
            result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpGet("refunds/summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] BillingEnvironment? environment = null,
        [FromQuery] string? currency = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetBillingRefundsSummaryQuery(environment, currency), ct);
        return Ok(ApiResponse<BillingRefundsSummaryDto>.SuccessResponse(result));
    }

    [HttpGet("payments/{paymentId:guid}/unresolved-refunds")]
    public async Task<IActionResult> GetPaymentUnresolvedRefunds(
        [FromRoute] Guid paymentId,
        [FromQuery] string? idempotencyKey = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetPaymentUnresolvedRefundsQuery(paymentId, idempotencyKey), ct);
        return Ok(ApiResponse<PaymentUnresolvedRefundsSummaryDto>.SuccessResponse(result));
    }

    [HttpPost("payments/{paymentId:guid}/refunds")]
    [Authorize(Policy = Permissions.Billing.Refund)]
    public async Task<IActionResult> ExecuteRefund(
        [FromRoute] Guid paymentId,
        [FromBody] ExecuteRefundRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? headerIdempotencyKey = null,
        CancellationToken ct = default)
    {
        var bodyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();
        var headerKey = string.IsNullOrWhiteSpace(headerIdempotencyKey) ? null : headerIdempotencyKey.Trim();
        if (bodyKey is not null && headerKey is not null && !string.Equals(bodyKey, headerKey, StringComparison.Ordinal))
        {
            throw AppException.Validation(new Dictionary<string, string[]>
            {
                ["idempotencyKey"] = ["Conflicting Idempotency-Key header and body values."]
            });
        }

        var result = await sender.Send(
            new ExecuteRefundCommand(
                paymentId,
                request.Amount,
                request.Reason,
                request.InvoiceId,
                request.ExternalRefundId,
                bodyKey ?? headerKey,
                request.ConfirmImmediately),
            ct);
        var message = result.Status == RefundStatus.Confirmed
            ? "Refund confirmed and credit note issued."
            : $"Refund recorded in '{result.Status}' status.";
        return Ok(ApiResponse<BillingRefundDto>.SuccessResponse(result, message));
    }

    [HttpPost("refunds/{refundId:guid}/confirm")]
    [Authorize(Policy = Permissions.Billing.Refund)]
    public async Task<IActionResult> ConfirmRefund(
        [FromRoute] Guid refundId,
        [FromBody] ConfirmRefundRequest? request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ConfirmRefundCommand(refundId, request?.ExternalRefundId), ct);
        return Ok(ApiResponse<BillingRefundDto>.SuccessResponse(result, "Refund confirmed and credit note issued."));
    }

    public sealed record ExecuteRefundRequest(
        decimal Amount,
        string Reason,
        Guid? InvoiceId = null,
        string? ExternalRefundId = null,
        string? IdempotencyKey = null,
        bool ConfirmImmediately = true);

    public sealed record ConfirmRefundRequest(string? ExternalRefundId = null);
}
