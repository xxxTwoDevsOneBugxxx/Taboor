using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.SystemHealth;

namespace Taboor_API.Controllers;

[Route("api/platform/settings/system-health")]
[ApiController]
[Authorize(Policy = Permissions.Settings.SystemHealth.View)]
public class PlatformSystemHealthController(ISystemHealthService systemHealthService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetSnapshot(CancellationToken ct = default)
    {
        var result = await systemHealthService.GetHealthSnapshotAsync(includeStorageWriteProbe: false, ct);
        return Ok(ApiResponse<SystemHealthSnapshotDto>.SuccessResponse(result));
    }

    [HttpPost("run-diagnostics")]
    [Authorize(Policy = Permissions.Settings.SystemHealth.RunDiagnostics)]
    public async Task<IActionResult> RunDiagnostics(CancellationToken ct = default)
    {
        var result = await systemHealthService.GetHealthSnapshotAsync(includeStorageWriteProbe: true, ct);
        return Ok(ApiResponse<SystemHealthSnapshotDto>.SuccessResponse(result));
    }
}
