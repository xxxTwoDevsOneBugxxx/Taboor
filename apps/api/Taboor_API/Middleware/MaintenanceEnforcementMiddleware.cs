using System.Globalization;
using System.Net;
using System.Text.Json;
using Taboor_Application.Common;
using Taboor_Application.Features.Settings.Maintenance;

namespace Taboor_API.Middleware;

public sealed class MaintenanceEnforcementMiddleware(RequestDelegate next)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task InvokeAsync(HttpContext context, IMaintenanceRuntimeService maintenanceService)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (!path.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        // Safe bypasses: platform admin settings/recovery & public config/health & core auth/recovery
        if (IsAlwaysAllowedPath(path))
        {
            await next(context);
            return;
        }

        var status = await maintenanceService.GetEffectiveStatusAsync(context.RequestAborted);
        if (!status.IsActive || status.EffectiveMode == MaintenanceModeType.None)
        {
            await next(context);
            return;
        }

        var blocked = status.EffectiveMode switch
        {
            MaintenanceModeType.FullPublicService => !IsPlatformAdminPath(path),
            MaintenanceModeType.MobileOnly => IsMobileBoundaryPath(path),
            MaintenanceModeType.BusinessDashboardOnly => IsBusinessBoundaryPath(path),
            MaintenanceModeType.ReadOnly => IsMutationMethod(context.Request.Method) && !IsPlatformAdminPath(path),
            _ => false
        };

        if (!blocked)
        {
            await next(context);
            return;
        }

        context.Response.StatusCode = (int)HttpStatusCode.ServiceUnavailable;
        context.Response.ContentType = "application/json; charset=utf-8";
        if (status.RetryAfterSeconds.HasValue)
        {
            context.Response.Headers.RetryAfter = status.RetryAfterSeconds.Value.ToString(CultureInfo.InvariantCulture);
        }

        var isAr = CultureInfo.CurrentUICulture.Name.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
        var message = isAr ? status.MessageAr : status.MessageEn;

        var payload = new
        {
            success = false,
            statusCode = 503,
            message,
            error = message,
            errorCode = "MAINTENANCE_MODE_ACTIVE",
            data = new
            {
                mode = status.EffectiveMode.ToString(),
                scheduledEndUtc = status.ScheduledEndUtc,
                messageEn = status.MessageEn,
                messageAr = status.MessageAr
            }
        };

        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions), context.RequestAborted);
    }

    private static bool IsAlwaysAllowedPath(string path) =>
        path.StartsWith("/api/platform/settings", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/api/public/", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/api/Auth/login", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/api/Auth/refresh", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/api/Auth/revoke", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/api/Auth/logout", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/api/Auth/csrf-token", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/api/Auth/forgot-password", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/api/Auth/verify-reset-code", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/api/Auth/reset-password", StringComparison.OrdinalIgnoreCase);

    private static bool IsPlatformAdminPath(string path) =>
        path.StartsWith("/api/platform", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/api/plans", StringComparison.OrdinalIgnoreCase) ||
        (path.StartsWith("/api/tenants", StringComparison.OrdinalIgnoreCase) &&
         !path.StartsWith("/api/tenants/me", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Enforces mobile-only maintenance using explicit mobile-dedicated route boundaries only
    /// (never trusting X-Client-Type, User-Agent, cookie count, or Bearer header presence).
    /// </summary>
    private static bool IsMobileBoundaryPath(string path) =>
        path.StartsWith("/api/mobile", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/api/Auth/GoogleMobile", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/api/Auth/FacebookMobile", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/api/support/customer", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Enforces Business Dashboard-only maintenance on explicit business-dashboard routes.
    /// Shared Support routes (/api/support/tickets/{id}/attachments, /api/support/attachments/{id},
    /// /api/support/temp-access/...) and /api/support/customer/* are excluded so shared/mobile traffic is not blocked.
    /// </summary>
    private static bool IsBusinessBoundaryPath(string path) =>
        path.StartsWith("/api/tenants/me", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/api/branches", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/api/services", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/api/support/business", StringComparison.OrdinalIgnoreCase);

    private static bool IsMutationMethod(string method) =>
        HttpMethods.IsPost(method) ||
        HttpMethods.IsPut(method) ||
        HttpMethods.IsPatch(method) ||
        HttpMethods.IsDelete(method);
}
