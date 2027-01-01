using MediatR;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.PlatformDashboard.Common;
using Taboor_Application.Features.PlatformDashboard.DTOs;
using Taboor_Application.Features.Settings.SystemHealth;

namespace Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardHealth;

public sealed record GetPlatformDashboardHealthQuery : IRequest<PlatformDashboardHealthDto>;

public sealed class GetPlatformDashboardHealthQueryHandler(
    ICurrentUserService currentUser,
    IPlatformPermissionService permissionService,
    ISystemHealthService systemHealthService)
    : IRequestHandler<GetPlatformDashboardHealthQuery, PlatformDashboardHealthDto>
{
    public async Task<PlatformDashboardHealthDto> Handle(GetPlatformDashboardHealthQuery request, CancellationToken ct)
    {
        if (!PlatformDashboardHelpers.TryComputeEffectiveUserId(currentUser, out var userId))
            throw AppException.Unauthorized("Authentication is required.");

        var permissions = await permissionService.GetEffectivePermissionsAsync(userId, ct);
        if (!permissions.Contains(Permissions.Dashboard.View))
            throw AppException.Forbidden("You do not have permission to view the platform dashboard.");

        var utcNow = DateTime.UtcNow;

        if (!permissions.Contains(Permissions.Settings.SystemHealth.View))
        {
            return new PlatformDashboardHealthDto(
                utcNow,
                HasWarnings: false,
                OverallState: DashboardWidgetStates.Unavailable,
                Components: new DashboardWidgetEnvelope<IReadOnlyList<DashboardHealthComponentDto>>(
                    DashboardWidgetStates.Unavailable,
                    null,
                    DashboardReasonCodes.Forbidden,
                    utcNow));
        }

        try
        {
            // Strictly read-only: NEVER execute storage write probes from dashboard.
            var snapshot = await systemHealthService.GetHealthSnapshotAsync(includeStorageWriteProbe: false, ct);
            var components = snapshot.Components
                .Select(c => new DashboardHealthComponentDto(
                    Key: c.Key,
                    Name: c.Name,
                    Status: c.Status.ToString(),
                    Summary: c.Summary,
                    LatencyMs: c.LatencyMs,
                    CheckedAtUtc: c.CheckedAtUtc))
                .ToList();

            var hasWarnings = snapshot.Components.Any(c =>
                c.Status is HealthCheckStatus.Degraded or HealthCheckStatus.Unhealthy or HealthCheckStatus.Unknown);

            return new PlatformDashboardHealthDto(
                snapshot.GeneratedAtUtc,
                HasWarnings: hasWarnings,
                OverallState: snapshot.OverallStatus.ToString(),
                Components: new DashboardWidgetEnvelope<IReadOnlyList<DashboardHealthComponentDto>>(
                    components.Count == 0 ? DashboardWidgetStates.Empty : DashboardWidgetStates.Available,
                    components,
                    DataAsOfUtc: snapshot.GeneratedAtUtc));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return new PlatformDashboardHealthDto(
                utcNow,
                HasWarnings: true,
                OverallState: DashboardWidgetStates.Error,
                Components: new DashboardWidgetEnvelope<IReadOnlyList<DashboardHealthComponentDto>>(
                    DashboardWidgetStates.Error,
                    null,
                    DashboardReasonCodes.SourceError,
                    utcNow));
        }
    }
}
