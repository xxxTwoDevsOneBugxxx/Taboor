using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Disputes.Commands.OpenPaymentDispute;
using Taboor_Application.Features.Billing.Disputes.Commands.ResolvePaymentDispute;
using Taboor_Application.Features.Billing.Disputes.DTOs;
using Taboor_Application.Features.Billing.Disputes.Queries.GetPaymentDisputes;
using Taboor_Domain.Entities.Billing;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/billing")]
[ApiController]
[Authorize(Policy = Permissions.Billing.View)]
public sealed class PlatformBillingDisputesController(ISender sender) : ControllerBase
{
    [HttpGet("disputes")]
    public async Task<IActionResult> GetAll(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? tenantId = null,
        [FromQuery] DisputeStatus? status = null,
        [FromQuery] BillingEnvironment? environment = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetPaymentDisputesQuery(pageNumber, pageSize, tenantId, status, environment), ct);
        return Ok(ApiResponse<IReadOnlyList<PaymentDisputeDto>>.PagedSuccess(
            result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpPost("payments/{paymentId:guid}/disputes")]
    [Authorize(Policy = Permissions.Billing.Reconcile)]
    public async Task<IActionResult> Open(
        [FromRoute] Guid paymentId,
        [FromBody] OpenDisputeRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new OpenPaymentDisputeCommand(paymentId, request.ProviderDisputeId, request.DisputedAmount, request.ChargebackFeeAmount, request.Reason, request.AdminNotes),
            ct);
        return Ok(ApiResponse<PaymentDisputeDto>.SuccessResponse(result, "Dispute opened."));
    }

    [HttpPost("disputes/{id:guid}/resolve")]
    [Authorize(Policy = Permissions.Billing.Reconcile)]
    public async Task<IActionResult> Resolve(
        [FromRoute] Guid id,
        [FromBody] ResolveDisputeRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ResolvePaymentDisputeCommand(id, request.Won, request.AdminNotes), ct);
        return Ok(ApiResponse<PaymentDisputeDto>.SuccessResponse(result, "Dispute resolved."));
    }

    public sealed record OpenDisputeRequest(
        string ProviderDisputeId,
        decimal DisputedAmount,
        decimal ChargebackFeeAmount,
        string Reason,
        string? AdminNotes = null);

    public sealed record ResolveDisputeRequest(bool Won, string? AdminNotes = null);
}
