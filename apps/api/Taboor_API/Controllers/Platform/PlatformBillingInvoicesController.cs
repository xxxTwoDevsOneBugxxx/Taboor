using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.DeleteDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.UpdateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.Commands.VoidInvoice;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.Invoices.Queries.DownloadBillingInvoicePdf;
using Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoiceById;
using Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoices;
using Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoicesSummary;
using Taboor_Application.Features.Billing.ManualBilling.Commands.CreateOnlinePaymentLink;
using Taboor_Application.Features.Billing.ManualBilling.Commands.MarkInvoiceComplimentary;
using Taboor_Application.Features.Billing.ManualBilling.Commands.RecordManualPayment;
using Taboor_Application.Features.Billing.ManualBilling.DTOs;
using Taboor_Application.Features.Billing.Payments.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/billing/invoices")]
[ApiController]
[Authorize(Policy = Permissions.Billing.View)]
public sealed class PlatformBillingInvoicesController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? tenantId = null,
        [FromQuery] Guid? tenantSubscriptionId = null,
        [FromQuery] string? search = null,
        [FromQuery] InvoiceStatus? status = null,
        [FromQuery] BillingEnvironment? environment = null,
        [FromQuery] BillingWorkflowType? workflowType = null,
        [FromQuery] string? currency = null,
        [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? toUtc = null,
        [FromQuery] string? sortBy = "createdAt",
        [FromQuery] bool sortDescending = true,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetBillingInvoicesQuery(
                pageNumber, pageSize, tenantId, tenantSubscriptionId, search,
                status, environment, workflowType, currency, fromUtc, toUtc, sortBy, sortDescending),
            ct);

        return Ok(ApiResponse<IReadOnlyList<BillingInvoiceListItemDto>>.PagedSuccess(
            result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] BillingEnvironment? environment = null,
        [FromQuery] string? currency = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetBillingInvoicesSummaryQuery(environment, currency), ct);
        return Ok(ApiResponse<BillingInvoicesSummaryDto>.SuccessResponse(result));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct = default)
    {
        var result = await sender.Send(new GetBillingInvoiceByIdQuery(id), ct);
        return Ok(ApiResponse<BillingInvoiceDetailDto>.SuccessResponse(result));
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Billing.ManageInvoices)]
    public async Task<IActionResult> CreateDraft([FromBody] CreateDraftInvoiceCommand command, CancellationToken ct = default)
    {
        var result = await sender.Send(command, ct);
        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Id },
            ApiResponse<BillingInvoiceDetailDto>.SuccessResponse(result, "Draft invoice created successfully."));
    }

    [HttpPut("{id:guid}/draft")]
    [Authorize(Policy = Permissions.Billing.ManageInvoices)]
    public async Task<IActionResult> UpdateDraft(
        [FromRoute] Guid id,
        [FromBody] UpdateDraftInvoiceRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new UpdateDraftInvoiceCommand(
                id,
                request.WorkflowType,
                request.Purpose,
                request.BillingPeriodStartUtc,
                request.BillingPeriodEndUtc,
                request.DueAtUtc,
                request.Notes,
                request.InternalNotes,
                request.LineItems,
                request.InvoiceLevelDiscount,
                request.ConcurrencyStamp),
            ct);
        return Ok(ApiResponse<BillingInvoiceDetailDto>.SuccessResponse(result, "Draft invoice updated successfully."));
    }

    [HttpDelete("{id:guid}/draft")]
    [Authorize(Policy = Permissions.Billing.ManageInvoices)]
    public async Task<IActionResult> DeleteDraft(
        [FromRoute] Guid id,
        [FromQuery] string concurrencyStamp,
        CancellationToken ct = default)
    {
        await sender.Send(new DeleteDraftInvoiceCommand(id, concurrencyStamp), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Draft invoice deleted successfully."));
    }

    [HttpPost("{id:guid}/issue")]
    [Authorize(Policy = Permissions.Billing.ManageInvoices)]
    public async Task<IActionResult> Issue(
        [FromRoute] Guid id,
        [FromBody] IssueInvoiceRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new IssueInvoiceCommand(id, request.ConcurrencyStamp, request.OverridePaymentTermsDays),
            ct);
        return Ok(ApiResponse<BillingInvoiceDetailDto>.SuccessResponse(result, "Invoice issued successfully."));
    }

    [HttpPost("{id:guid}/void")]
    [Authorize(Policy = Permissions.Billing.ManageInvoices)]
    public async Task<IActionResult> Void(
        [FromRoute] Guid id,
        [FromBody] VoidInvoiceRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new VoidInvoiceCommand(id, request.Reason, request.ConcurrencyStamp), ct);
        return Ok(ApiResponse<BillingInvoiceDetailDto>.SuccessResponse(result, "Invoice voided successfully."));
    }

    [HttpGet("{id:guid}/pdf")]
    public async Task<IActionResult> DownloadPdf(
        [FromRoute] Guid id,
        [FromQuery] BillingPdfLanguage language = BillingPdfLanguage.English,
        CancellationToken ct = default)
    {
        var pdf = await sender.Send(new DownloadBillingInvoicePdfQuery(id, language), ct);
        return File(pdf.Content, pdf.ContentType, pdf.FileName);
    }

    [HttpPost("{id:guid}/manual-payment")]
    [Authorize(Policy = Permissions.Billing.Collect)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> RecordManualPayment(
        [FromRoute] Guid id,
        [FromForm] RecordManualPaymentFormRequest request,
        CancellationToken ct = default)
    {
        ManualPaymentProofInput? proofInput = null;
        if (request.Proof is { Length: > 0 })
        {
            await using var stream = request.Proof.OpenReadStream();
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms, ct);
            ms.Position = 0;
            proofInput = new ManualPaymentProofInput(
                request.Proof.FileName,
                request.Proof.ContentType,
                new MemoryStream(ms.ToArray(), writable: false));
        }

        var result = await sender.Send(
            new RecordManualPaymentCommand(
                id,
                request.Amount,
                request.Method,
                request.PaidAtUtc,
                request.ExternalReference,
                request.Notes,
                request.IdempotencyKey,
                proofInput),
            ct);

        return Ok(ApiResponse<BillingPaymentDetailDto>.SuccessResponse(result, "Manual payment recorded successfully."));
    }

    [HttpPost("{id:guid}/payment-link")]
    [Authorize(Policy = Permissions.Billing.Collect)]
    public async Task<IActionResult> CreatePaymentLink(
        [FromRoute] Guid id,
        [FromBody] CreatePaymentLinkRequest? request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new CreateOnlinePaymentLinkCommand(
                id,
                request?.ExpiresInHours ?? 72,
                request?.GatewayKey,
                request?.ReturnUrl,
                request?.IdempotencyKey),
            ct);

        return Ok(ApiResponse<OnlinePaymentLinkDto>.SuccessResponse(result, "Online payment link created successfully."));
    }

    [HttpPost("{id:guid}/complimentary")]
    [Authorize(Policy = Permissions.Billing.Override)]
    public async Task<IActionResult> MarkComplimentary(
        [FromRoute] Guid id,
        [FromBody] MarkComplimentaryRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new MarkInvoiceComplimentaryCommand(id, request.Reason), ct);
        return Ok(ApiResponse<BillingInvoiceDetailDto>.SuccessResponse(result, "Invoice marked as complimentary."));
    }

    public sealed record UpdateDraftInvoiceRequest(
        BillingWorkflowType WorkflowType,
        InvoicePurpose Purpose,
        DateTime? BillingPeriodStartUtc,
        DateTime? BillingPeriodEndUtc,
        DateTime? DueAtUtc,
        string? Notes,
        string? InternalNotes,
        IReadOnlyList<DraftInvoiceLineItemInput> LineItems,
        decimal InvoiceLevelDiscount,
        string ConcurrencyStamp);

    public sealed record IssueInvoiceRequest(string ConcurrencyStamp, int? OverridePaymentTermsDays = null);

    public sealed record VoidInvoiceRequest(string Reason, string ConcurrencyStamp);

    public sealed class RecordManualPaymentFormRequest
    {
        public decimal Amount { get; set; }
        public ManualPaymentMethod Method { get; set; }
        public DateTime? PaidAtUtc { get; set; }
        public string? ExternalReference { get; set; }
        public string? Notes { get; set; }
        public string? IdempotencyKey { get; set; }
        public IFormFile? Proof { get; set; }
    }

    public sealed record CreatePaymentLinkRequest(
        int ExpiresInHours = 72,
        string? GatewayKey = null,
        string? ReturnUrl = null,
        string? IdempotencyKey = null);

    public sealed record MarkComplimentaryRequest(string Reason);
}
