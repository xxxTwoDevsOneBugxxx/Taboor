using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Jobs.DTOs;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services.Billing;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerShard4")]
[Trait("RequiresSqlServer", "true")]
public class BillingAutomationJobsIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SqlServerLocalDbFactory _factory = new(4);

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private async Task<HttpClient> CreateClientWithPermissionsAsync(string email, params string[] permissions)
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

            var roleName = $"JobsRole-{Guid.NewGuid():N}"[..24];
            var role = new ApplicationRole { Name = roleName, Description = "Billing jobs test role" };
            await roleManager.CreateAsync(role);

            foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Billing Jobs Admin",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            await userManager.CreateAsync(user, "Test@1234");
            await userManager.AddToRoleAsync(user, roleName);
        }

        return await _factory.CreateClientForEmailAsync(email);
    }

    [Fact]
    public async Task BillingAutomation_RespectsPd13NullMaxRetries_ExpiresGracePeriod_AndSupportsJobsMonitor()
    {
        Guid subId;
        Guid retryJobId;
        Guid graceJobId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"AutoClinic {suffix}", $"auto-{suffix}", $"auto-{suffix}@taboor.test", "01012345678");
            tenant.Activate();
            var limits = new PlanResourceLimits(1, 5, 5, 5, 5, 5, 50, 100, 10);
            var plan = Plan.Create($"AutoPlan {suffix}", "Plan", limits, isActive: true);
            db.Tenants.Add(tenant);
            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            var sub = TenantSubscription.CreateActive(
                tenant.Id, plan.Id, null, 500m, "EGP", BillingCycle.Monthly,
                limits, DateTime.UtcNow.AddDays(-35), DateTime.UtcNow.AddDays(-5), plan.Name);
            sub.EnterPastDueGracePeriod(DateTime.UtcNow.AddDays(-2));
            db.TenantSubscriptions.Add(sub);
            await db.SaveChangesAsync();
            subId = sub.Id;

            var retryJob = BillingScheduledJob.Schedule(
                BillingJobType.PaymentRetry, BillingEnvironment.Test, $"retry-{suffix}", DateTime.UtcNow.AddMinutes(-1), sub.Id, tenant.Id);
            var graceJob = BillingScheduledJob.Schedule(
                BillingJobType.GracePeriodExpiration, BillingEnvironment.Test, $"grace-{suffix}", DateTime.UtcNow.AddMinutes(-1), sub.Id, tenant.Id);
            db.BillingScheduledJobs.AddRange(retryJob, graceJob);
            await db.SaveChangesAsync();
            retryJobId = retryJob.Id;
            graceJobId = graceJob.Id;
        }

        // Run deterministic sweep
        var worker = _factory.Services.GetRequiredService<BillingAutomationBackgroundService>();
        var processed = await worker.RunSweepOnceAsync();
        Assert.True(processed >= 2);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sub = await db.TenantSubscriptions.AsNoTracking().FirstAsync(s => s.Id == subId);
            var retryJob = await db.BillingScheduledJobs.AsNoTracking().FirstAsync(j => j.Id == retryJobId);
            var graceJob = await db.BillingScheduledJobs.AsNoTracking().FirstAsync(j => j.Id == graceJobId);

            Assert.Equal(SubscriptionStatus.Expired, sub.Status);
            Assert.Equal(BillingJobStatus.Completed, graceJob.Status);
            Assert.Equal(BillingJobStatus.Failed, retryJob.Status);
            Assert.Contains("PD-13", retryJob.LastErrorSafe);
        }

        var client = await CreateClientWithPermissionsAsync(
            "jobs-admin@taboor.test",
            Permissions.Billing.View,
            Permissions.Billing.Override);

        var summaryResp = await client.GetAsync("/api/platform/billing/jobs/summary");
        Assert.Equal(HttpStatusCode.OK, summaryResp.StatusCode);
        var summary = (await summaryResp.Content.ReadFromJsonAsync<ApiResponse<BillingJobsSummaryDto>>(JsonOptions))!.Data!;
        Assert.True(summary.CompletedCount >= 1);
        Assert.True(summary.FailedCount >= 1);

        var retryResp = await client.PostAsync($"/api/platform/billing/jobs/{retryJobId}/retry", null);
        Assert.Equal(HttpStatusCode.OK, retryResp.StatusCode);
        var retried = (await retryResp.Content.ReadFromJsonAsync<ApiResponse<BillingScheduledJobDto>>(JsonOptions))!.Data!;
        Assert.Equal(BillingJobStatus.Pending, retried.Status);
    }

    [Fact]
    public async Task H1_PaymentRetry_WithMaxRetriesConfigured_WithoutSavedCardChargeCapability_MarksFailedNotCompleted()
    {
        Guid retryJobId;

        using (var scope = _factory.Services.CreateScope())
        {
            var settingsSvc = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
            await settingsSvc.GetAuthoritativeAsync();

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.BillingSettings.ExecuteUpdateAsync(
                s => s.SetProperty(b => b.MaxPaymentRetryAttempts, 3));
            settingsSvc.InvalidateLocalCache();

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = Tenant.Create($"H1Clinic {suffix}", $"h1-{suffix}", $"h1-{suffix}@taboor.test", "01012345678");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var retryJob = BillingScheduledJob.Schedule(
                BillingJobType.PaymentRetry, BillingEnvironment.Test, $"h1-retry-{suffix}", DateTime.UtcNow.AddMinutes(-1), Guid.NewGuid(), tenant.Id);
            db.BillingScheduledJobs.Add(retryJob);
            await db.SaveChangesAsync();
            retryJobId = retryJob.Id;
        }

        var worker = _factory.Services.GetRequiredService<BillingAutomationBackgroundService>();
        var processed = await worker.RunSweepOnceAsync();
        if (processed == 0)
        {
            await Task.Delay(500);
            processed = await worker.RunSweepOnceAsync();
        }
        Assert.True(processed >= 1);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var jobDb = await verifyDb.BillingScheduledJobs.AsNoTracking().FirstAsync(j => j.Id == retryJobId);
        Assert.Equal(BillingJobStatus.Failed, jobDb.Status);
        Assert.Contains("saved-card", jobDb.LastErrorSafe, StringComparison.OrdinalIgnoreCase);
    }
}
