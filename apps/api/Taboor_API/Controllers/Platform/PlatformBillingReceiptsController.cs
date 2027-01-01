using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Receipts.DTOs;
using Taboor_Application.Features.Billing.Receipts.Queries.GetBillingReceiptById;
using Taboor_Application.Features.Billing.Receipts.Queries.GetBillingReceipts;
using Taboor_Domain.Entities.Billing;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/billing/receipts")]
[ApiController]
[Authorize(Policy = Permissions.Billing.View)]
public sealed class PlatformBillingReceiptsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? tenantId = null,
        [FromQuery] Guid? invoiceId = null,
        [FromQuery] BillingEnvironment? environment = null,
        [FromQuery] string? currency = null,
        [FromQuery] string? search = null,
        [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? toUtc = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetBillingReceiptsQuery(pageNumber, pageSize, tenantId, invoiceId, environment, currency, search, fromUtc, toUtc),
            ct);

        return Ok(ApiResponse<IReadOnlyList<BillingReceiptDto>>.PagedSuccess(
            result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct = default)
    {
        var result = await sender.Send(new GetBillingReceiptByIdQuery(id), ct);
        return Ok(ApiResponse<BillingReceiptDto>.SuccessResponse(result));
    }

    [HttpGet("{id:guid}/pdf")]
    public async Task<IActionResult> DownloadPdf(
        [FromRoute] Guid id,
        [FromQuery] BillingPdfLanguage language = BillingPdfLanguage.English,
        CancellationToken ct = default)
    {
        var pdf = await sender.Send(new DownloadBillingReceiptPdfQuery(id, language), ct);
        return File(pdf.Content, pdf.ContentType, pdf.FileName);
    }
}
