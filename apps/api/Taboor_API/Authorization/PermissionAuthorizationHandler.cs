using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Taboor_Application.Common.Interfaces;

namespace Taboor_API.Authorization;

/// <summary>
/// Evaluates <see cref="PermissionRequirement"/> against trusted server-side active roles
/// via <see cref="IPlatformPermissionService"/>.
/// </summary>
public sealed class PermissionAuthorizationHandler(IPlatformPermissionService permissionService)
    : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        if (await permissionService.HasPermissionAsync(userId, requirement.Permission))
        {
            context.Succeed(requirement);
        }
    }
}
