using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Taboor_Application.Common.Interfaces;

namespace Taboor_Infrastructure.Services;

/// <summary>
/// Reads the authenticated user identity and optional X-Tenant-Id header from the current HTTP context.
/// </summary>
public class CurrentUserService(IHttpContextAccessor httpContextAccessor) : ICurrentUserService
{
    private const string TenantHeaderName = "X-Tenant-Id";

    public string? UserId =>
        httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier);

    public string? RequestedTenantIdRaw =>
        httpContextAccessor.HttpContext?.Request.Headers[TenantHeaderName].FirstOrDefault()?.Trim();

    public bool IsAuthenticated =>
        httpContextAccessor.HttpContext?.User?.Identity?.IsAuthenticated ?? false;
}
