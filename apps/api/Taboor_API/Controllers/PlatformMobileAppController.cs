using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.MobileApp;
using Taboor_Domain.Entities.Settings;

namespace Taboor_API.Controllers;

[Route("api/platform/settings/mobile-app")]
[ApiController]
[Authorize(Policy = Permissions.Settings.MobileApp.View)]
public class PlatformMobileAppController(
    IMobileAppPolicyService mobileAppPolicyService,
    ICurrentUserService currentUserService) : ControllerBase
{
    [HttpGet("{platform}")]
    public async Task<IActionResult> GetOverview([FromRoute] MobilePlatform platform, CancellationToken ct = default)
    {
        var result = await mobileAppPolicyService.GetPlatformOverviewAsync(platform, ct);
        return Ok(ApiResponse<MobileAppPlatformOverviewDto>.SuccessResponse(result));
    }

    private string? ActorDisplayName =>
        User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ??
        User.FindFirst("email")?.Value ??
        User.Identity?.Name;

    [HttpPost]
    [Authorize(Policy = Permissions.Settings.MobileApp.Manage)]
    public async Task<IActionResult> CreateDraft(
        [FromBody] CreateMobileReleasePolicyRequest request,
        CancellationToken ct = default)
    {
        var result = await mobileAppPolicyService.CreateDraftAsync(
            request, currentUserService.UserId, ActorDisplayName, ct);
        return Ok(ApiResponse<MobileAppReleasePolicyDto>.SuccessResponse(result));
    }

    [HttpPost("{id:guid}/activate")]
    [Authorize(Policy = Permissions.Settings.MobileApp.Activate)]
    public async Task<IActionResult> Activate(
        [FromRoute] Guid id,
        [FromBody] MobilePolicyActionRequest request,
        CancellationToken ct = default)
    {
        var result = await mobileAppPolicyService.ActivateAsync(
            id, request, currentUserService.UserId, ActorDisplayName, ct);
        return Ok(ApiResponse<MobileAppReleasePolicyDto>.SuccessResponse(result));
    }

    [HttpPost("{id:guid}/schedule")]
    [Authorize(Policy = Permissions.Settings.MobileApp.Schedule)]
    public async Task<IActionResult> Schedule(
        [FromRoute] Guid id,
        [FromBody] ScheduleMobilePolicyRequest request,
        CancellationToken ct = default)
    {
        var result = await mobileAppPolicyService.ScheduleAsync(
            id, request, currentUserService.UserId, User.Identity?.Name, ct);
        return Ok(ApiResponse<MobileAppReleasePolicyDto>.SuccessResponse(result));
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = Permissions.Settings.MobileApp.Schedule)]
    public async Task<IActionResult> Cancel(
        [FromRoute] Guid id,
        [FromBody] MobilePolicyActionRequest request,
        CancellationToken ct = default)
    {
        var result = await mobileAppPolicyService.CancelAsync(
            id, request.ExpectedConcurrencyStamp, currentUserService.UserId, ct);
        return Ok(ApiResponse<MobileAppReleasePolicyDto>.SuccessResponse(result));
    }
}

[Route("api/public/mobile-app-config")]
[ApiController]
[AllowAnonymous]
public class PublicMobileAppController(IMobileAppPolicyService mobileAppPolicyService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetPublicConfig(
        [FromQuery] MobilePlatform platform = MobilePlatform.Android,
        [FromQuery] string? currentVersion = null,
        CancellationToken ct = default)
    {
        var result = await mobileAppPolicyService.GetPublicConfigAsync(platform, currentVersion, ct);
        return Ok(ApiResponse<PublicMobileAppConfigDto>.SuccessResponse(result));
    }
}
