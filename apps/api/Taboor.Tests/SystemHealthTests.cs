using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.SystemHealth;
using Taboor_Domain.Entities;
using Xunit;

namespace Taboor.Tests;

public class SystemHealthTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public SystemHealthTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<HttpClient> CreateClientWithPermissionsAsync(params string[] permissions)
    {
        var email = $"health-{Guid.NewGuid():N}@taboor.local";
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var roleName = $"HealthRole_{Guid.NewGuid():N}";
        var role = ApplicationRole.CreateCustom(roleName, "System health test role");
        await roleManager.CreateAsync(role);
        foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Health Tester",
            PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true
        };
        await userManager.CreateAsync(user, "Test@1234");
        await userManager.AddToRoleAsync(user, roleName);

        var client = _factory.CreateClient();
        var jwt = await _factory.GenerateJwtForEmailAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    [Fact]
    public async Task SystemHealth_Authorization_RealChecks_And_StorageProbe_Work()
    {
        var unauthClient = await CreateClientWithPermissionsAsync();
        var viewerClient = await CreateClientWithPermissionsAsync(Permissions.Settings.SystemHealth.View);
        var operatorClient = await CreateClientWithPermissionsAsync(
            Permissions.Settings.SystemHealth.View,
            Permissions.Settings.SystemHealth.RunDiagnostics);

        // Unauthorized -> 403
        Assert.Equal(HttpStatusCode.Forbidden, (await unauthClient.GetAsync("/api/platform/settings/system-health")).StatusCode);

        // Viewer can read snapshot, cannot run diagnostics probe
        var getRes = await viewerClient.GetAsync("/api/platform/settings/system-health");
        Assert.Equal(HttpStatusCode.OK, getRes.StatusCode);
        var snap = (await getRes.Content.ReadFromJsonAsync<ApiResponse<SystemHealthSnapshotDto>>(JsonOptions))!.Data!;
        Assert.NotEmpty(snap.RuntimeVersion);
        Assert.Contains(snap.Components, c => c.Key == "database" && c.Status == HealthCheckStatus.Healthy);
        Assert.Contains(snap.Components, c => c.Key == "signalr" && c.Status == HealthCheckStatus.Unknown);

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await viewerClient.PostAsync("/api/platform/settings/system-health/run-diagnostics", null)).StatusCode);

        // Operator can run storage & DB probe
        var diagRes = await operatorClient.PostAsync("/api/platform/settings/system-health/run-diagnostics", null);
        Assert.Equal(HttpStatusCode.OK, diagRes.StatusCode);
        var diag = (await diagRes.Content.ReadFromJsonAsync<ApiResponse<SystemHealthSnapshotDto>>(JsonOptions))!.Data!;
        var storage = diag.Components.Single(c => c.Key == "storage");
        Assert.Equal(HealthCheckStatus.Healthy, storage.Status);
        Assert.Contains("Read/write probe OK", storage.Summary);
        Assert.True(diag.TotalRequestsObserved >= 1);
    }

    [Fact]
    public void SystemHealthTelemetry_Tracks_5xx_QueueEviction_And_BackgroundSweeps()
    {
        var telemetry = new SystemHealthTelemetry();
        for (var i = 0; i < 510; i++)
        {
            telemetry.RecordHttpRequest(i % 2 == 0 ? 12.5 : 45.0, i == 0 ? 500 : 200);
        }

        telemetry.RecordBackgroundSweep(DateTime.UtcNow, "Sweep error");
        var snap1 = telemetry.GetSnapshot();
        Assert.Equal(510, snap1.TotalRequests);
        Assert.Equal(1, snap1.ServerErrors);
        Assert.NotNull(snap1.AvgLatencyMs);
        Assert.Equal("Sweep error", snap1.LastSweepError);

        telemetry.RecordBackgroundSweep(DateTime.UtcNow, null);
        var snap2 = telemetry.GetSnapshot();
        Assert.Null(snap2.LastSweepError);
    }

    [Fact]
    public async Task PlatformOperationsBackgroundService_Executes_Sweep_And_Updates_Telemetry()
    {
        using var scope = _factory.Services.CreateScope();
        var telemetry = scope.ServiceProvider.GetRequiredService<SystemHealthTelemetry>();
        var scopeFactory = scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>();
        var logger = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Taboor_Infrastructure.Services.Settings.PlatformOperationsBackgroundService>>();
        var bg = new Taboor_Infrastructure.Services.Settings.PlatformOperationsBackgroundService(scopeFactory, telemetry, logger);

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
        await bg.StartAsync(cts.Token);
        await Task.Delay(300);
        await bg.StopAsync(CancellationToken.None);

        var snap = telemetry.GetSnapshot();
        Assert.NotNull(snap.LastSweepUtc);
    }
}
