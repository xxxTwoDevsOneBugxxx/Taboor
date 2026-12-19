using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Disputes.Commands.CorrectDisputeReversalAccounting;
using Taboor_Application.Features.Billing.Disputes.Commands.OpenPaymentDispute;
using Taboor_Application.Features.Billing.Disputes.Commands.ResolvePaymentDispute;
using Taboor_Application.Features.Billing.Disputes.Commands.RestoreDisputeEntitlement;
using Taboor_Application.Features.Billing.Disputes.DTOs;
using Taboor_Application.Features.Billing.Disputes.Queries.GetPaymentDisputeAccountingContext;
using Taboor_Application.Features.Billing.Disputes.Queries.GetPaymentDisputes;
using Taboor_Application.Features.Billing.Disputes.Queries.GetPaymentDisputesSummary;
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

    [HttpGet("disputes/summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] BillingEnvironment? environment = null,
        [FromQuery] string? currency = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetPaymentDisputesSummaryQuery(environment, currency), ct);
        return Ok(ApiResponse<PaymentDisputesSummaryDto>.SuccessResponse(result));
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

    [HttpGet("disputes/{id:guid}/accounting-context")]
    public async Task<IActionResult> GetAccountingContext([FromRoute] Guid id, CancellationToken ct = default)
    {
        var result = await sender.Send(new GetPaymentDisputeAccountingContextQuery(id), ct);
        return Ok(ApiResponse<PaymentDisputeAccountingContextDto>.SuccessResponse(result));
    }

    [HttpPost("disputes/{id:guid}/resolve")]
    [Authorize(Policy = Permissions.Billing.Reconcile)]
    public async Task<IActionResult> Resolve(
        [FromRoute] Guid id,
        [FromBody] ResolveDisputeRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new ResolvePaymentDisputeCommand(
                id,
                request.Won,
                request.AdminNotes,
                request.ReversalAccountingMode,
                request.OverlappingRefundId,
                request.OverlappingDisputeId,
                request.OverlappingAmount,
                request.EvidenceSource,
                request.EvidenceReference,
                request.Justification),
            ct);
        return Ok(ApiResponse<PaymentDisputeDto>.SuccessResponse(result, "Dispute resolved."));
    }

    [HttpPost("disputes/{id:guid}/correct-accounting")]
    [Authorize(Policy = Permissions.Billing.Reconcile)]
    public async Task<IActionResult> CorrectAccounting(
        [FromRoute] Guid id,
        [FromBody] CorrectDisputeAccountingRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new CorrectDisputeReversalAccountingCommand(
                id,
                request.ExpectedConcurrencyStamp,
                request.ReversalAccountingMode,
                request.EvidenceSource,
                request.EvidenceReference,
                request.Justification,
                request.OverlappingRefundId,
                request.OverlappingDisputeId,
                request.OverlappingAmount),
            ct);
        return Ok(ApiResponse<PaymentDisputeDto>.SuccessResponse(result, "Dispute reversal accounting corrected."));
    }

    [HttpPost("disputes/{id:guid}/restore-entitlement")]
    [Authorize(Policy = Permissions.Billing.RestoreEntitlement)]
    public async Task<IActionResult> RestoreEntitlement(
        [FromRoute] Guid id,
        [FromBody] RestoreDisputeEntitlementRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new RestoreDisputeEntitlementCommand(
                id,
                request.SubscriptionId,
                request.InvoiceId,
                request.ExpectedSubscriptionConcurrencyStamp,
                request.Reason,
                request.ConfirmRestoration),
            ct);
        return Ok(ApiResponse<RestoreDisputeEntitlementResultDto>.SuccessResponse(result, "Entitlement restored."));
    }

    public sealed record OpenDisputeRequest(
        string ProviderDisputeId,
        decimal DisputedAmount,
        decimal ChargebackFeeAmount,
        string Reason,
        string? AdminNotes = null);

    public sealed record ResolveDisputeRequest(
        bool Won,
        string? AdminNotes = null,
        DisputeReversalAccountingMode ReversalAccountingMode = DisputeReversalAccountingMode.Unclassified,
        Guid? OverlappingRefundId = null,
        Guid? OverlappingDisputeId = null,
        decimal? OverlappingAmount = null,
        DisputeAccountingEvidenceSource EvidenceSource = DisputeAccountingEvidenceSource.None,
        string? EvidenceReference = null,
        string? Justification = null);

    public sealed record CorrectDisputeAccountingRequest(
        string ExpectedConcurrencyStamp,
        DisputeReversalAccountingMode ReversalAccountingMode,
        DisputeAccountingEvidenceSource EvidenceSource,
        string EvidenceReference,
        string Justification,
        Guid? OverlappingRefundId = null,
        Guid? OverlappingDisputeId = null,
        decimal? OverlappingAmount = null);

    public sealed record RestoreDisputeEntitlementRequest(
        Guid SubscriptionId,
        Guid InvoiceId,
        string ExpectedSubscriptionConcurrencyStamp,
        string Reason,
        bool ConfirmRestoration);
}
