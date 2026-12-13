using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Features.Exports.Commands;
using Taboor_Application.Features.Exports.Common;
using Taboor_Application.Features.Exports.DTOs;
using Taboor_Application.Features.Exports.Queries;
using Taboor_Domain.Entities;

namespace Taboor_API.Controllers;

public sealed record DownloadExportRequest(
    string ModuleKey,
    ExportFormat Format,
    ExportScope Scope,
    string? Language,
    ExportRequestParameters? Parameters);

[Route("api/exports")]
[ApiController]
[Authorize]
public sealed class ExportsController(ISender sender) : ControllerBase
{
    [HttpGet("metadata/{moduleKey}")]
    public async Task<IActionResult> GetMetadata(
        [FromRoute] string moduleKey,
        [FromQuery] string? subTab = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetExportMetadataQuery(moduleKey, subTab), ct);
        return Ok(ApiResponse<ExportMetadataDto>.SuccessResponse(result));
    }

    [HttpPost("download")]
    public async Task<IActionResult> Download(
        [FromBody] DownloadExportRequest request,
        CancellationToken ct = default)
    {
        var lang = string.IsNullOrWhiteSpace(request.Language)
            ? System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
            : request.Language;

        var file = await sender.Send(
            new DownloadExportCommand(
                request.ModuleKey,
                request.Format,
                request.Scope,
                lang,
                request.Parameters ?? new ExportRequestParameters()),
            ct);

        return File(file.Content, file.ContentType, file.FileName);
    }
}
