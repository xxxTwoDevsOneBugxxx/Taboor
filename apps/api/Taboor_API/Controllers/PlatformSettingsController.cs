using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.Commands.ResetPlatformSettingSection;
using Taboor_Application.Features.Settings.Commands.UpdatePlatformSettingSection;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.General;
using Taboor_Application.Features.Settings.Notifications;
using Taboor_Application.Features.Settings.Queries.GetAuthenticationSettingsStatus;
using Taboor_Application.Features.Settings.Queries.GetNotificationSettingsStatus;
using Taboor_Application.Features.Settings.Queries.GetPlatformSettingsOverview;
using Taboor_Application.Features.Settings.Queries.GetPlatformSettingSection;
using Taboor_Application.Features.Settings.Queries.GetPublicPlatformConfig;
using Taboor_Application.Features.Settings.Services;

namespace Taboor_API.Controllers;

[Route("api/platform/settings")]
[ApiController]
[Authorize(Policy = Permissions.Settings.View)]
public class PlatformSettingsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetOverview(CancellationToken ct = default)
    {
        var overview = await sender.Send(new GetPlatformSettingsOverviewQuery(), ct);
        return Ok(ApiResponse<PlatformSettingsOverviewDto>.SuccessResponse(overview));
    }

    [HttpGet("sections/{sectionKey}")]
    public async Task<IActionResult> GetSection([FromRoute] string sectionKey, CancellationToken ct = default)
    {
        var detail = await sender.Send(new GetPlatformSettingSectionQuery(sectionKey), ct);
        return Ok(ApiResponse<PlatformSettingSectionDetailDto>.SuccessResponse(detail));
    }

    [HttpGet("authentication/status")]
    public async Task<IActionResult> GetAuthenticationStatus(CancellationToken ct = default)
    {
        var status = await sender.Send(new GetAuthenticationSettingsStatusQuery(), ct);
        return Ok(ApiResponse<AuthenticationSettingsStatusDto>.SuccessResponse(status));
    }

    [HttpGet("notifications/status")]
    [Authorize(Policy = Permissions.Settings.Notifications.View)]
    public async Task<IActionResult> GetNotificationsStatus(CancellationToken ct = default)
    {
        var status = await sender.Send(new GetNotificationSettingsStatusQuery(), ct);
        return Ok(ApiResponse<NotificationSettingsStatusDto>.SuccessResponse(status));
    }

    [HttpPut("sections/{sectionKey}")]
    [Authorize(Policy = Permissions.Settings.Manage)]
    public async Task<IActionResult> UpdateSection(
        [FromRoute] string sectionKey,
        [FromBody] UpdatePlatformSettingSectionRequest request,
        CancellationToken ct = default)
    {
        var command = new UpdatePlatformSettingSectionCommand(
            sectionKey,
            request.Values,
            request.ExpectedConcurrencyStamp,
            request.Reason);

        var detail = await sender.Send(command, ct);
        return Ok(ApiResponse<PlatformSettingSectionDetailDto>.SuccessResponse(detail));
    }

    [HttpPost("sections/{sectionKey}/reset")]
    [Authorize(Policy = Permissions.Settings.RestoreDefaults)]
    public async Task<IActionResult> ResetSection(
        [FromRoute] string sectionKey,
        [FromBody] ResetPlatformSettingSectionRequest request,
        CancellationToken ct = default)
    {
        var command = new ResetPlatformSettingSectionCommand(
            sectionKey,
            request.SettingKeys,
            request.ExpectedConcurrencyStamp,
            request.Reason);

        var detail = await sender.Send(command, ct);
        return Ok(ApiResponse<PlatformSettingSectionDetailDto>.SuccessResponse(detail));
    }

    [HttpPost("general/assets/{assetKind}")]
    [Authorize(Policy = Permissions.Settings.Manage)]
    [RequestSizeLimit(2 * 1024 * 1024 + 65536)]
    public async Task<IActionResult> StageGeneralAsset(
        [FromRoute] string assetKind,
        IFormFile file,
        CancellationToken ct = default)
    {
        if (file is null)
        {
            throw Taboor_Application.Common.Exceptions.AppException.Validation("file", "Please provide a file to upload.");
        }

        await using var stream = file.OpenReadStream();
        var result = await sender.Send(
            new StageGeneralBrandingAssetCommand(assetKind, stream, file.FileName, file.Length),
            ct);
        return Ok(ApiResponse<StagedBrandingAssetResult>.SuccessResponse(result));
    }

    [HttpGet("general/assets/staging/{assetId}")]
    public async Task<IActionResult> GetStagedGeneralAsset(
        [FromRoute] string assetId,
        CancellationToken ct = default)
    {
        var asset = await sender.Send(new GetGeneralBrandingAssetQuery(assetId, IsStaging: true), ct);
        if (asset is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store, private";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(asset.Value.Stream, asset.Value.ContentType);
    }
}

[Route("api/public/platform-config")]
[ApiController]
[AllowAnonymous]
public class PublicPlatformConfigController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct = default)
    {
        var config = await sender.Send(new GetPublicPlatformConfigQuery(), ct);
        return Ok(ApiResponse<PublicPlatformConfigDto>.SuccessResponse(config));
    }
}

[Route("api/public/platform-branding")]
[ApiController]
[AllowAnonymous]
public class PublicPlatformBrandingAssetsController(ISender sender) : ControllerBase
{
    [HttpGet("assets/{assetId}")]
    public async Task<IActionResult> GetAsset([FromRoute] string assetId, CancellationToken ct = default)
    {
        var asset = await sender.Send(new GetGeneralBrandingAssetQuery(assetId, IsStaging: false), ct);
        if (asset is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(asset.Value.Stream, asset.Value.ContentType);
    }
}
