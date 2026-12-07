using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Taboor_Application.Common.Security;

namespace Taboor_API.Authorization;

/// <summary>
/// Dynamically builds authorization policies for registered platform permissions
/// (e.g., [Authorize(Policy = Permissions.Roles.Create)]).
/// </summary>
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    : DefaultAuthorizationPolicyProvider(options)
{
    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (PermissionRegistry.Default.IsPlatformPermission(policyName))
        {
            return new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissionRequirement(policyName))
                .Build();
        }

        return await base.GetPolicyAsync(policyName);
    }
}
