using Microsoft.AspNetCore.Authorization;

namespace Taboor_API.Authorization;

public sealed class PermissionRequirement(string permission) : IAuthorizationRequirement
{
    public string Permission { get; } = permission;
}
