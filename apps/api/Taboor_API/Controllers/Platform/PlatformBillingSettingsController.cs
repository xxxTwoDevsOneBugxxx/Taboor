using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Settings.Commands.ActivateLiveBillingEnvironment;
using Taboor_Application.Features.Billing.Settings.Commands.UpdateBillingSettings;
using Taboor_Application.Features.Billing.Settings.DTOs;
using Taboor_Application.Features.Billing.Settings.Queries.GetBillingSettings;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/billing/settings")]
[ApiController]
[Authorize(Policy = Permissions.Billing.View)]
public sealed class PlatformBillingSettingsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct = default)
    {
        var result = await sender.Send(new GetBillingSettingsQuery(), ct);
        return Ok(ApiResponse<BillingSettingsDto>.SuccessResponse(result));
    }

    [HttpPut]
    [Authorize(Policy = Permissions.Billing.ManageSettings)]
    public async Task<IActionResult> Update([FromBody] UpdateBillingSettingsCommand command, CancellationToken ct = default)
    {
        var result = await sender.Send(command, ct);
        return Ok(ApiResponse<BillingSettingsDto>.SuccessResponse(result, "Billing settings updated successfully."));
    }

    [HttpPost("activate-live")]
    [Authorize(Policy = Permissions.Billing.ManageSettings)]
    [Authorize(Policy = Permissions.Billing.ManageGateways)]
    public async Task<IActionResult> ActivateLive(
        [FromBody] ActivateLiveBillingEnvironmentCommand command,
        CancellationToken ct = default)
    {
        var result = await sender.Send(command, ct);
        return Ok(ApiResponse<BillingSettingsDto>.SuccessResponse(result, "Live billing environment activated successfully."));
    }
}
