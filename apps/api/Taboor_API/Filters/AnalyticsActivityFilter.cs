using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Taboor_Application.Common.Interfaces;

namespace Taboor_API.Filters;

/// <summary>
/// Records meaningful authenticated user engagement (DAU/WAU/MAU) without counting
/// anonymous traffic, failed requests, token refreshes, health checks, or background polling.
/// </summary>
public sealed class AnalyticsActivityFilter(
    ICurrentUserService currentUserService,
    IAnalyticsInstrumentationService analytics) : IAsyncActionFilter
{
    private static readonly HashSet<string> ExcludedControllerPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Exports"
    };

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();

        if (executed.Exception is not null && !executed.ExceptionHandled)
        {
            return;
        }

        if (executed.Result is IStatusCodeActionResult statusResult &&
            statusResult.StatusCode.HasValue &&
            statusResult.StatusCode.Value >= 400)
        {
            return;
        }

        if (!currentUserService.IsAuthenticated || string.IsNullOrWhiteSpace(currentUserService.UserId))
        {
            return;
        }

        var path = context.HttpContext.Request.Path.Value ?? string.Empty;
        var method = context.HttpContext.Request.Method;

        // Exclude token refreshes, CSRF checks, and export job polling
        if (path.Contains("/Auth/refresh", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("/Auth/csrf-token", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("/health", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var controllerName = context.RouteData.Values["controller"]?.ToString() ?? string.Empty;
        if (ExcludedControllerPrefixes.Contains(controllerName) && HttpMethods.IsGet(method))
        {
            return;
        }

        // Only count meaningful interactive actions (non-GET mutations, or explicit report/auth/view endpoints)
        if (HttpMethods.IsGet(method) &&
            !path.Contains("/api/platform/reports", StringComparison.OrdinalIgnoreCase) &&
            !path.Contains("/api/Auth/me", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await analytics.RecordUserActivityAsync(currentUserService.UserId, context.HttpContext.RequestAborted);
    }
}
