using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Taboor_Application.Common.Interfaces;

namespace Taboor_Infrastructure.Services;

/// <summary>
/// Reads the authenticated user identity, optional X-Tenant-Id header, and request metadata from the current HTTP context.
/// </summary>
public class CurrentUserService(IHttpContextAccessor httpContextAccessor) : ICurrentUserService
{
    private const string TenantHeaderName = "X-Tenant-Id";
    private const string ClientTypeHeaderName = "X-Client-Type";
    private const string DeviceNameHeaderName = "X-Device-Name";

    public string? UserId =>
        httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier);

    public string? RequestedTenantIdRaw =>
        httpContextAccessor.HttpContext?.Request.Headers[TenantHeaderName].FirstOrDefault()?.Trim();

    public bool IsAuthenticated =>
        httpContextAccessor.HttpContext?.User?.Identity?.IsAuthenticated ?? false;

    public string? IpAddress =>
        httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public string? CorrelationId =>
        httpContextAccessor.HttpContext?.TraceIdentifier;

    public string? ClientType =>
        httpContextAccessor.HttpContext?.Request.Headers[ClientTypeHeaderName].FirstOrDefault()?.Trim();

    public string? DeviceName =>
        httpContextAccessor.HttpContext?.Request.Headers[DeviceNameHeaderName].FirstOrDefault()?.Trim();

    public string? OperatingSystem
    {
        get
        {
            var ua = httpContextAccessor.HttpContext?.Request.Headers.UserAgent.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(ua)) return null;
            if (ua.Contains("Windows", StringComparison.OrdinalIgnoreCase)) return "Windows";
            if (ua.Contains("iPhone", StringComparison.OrdinalIgnoreCase) || ua.Contains("iPad", StringComparison.OrdinalIgnoreCase)) return "iOS";
            if (ua.Contains("Android", StringComparison.OrdinalIgnoreCase)) return "Android";
            if (ua.Contains("Mac OS X", StringComparison.OrdinalIgnoreCase)) return "macOS";
            if (ua.Contains("Linux", StringComparison.OrdinalIgnoreCase)) return "Linux";
            return null;
        }
    }

    public string? Browser
    {
        get
        {
            var ua = httpContextAccessor.HttpContext?.Request.Headers.UserAgent.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(ua)) return null;
            if (ua.Contains("Edg/", StringComparison.OrdinalIgnoreCase)) return "Edge";
            if (ua.Contains("Chrome/", StringComparison.OrdinalIgnoreCase)) return "Chrome";
            if (ua.Contains("Firefox/", StringComparison.OrdinalIgnoreCase)) return "Firefox";
            if (ua.Contains("Safari/", StringComparison.OrdinalIgnoreCase) && !ua.Contains("Chrome/", StringComparison.OrdinalIgnoreCase)) return "Safari";
            return null;
        }
    }

    public string? UserAgent
    {
        get
        {
            var ua = httpContextAccessor.HttpContext?.Request.Headers.UserAgent.FirstOrDefault()?.Trim();
            if (string.IsNullOrWhiteSpace(ua)) return null;
            return ua.Length > 512 ? ua[..512] : ua;
        }
    }
}
