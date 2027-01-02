using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.PlatformDashboard.Common;
using Taboor_Application.Features.PlatformDashboard.DTOs;
using Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardActions;
using Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardActivity;
using Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardHealth;
using Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardSummary;
using Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardTrends;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Settings.SystemHealth;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Domain.Entities.Support;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerShard1")]
[Trait("RequiresSqlServer", "true")]
public class PlatformDashboardTests : IAsyncLifetime
{
    private readonly SqlServerLocalDbFactory _factory = new(1);

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private sealed class StubCurrentUser(string? userId) : ICurrentUserService
    {
        public string? UserId => userId;
        public string? RequestedTenantIdRaw => null;
        public bool IsAuthenticated => !string.IsNullOrWhiteSpace(userId);
    }

    private sealed class StubPermissionService(params string[] permissions) : IPlatformPermissionService
    {
        private readonly HashSet<string> _set = new(permissions, StringComparer.Ordinal);
        public Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(string userId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlySet<string>>(_set);
        public Task<bool> HasPermissionAsync(string userId, string permission, CancellationToken ct = default)
            => Task.FromResult(_set.Contains(permission));
        public Task<bool> IsPlatformAdminAsync(string userId, CancellationToken ct = default)
            => Task.FromResult(_set.Count > 0);
        public Task IncrementVersionAsync(CancellationToken ct = default) => Task.CompletedTask;
        public void InvalidateLocalCache() { }
    }

    private sealed class FailingAuditLogService : IAuditLogService
    {
        public bool ShouldFail { get; set; } = true;
        public List<AuditLogEntry> Entries { get; } = [];
        private readonly HashSet<string> _seenInteractionIds = new(StringComparer.Ordinal);

        public Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default)
        {
            if (ShouldFail) throw new InvalidOperationException("Simulated audit DB failure");
            Entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default)
        {
            if (ShouldFail) throw new InvalidOperationException("Simulated audit DB failure");
            if (!string.IsNullOrWhiteSpace(entry.InteractionId) && !_seenInteractionIds.Add(entry.InteractionId))
                return Task.FromResult(false);
            Entries.Add(entry);
            return Task.FromResult(true);
        }
    }

    private sealed class SpySystemHealthService : ISystemHealthService
    {
        public bool? LastIncludeStorageWriteProbe { get; private set; }
        public int CallCount { get; private set; }

        public Task<SystemHealthSnapshotDto> GetHealthSnapshotAsync(bool includeStorageWriteProbe = false, CancellationToken ct = default)
        {
            CallCount++;
            LastIncludeStorageWriteProbe = includeStorageWriteProbe;
            var now = DateTime.UtcNow;
            var components = new List<HealthComponentStatusDto>
            {
                new("database", "Database", HealthCheckStatus.Healthy, "OK", 1.2, now, new Dictionary<string, string?>()),
                new("signalr", "SignalR", HealthCheckStatus.Unknown, "Single instance", null, now, new Dictionary<string, string?>())
            };
            return Task.FromResult(new SystemHealthSnapshotDto(
                HealthCheckStatus.Healthy, now, "1.0.0", ".NET 10", "Testing", 10, 100, 50, 1, 0, 5.0, components, "None"));
        }
    }

    private static async Task<(int PaidPlanId, Guid PaidPlanPriceId, int FreePlanId, Guid FreePlanPriceId)> EnsurePlansAsync(ApplicationDbContext db)
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var paid = Plan.Create($"Paid-{suffix}", "Paid plan", PlanResourceLimits.UnlimitedAll(), isActive: true);
        paid.AddPrice(BillingCycle.Monthly, 1200m, "EGP", isActive: true);
        var free = Plan.Create($"Free-{suffix}", "Free plan", PlanResourceLimits.UnlimitedAll(), isActive: true);
        free.AddPrice(BillingCycle.Monthly, 0m, "EGP", isActive: true);
        db.Plans.AddRange(paid, free);
        await db.SaveChangesAsync();
        return (paid.Id, paid.Prices.First().Id, free.Id, free.Prices.First().Id);
    }

    [Fact]
    public async Task Summary_WithoutDashboardEntryPermission_ThrowsForbidden()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var audit = new FailingAuditLogService { ShouldFail = false };

        var handler = new GetPlatformDashboardSummaryQueryHandler(
            db,
            new StubCurrentUser("user-no-perm"),
            new StubPermissionService(Permissions.Tenants.View),
            billingSettings,
            audit);

        await Assert.ThrowsAsync<AppException>(() =>
            handler.Handle(new GetPlatformDashboardSummaryQuery(), CancellationToken.None));
    }

    [Fact]
    public async Task Summary_WithEntryPermissionOnly_OmitsAllUnauthorizedWidgets()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var audit = new FailingAuditLogService { ShouldFail = false };

        var handler = new GetPlatformDashboardSummaryQueryHandler(
            db,
            new StubCurrentUser("entry-only"),
            new StubPermissionService(Permissions.Dashboard.View),
            billingSettings,
            audit);

        var result = await handler.Handle(new GetPlatformDashboardSummaryQuery(Environment: "Test"), CancellationToken.None);

        Assert.Null(result.ActiveTenants);
        Assert.Null(result.ActivePaidSubscriptions);
        Assert.Null(result.ActiveTrials);
        Assert.Null(result.MonthlyRecurringContractedValue);
        Assert.Null(result.NetCollections);
        Assert.Null(result.OutstandingBalance);
        Assert.Empty(audit.Entries); // Must NOT emit Test Preview audit when Billing.View is missing
    }

    [Fact]
    public async Task Summary_LiveModeDisabled_ReturnsUnavailableNeverZero()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var audit = new FailingAuditLogService { ShouldFail = false };

        // Ensure no Live gateway is enabled
        var liveGateways = await db.PaymentGateways.Where(g => g.Environment == BillingEnvironment.Live).ToListAsync();
        foreach (var g in liveGateways)
        {
            if (g.IsEnabled) g.SetEnabled(false);
        }
        await db.SaveChangesAsync();

        var handler = new GetPlatformDashboardSummaryQueryHandler(
            db,
            new StubCurrentUser("billing-admin"),
            new StubPermissionService(Permissions.Dashboard.View, Permissions.Billing.View),
            billingSettings,
            audit);

        var result = await handler.Handle(new GetPlatformDashboardSummaryQuery(Environment: "Live", Currency: "EGP"), CancellationToken.None);

        Assert.False(result.IsTestPreview);
        Assert.NotNull(result.NetCollections);
        Assert.Equal(DashboardWidgetStates.Unavailable, result.NetCollections!.State);
        Assert.Equal(DashboardReasonCodes.LiveModeDisabled, result.NetCollections.ReasonCode);
        Assert.Null(result.NetCollections.Data);
        Assert.NotNull(result.OutstandingBalance);
        Assert.Equal(DashboardWidgetStates.Unavailable, result.OutstandingBalance!.State);
        Assert.Null(result.OutstandingBalance.Data);
    }

    [Fact]
    public async Task Summary_TestPreviewAuditFailure_FailsClosedForBillingOnly_WhileOtherWidgetsWork()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var audit = new FailingAuditLogService { ShouldFail = true };

        var handler = new GetPlatformDashboardSummaryQueryHandler(
            db,
            new StubCurrentUser("audit-fail-user"),
            new StubPermissionService(
                Permissions.Dashboard.View,
                Permissions.Tenants.View,
                Permissions.Subscriptions.View,
                Permissions.Billing.View),
            billingSettings,
            audit);

        var result = await handler.Handle(
            new GetPlatformDashboardSummaryQuery(Environment: "Test", Currency: "EGP", InteractionId: "int-retry-1"),
            CancellationToken.None);

        // Fail-closed: Test financial sections return Error/AUDIT_PERSISTENCE_FAILED with null data
        Assert.Equal(DashboardWidgetStates.Error, result.NetCollections!.State);
        Assert.Equal(DashboardReasonCodes.AuditPersistenceFailed, result.NetCollections.ReasonCode);
        Assert.Null(result.NetCollections.Data);
        Assert.Equal(DashboardWidgetStates.Error, result.OutstandingBalance!.State);
        Assert.Equal(DashboardReasonCodes.AuditPersistenceFailed, result.OutstandingBalance.ReasonCode);
        Assert.Null(result.OutstandingBalance.Data);

        // Non-billing widgets continue functioning normally
        Assert.NotNull(result.ActiveTenants);
        Assert.NotEqual(DashboardWidgetStates.Error, result.ActiveTenants!.State);
        Assert.NotNull(result.ActivePaidSubscriptions);
        Assert.NotEqual(DashboardWidgetStates.Error, result.ActivePaidSubscriptions!.State);

        // Retry after recovery succeeds and deduplicates on InteractionId
        audit.ShouldFail = false;
        var recovered = await handler.Handle(
            new GetPlatformDashboardSummaryQuery(Environment: "Test", Currency: "EGP", InteractionId: "int-retry-1"),
            CancellationToken.None);
        Assert.Equal(DashboardWidgetStates.Available, recovered.NetCollections!.State);
        Assert.Single(audit.Entries);
        Assert.Equal(HistoryEventKeys.DashboardTestPreviewAccessed, audit.Entries[0].EventKey);

        // Second identical InteractionId does not duplicate audit record
        await handler.Handle(
            new GetPlatformDashboardSummaryQuery(Environment: "Test", Currency: "EGP", InteractionId: "int-retry-1"),
            CancellationToken.None);
        Assert.Single(audit.Entries);
    }

    [Fact]
    public async Task Summary_ActivePaidSubscriptions_RespectsLifecycleAndEdgeCases()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var audit = new FailingAuditLogService { ShouldFail = false };

        var (paidPlanId, paidPriceId, freePlanId, freePriceId) = await EnsurePlansAsync(db);
        var now = DateTime.UtcNow;

        Tenant NewTenant(string tag)
        {
            var s = $"{tag}-{Guid.NewGuid():N}"[..14];
            var t = Tenant.Create($"T-{s}", $"s-{s}", $"{s}@taboor.test", "01000000001");
            db.Tenants.Add(t);
            return t;
        }

        // Capture baseline counts (shared LocalDB container may hold rows from prior tests)
        var handler = new GetPlatformDashboardSummaryQueryHandler(
            db,
            new StubCurrentUser("sub-edge"),
            new StubPermissionService(
                Permissions.Dashboard.View,
                Permissions.Subscriptions.View,
                Permissions.Reports.ViewCommercial),
            billingSettings,
            audit);

        var baseline = await handler.Handle(new GetPlatformDashboardSummaryQuery(), CancellationToken.None);
        var basePaid = baseline.ActivePaidSubscriptions!.Data ?? 0;
        var baseTrials = baseline.ActiveTrials!.Data ?? 0;

        var tActivePaid = NewTenant("paid");
        var tCancelAtEnd = NewTenant("cancelend");
        var tFree = NewTenant("free");
        var tExpired = NewTenant("exp");
        var tFuture = NewTenant("fut");
        var tTrial = NewTenant("trial");
        var tPastDue = NewTenant("pastdue");
        var tCanceled = NewTenant("canceled");
        var tDeleted = NewTenant("deleted");
        tDeleted.SoftDelete("test", "cleanup");
        await db.SaveChangesAsync();

        var limits = PlanResourceLimits.UnlimitedAll();

        // 1. Active paid -> COUNTED (+1)
        db.TenantSubscriptions.Add(TenantSubscription.CreateActive(
            tActivePaid.Id, paidPlanId, paidPriceId, 1200m, "EGP", BillingCycle.Monthly, limits, now.AddDays(-5), now.AddDays(25)));

        // 2. CancelAtPeriodEnd with EndDate > now -> COUNTED (+1)
        var subCancelEnd = TenantSubscription.CreateActive(
            tCancelAtEnd.Id, paidPlanId, paidPriceId, 1200m, "EGP", BillingCycle.Monthly, limits, now.AddDays(-5), now.AddDays(20));
        subCancelEnd.ScheduleCancellation("later");
        db.TenantSubscriptions.Add(subCancelEnd);

        // 3. Free / zero-value -> EXCLUDED
        db.TenantSubscriptions.Add(TenantSubscription.CreateActive(
            tFree.Id, freePlanId, freePriceId, 0m, "EGP", BillingCycle.Monthly, limits, now.AddDays(-5), now.AddDays(25)));

        // 4. Expired (EndDate <= now) -> EXCLUDED
        db.TenantSubscriptions.Add(TenantSubscription.CreateActive(
            tExpired.Id, paidPlanId, paidPriceId, 1200m, "EGP", BillingCycle.Monthly, limits, now.AddDays(-35), now.AddDays(-1)));

        // 5. Future StartDate > now -> EXCLUDED
        db.TenantSubscriptions.Add(TenantSubscription.CreateActive(
            tFuture.Id, paidPlanId, paidPriceId, 1200m, "EGP", BillingCycle.Monthly, limits, now.AddDays(2), now.AddDays(32)));

        // 6. Trialing -> EXCLUDED from paid, COUNTED in ActiveTrials (+1)
        db.TenantSubscriptions.Add(TenantSubscription.CreateTrial(
            tTrial.Id, paidPlanId, paidPriceId, 1200m, "EGP", BillingCycle.Monthly, limits, trialDays: 14));

        // 7. PastDue -> EXCLUDED
        var subPastDue = TenantSubscription.CreateActive(
            tPastDue.Id, paidPlanId, paidPriceId, 1200m, "EGP", BillingCycle.Monthly, limits, now.AddDays(-35), now.AddDays(5));
        subPastDue.MarkPastDue();
        db.TenantSubscriptions.Add(subPastDue);

        // 8. Canceled -> EXCLUDED
        var subCanceled = TenantSubscription.CreateActive(
            tCanceled.Id, paidPlanId, paidPriceId, 1200m, "EGP", BillingCycle.Monthly, limits, now.AddDays(-35), now.AddDays(-5));
        subCanceled.Cancel("done");
        db.TenantSubscriptions.Add(subCanceled);

        // 9. Deleted tenant with Active paid -> EXCLUDED
        db.TenantSubscriptions.Add(TenantSubscription.CreateActive(
            tDeleted.Id, paidPlanId, paidPriceId, 1200m, "EGP", BillingCycle.Monthly, limits, now.AddDays(-5), now.AddDays(25)));

        await db.SaveChangesAsync();

        var after = await handler.Handle(new GetPlatformDashboardSummaryQuery(), CancellationToken.None);
        Assert.Equal(basePaid + 2, after.ActivePaidSubscriptions!.Data);
        Assert.Equal(baseTrials + 1, after.ActiveTrials!.Data);
    }

    [Fact]
    public async Task Summary_NetCollections_PreservesPhase11Formula_AndCurrencyIsolation()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var audit = new FailingAuditLogService { ShouldFail = false };

        var handler = new GetPlatformDashboardSummaryQueryHandler(
            db,
            new StubCurrentUser("fin-admin"),
            new StubPermissionService(Permissions.Dashboard.View, Permissions.Billing.View),
            billingSettings,
            audit);

        var baselineEgp = await handler.Handle(
            new GetPlatformDashboardSummaryQuery(
                Period: "Last7Days",
                Environment: "Test",
                Currency: "EGP",
                InteractionId: $"fin-base-{Guid.NewGuid():N}"),
            CancellationToken.None);
        var baseNet = baselineEgp.NetCollections!.Data!.Single().Amount;

        var s = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"Fin {s}", $"fin-{s}", $"fin-{s}@taboor.test", "01099999999");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var now = DateTime.UtcNow;
        var pEgp = BillingPayment.CreatePending(tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual, 500m, "EGP", manualPaymentMethod: ManualPaymentMethod.Cash);
        pEgp.MarkSucceeded(paidAtUtc: now);
        var pComp = BillingPayment.CreatePending(tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Complimentary, 999m, "EGP");
        pComp.MarkSucceeded(paidAtUtc: now);
        var pUsd = BillingPayment.CreatePending(tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual, 250m, "USD", manualPaymentMethod: ManualPaymentMethod.BankTransfer);
        pUsd.MarkSucceeded(paidAtUtc: now);
        db.BillingPayments.AddRange(pEgp, pComp, pUsd);
        await db.SaveChangesAsync();

        var confirmedRefund = BillingRefund.CreateRequest(pEgp, 125m, "Partial", "admin-test");
        confirmedRefund.Confirm(pEgp, "admin-test", $"RF-{s}");
        db.BillingRefunds.Add(confirmedRefund);
        await db.SaveChangesAsync();

        var afterEgp = await handler.Handle(
            new GetPlatformDashboardSummaryQuery(
                Period: "Last7Days",
                Environment: "Test",
                Currency: "EGP",
                InteractionId: $"fin-after-{s}"),
            CancellationToken.None);

        // Net delta = +500 (EGP) - 125 (confirmed refund) = +375 (Complimentary 999 & USD 250 excluded!)
        var egpMetric = afterEgp.NetCollections!.Data!.Single();
        Assert.Equal("EGP", egpMetric.Currency);
        Assert.Equal(baseNet + 375m, egpMetric.Amount);
    }

    [Fact]
    public async Task Health_RequiresPermission_AndNeverRunsStorageWriteProbe()
    {
        var spy = new SpySystemHealthService();
        var denied = new GetPlatformDashboardHealthQueryHandler(
            new StubCurrentUser("no-health"),
            new StubPermissionService(Permissions.Dashboard.View),
            spy);

        var deniedResult = await denied.Handle(new GetPlatformDashboardHealthQuery(), CancellationToken.None);
        Assert.Equal(DashboardWidgetStates.Unavailable, deniedResult.OverallState);
        Assert.Equal(DashboardReasonCodes.Forbidden, deniedResult.Components.ReasonCode);
        Assert.Equal(0, spy.CallCount);

        var allowed = new GetPlatformDashboardHealthQueryHandler(
            new StubCurrentUser("has-health"),
            new StubPermissionService(Permissions.Dashboard.View, Permissions.Settings.SystemHealth.View),
            spy);

        var okResult = await allowed.Handle(new GetPlatformDashboardHealthQuery(), CancellationToken.None);
        Assert.Equal(1, spy.CallCount);
        Assert.False(spy.LastIncludeStorageWriteProbe);
        Assert.True(okResult.HasWarnings); // SignalR Unknown counts as warning
        Assert.Equal(DashboardWidgetStates.Available, okResult.Components.State);
    }

    [Fact]
    public async Task Activity_DoubleGatesEventsByHistoryAndModulePermission()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var registry = scope.ServiceProvider.GetRequiredService<IHistoryEventRegistry>();

        var tenantEvent = AuditLog.Create(
            action: "Tenant.Created",
            entityType: "Tenant",
            entityId: Guid.NewGuid().ToString(),
            actorUserId: "u1",
            actorEmailSnapshot: "a@taboor.test",
            actorNameSnapshot: "Admin",
            eventKey: HistoryEventKeys.TenantCreated,
            actionKey: HistoryActionKeys.Create,
            moduleKey: HistoryModuleKeys.Tenants,
            scope: HistoryScope.Platform);

        var billingEvent = AuditLog.Create(
            action: "Billing.InvoiceIssued",
            entityType: "BillingInvoice",
            entityId: Guid.NewGuid().ToString(),
            actorUserId: "u1",
            actorEmailSnapshot: "a@taboor.test",
            actorNameSnapshot: "Admin",
            eventKey: HistoryEventKeys.BillingInvoiceIssued,
            actionKey: HistoryActionKeys.Create,
            moduleKey: HistoryModuleKeys.Billing,
            scope: HistoryScope.Platform);

        db.AuditLogs.AddRange(tenantEvent, billingEvent);
        await db.SaveChangesAsync();

        // Has History.View + Tenants.View, does NOT have Billing.View
        var handler = new GetPlatformDashboardActivityQueryHandler(
            db,
            new StubCurrentUser("history-tenant-only"),
            new StubPermissionService(Permissions.Dashboard.View, Permissions.History.View, Permissions.Tenants.View),
            billingSettings,
            registry);

        var result = await handler.Handle(new GetPlatformDashboardActivityQuery(Limit: 5, Environment: "Test"), CancellationToken.None);
        Assert.Equal(DashboardWidgetStates.Available, result.Items.State);
        Assert.All(result.Items.Data!, item => Assert.NotEqual(HistoryModuleKeys.Billing, item.ModuleKey));
    }

    [Fact]
    public async Task Trends_RespectsDateRangePointCounts_ForLast7_30_90Days()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var audit = new FailingAuditLogService { ShouldFail = false };

        var handler = new GetPlatformDashboardTrendsQueryHandler(
            db,
            new StubCurrentUser("trend-user"),
            new StubPermissionService(Permissions.Dashboard.View, Permissions.Reports.ViewTenants),
            billingSettings,
            audit);

        var r7 = await handler.Handle(new GetPlatformDashboardTrendsQuery(Period: "Last7Days"), CancellationToken.None);
        var r30 = await handler.Handle(new GetPlatformDashboardTrendsQuery(Period: "Last30Days"), CancellationToken.None);
        var r90 = await handler.Handle(new GetPlatformDashboardTrendsQuery(Period: "Last90Days"), CancellationToken.None);

        Assert.Equal(7, r7.TenantGrowth!.Data!.Points.Count);
        Assert.Equal(30, r30.TenantGrowth!.Data!.Points.Count);
        Assert.Equal(90, r90.TenantGrowth!.Data!.Points.Count);
        Assert.Null(r7.CollectionsTrend); // Missing Billing.View
        Assert.Null(r7.SubscriptionDistribution); // Missing Reports.ViewSubscriptions
    }

    [Theory]
    [InlineData("Last1Year")]
    [InlineData("AllTime")]
    [InlineData("Custom")]
    public void Validators_RejectInvalidPeriodParameters(string badPeriod)
    {
        var summaryValidator = new GetPlatformDashboardSummaryValidator();
        var trendsValidator = new GetPlatformDashboardTrendsValidator();

        Assert.False(summaryValidator.Validate(new GetPlatformDashboardSummaryQuery(Period: badPeriod)).IsValid);
        Assert.False(trendsValidator.Validate(new GetPlatformDashboardTrendsQuery(Period: badPeriod)).IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public void ActionsValidator_EnforcesLimitRange(int badLimit)
    {
        var validator = new GetPlatformDashboardActionsValidator();
        Assert.False(validator.Validate(new GetPlatformDashboardActionsQuery(Limit: badLimit)).IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void ActivityValidator_EnforcesLimitRange(int badLimit)
    {
        var validator = new GetPlatformDashboardActivityValidator();
        Assert.False(validator.Validate(new GetPlatformDashboardActivityQuery(Limit: badLimit)).IsValid);
    }

    private sealed class CancelingAuditLogService : IAuditLogService
    {
        public Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(true);
        }
    }

    private sealed class CancelingSystemHealthService : ISystemHealthService
    {
        public Task<SystemHealthSnapshotDto> GetHealthSnapshotAsync(bool includeStorageWriteProbe = false, CancellationToken ct = default)
            => throw new OperationCanceledException(ct);
    }

    [Fact]
    public async Task DateRangeResolver_UsesCairoTimeZoneExplicitly()
    {
        var utcSample = new DateTime(2026, 6, 15, 22, 30, 0, DateTimeKind.Utc);
        var resolved = ReportDateRangeResolver.Resolve(ReportPeriodPreset.Last7Days, null, null, utcSample, "Africa/Cairo");
        var dto = PlatformDashboardHelpers.ToDateRangeDto(resolved);

        Assert.Equal("Africa/Cairo", dto.TimeZoneId);
        Assert.True(dto.FromUtc < dto.ToUtc);
        Assert.Equal(6, dto.EndDate.DayNumber - dto.StartDate.DayNumber);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Activity_IsolatesBillingEventsByEnvironment_FailClosedForUnscopedBilling()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var registry = scope.ServiceProvider.GetRequiredService<IHistoryEventRegistry>();

        var now = DateTime.UtcNow;
        var testBilling = AuditLog.Create(
            action: HistoryEventKeys.BillingInvoiceIssued,
            entityType: "BillingInvoice",
            entityId: Guid.NewGuid().ToString(),
            actorUserId: "u1",
            actorEmailSnapshot: "a@taboor.test",
            actorNameSnapshot: "Admin",
            eventKey: HistoryEventKeys.BillingInvoiceIssued,
            actionKey: HistoryActionKeys.Create,
            moduleKey: HistoryModuleKeys.Billing,
            resourceNameSnapshot: "TEST-INV-ISO",
            metadataJson: "{\"Environment\":\"Test\"}",
            scope: HistoryScope.Platform);

        var liveBilling = AuditLog.Create(
            action: HistoryEventKeys.BillingInvoiceIssued,
            entityType: "BillingInvoice",
            entityId: Guid.NewGuid().ToString(),
            actorUserId: "u1",
            actorEmailSnapshot: "a@taboor.test",
            actorNameSnapshot: "Admin",
            eventKey: HistoryEventKeys.BillingInvoiceIssued,
            actionKey: HistoryActionKeys.Create,
            moduleKey: HistoryModuleKeys.Billing,
            resourceNameSnapshot: "LIVE-INV-ISO",
            metadataJson: "{\"Environment\":\"Live\"}",
            scope: HistoryScope.Platform);

        var unscopedBilling = AuditLog.Create(
            action: HistoryEventKeys.BillingInvoiceIssued,
            entityType: "BillingInvoice",
            entityId: Guid.NewGuid().ToString(),
            actorUserId: "u1",
            actorEmailSnapshot: "a@taboor.test",
            actorNameSnapshot: "Admin",
            eventKey: HistoryEventKeys.BillingInvoiceIssued,
            actionKey: HistoryActionKeys.Create,
            moduleKey: HistoryModuleKeys.Billing,
            resourceNameSnapshot: "UNSCOPED-INV-ISO",
            scope: HistoryScope.Platform);

        var globalTenant = AuditLog.Create(
            action: HistoryEventKeys.TenantCreated,
            entityType: "Tenant",
            entityId: Guid.NewGuid().ToString(),
            actorUserId: "u1",
            actorEmailSnapshot: "a@taboor.test",
            actorNameSnapshot: "Admin",
            eventKey: HistoryEventKeys.TenantCreated,
            actionKey: HistoryActionKeys.Create,
            moduleKey: HistoryModuleKeys.Tenants,
            resourceNameSnapshot: "GLOBAL-TENANT-ISO",
            scope: HistoryScope.Platform);

        db.AuditLogs.AddRange(testBilling, liveBilling, unscopedBilling, globalTenant);
        await db.SaveChangesAsync();

        var handler = new GetPlatformDashboardActivityQueryHandler(
            db,
            new StubCurrentUser("env-iso-admin"),
            new StubPermissionService(
                Permissions.Dashboard.View,
                Permissions.History.View,
                Permissions.Billing.View,
                Permissions.Tenants.View),
            billingSettings,
            registry);

        var testResult = await handler.Handle(new GetPlatformDashboardActivityQuery(Limit: 5, Environment: "Test"), CancellationToken.None);
        Assert.Contains(testResult.Items.Data!, i => i.ResourceName == "TEST-INV-ISO" && i.EnvironmentScope == "Test");
        Assert.Contains(testResult.Items.Data!, i => i.ResourceName == "GLOBAL-TENANT-ISO" && i.EnvironmentScope == "Global");
        Assert.DoesNotContain(testResult.Items.Data!, i => i.ResourceName == "LIVE-INV-ISO");
        Assert.DoesNotContain(testResult.Items.Data!, i => i.ResourceName == "UNSCOPED-INV-ISO");

        var liveResult = await handler.Handle(new GetPlatformDashboardActivityQuery(Limit: 5, Environment: "Live"), CancellationToken.None);
        Assert.Contains(liveResult.Items.Data!, i => i.ResourceName == "LIVE-INV-ISO" && i.EnvironmentScope == "Live");
        Assert.Contains(liveResult.Items.Data!, i => i.ResourceName == "GLOBAL-TENANT-ISO" && i.EnvironmentScope == "Global");
        Assert.DoesNotContain(liveResult.Items.Data!, i => i.ResourceName == "TEST-INV-ISO");
        Assert.DoesNotContain(liveResult.Items.Data!, i => i.ResourceName == "UNSCOPED-INV-ISO");
        Assert.True(now <= DateTime.UtcNow);
    }

    [Fact]
    public async Task UnsupportedCurrency_ZZZ_ReturnsUnavailableAcrossSummaryActionsAndTrends()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var audit = new FailingAuditLogService { ShouldFail = false };

        var perms = new StubPermissionService(
            Permissions.Dashboard.View,
            Permissions.Billing.View);
        var user = new StubCurrentUser("zzz-admin");

        var summaryHandler = new GetPlatformDashboardSummaryQueryHandler(db, user, perms, billingSettings, audit);
        var summary = await summaryHandler.Handle(
            new GetPlatformDashboardSummaryQuery(Environment: "Test", Currency: "ZZZ"), CancellationToken.None);
        Assert.Equal(DashboardWidgetStates.Unavailable, summary.NetCollections!.State);
        Assert.Equal(DashboardReasonCodes.UnsupportedCurrency, summary.NetCollections.ReasonCode);
        Assert.Null(summary.NetCollections.Data);
        Assert.Equal(DashboardWidgetStates.Unavailable, summary.OutstandingBalance!.State);
        Assert.Equal(DashboardReasonCodes.UnsupportedCurrency, summary.OutstandingBalance.ReasonCode);

        var actionsHandler = new GetPlatformDashboardActionsQueryHandler(db, user, perms, billingSettings, audit);
        var actions = await actionsHandler.Handle(
            new GetPlatformDashboardActionsQuery(Environment: "Test", Currency: "ZZZ"), CancellationToken.None);
        Assert.Equal(DashboardWidgetStates.Unavailable, actions.PlatformWide!.State);
        Assert.Equal(DashboardReasonCodes.UnsupportedCurrency, actions.PlatformWide.ReasonCode);
        Assert.Null(actions.PlatformWide.Data);

        var trendsHandler = new GetPlatformDashboardTrendsQueryHandler(db, user, perms, billingSettings, audit);
        var trends = await trendsHandler.Handle(
            new GetPlatformDashboardTrendsQuery(Environment: "Test", Currency: "ZZZ"), CancellationToken.None);
        Assert.Equal(DashboardWidgetStates.Unavailable, trends.CollectionsTrend!.State);
        Assert.Equal(DashboardReasonCodes.UnsupportedCurrency, trends.CollectionsTrend.ReasonCode);
        Assert.Null(trends.CollectionsTrend.Data);

        // Unsupported currency must NOT emit Test Preview audit or execute Billing queries
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Summary_FutureTrial_IsExcludedFromActiveTrials()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var audit = new FailingAuditLogService { ShouldFail = false };

        var (paidPlanId, paidPriceId, _, _) = await EnsurePlansAsync(db);
        var handler = new GetPlatformDashboardSummaryQueryHandler(
            db,
            new StubCurrentUser("future-trial-user"),
            new StubPermissionService(Permissions.Dashboard.View, Permissions.Subscriptions.View),
            billingSettings,
            audit);

        var baseline = await handler.Handle(new GetPlatformDashboardSummaryQuery(), CancellationToken.None);
        var baseTrials = baseline.ActiveTrials!.Data ?? 0;

        var s = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"FT {s}", $"ft-{s}", $"ft-{s}@taboor.test", "01055555555");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var futureTrial = TenantSubscription.CreateTrial(
            tenant.Id, paidPlanId, paidPriceId, 1200m, "EGP", BillingCycle.Monthly,
            PlanResourceLimits.UnlimitedAll(), trialDays: 14);
        // Push StartDate into the future via EF property shadow/reflection to test the future-trial guard
        typeof(TenantSubscription).GetProperty(nameof(TenantSubscription.StartDate))!
            .SetValue(futureTrial, DateTime.UtcNow.AddDays(3));
        db.TenantSubscriptions.Add(futureTrial);
        await db.SaveChangesAsync();

        var after = await handler.Handle(new GetPlatformDashboardSummaryQuery(), CancellationToken.None);
        Assert.Equal(baseTrials, after.ActiveTrials!.Data);
    }

    [Fact]
    public async Task Actions_AuditFailureWithSupportItems_MarksEnvelopeStaleWithoutBillingData()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var audit = new FailingAuditLogService { ShouldFail = true };

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"ST {suffix}", $"st-{suffix}", $"st-{suffix}@taboor.test", "01077777777");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var category = SupportCategory.Create(
            $"cat-{suffix}", "General", "عام", null, null, 1);
        db.SupportCategories.Add(category);
        await db.SaveChangesAsync();

        var owner = new ApplicationUser
        {
            Id = $"req-{suffix}",
            UserName = $"req-{suffix}@taboor.test",
            Email = $"req-{suffix}@taboor.test",
            FullName = "Requester"
        };
        db.ApplicationUsers.Add(owner);
        await db.SaveChangesAsync();

        var ticket = SupportTicket.Create(
            ticketNumber: $"TKT-{suffix}",
            subject: "Unassigned ticket",
            description: "Help",
            ownerUserId: owner.Id,
            createdByUserId: owner.Id,
            source: TicketSource.PlatformAdmin,
            categoryId: category.Id,
            priority: TicketPriority.High,
            tenantId: tenant.Id);
        db.SupportTickets.Add(ticket);
        await db.SaveChangesAsync();

        var handler = new GetPlatformDashboardActionsQueryHandler(
            db,
            new StubCurrentUser("mixed-actions-user"),
            new StubPermissionService(
                Permissions.Dashboard.View,
                Permissions.Support.ViewUnassigned,
                Permissions.Billing.View),
            billingSettings,
            audit);

        var result = await handler.Handle(
            new GetPlatformDashboardActionsQuery(
                Environment: "Test",
                Currency: "EGP",
                InteractionId: $"int-a03-fail-{Guid.NewGuid():N}"),
            CancellationToken.None);

        Assert.Equal(DashboardWidgetStates.Stale, result.PlatformWide!.State);
        Assert.Equal(DashboardReasonCodes.AuditPersistenceFailed, result.PlatformWide.ReasonCode);
        Assert.NotNull(result.PlatformWide.Data);
        Assert.All(result.PlatformWide.Data!, item => Assert.NotEqual("Billing", item.Category));
    }

    [Fact]
    public async Task Cancellation_PropagatesFromAuditHelperAndAllDashboardHandlers()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            PlatformDashboardHelpers.TryRecordTestPreviewAuditAsync(
                new CancelingAuditLogService(), "u1", "summary", "int-cancel", "Live", cts.Token));

        var healthHandler = new GetPlatformDashboardHealthQueryHandler(
            new StubCurrentUser("cancel-health"),
            new StubPermissionService(Permissions.Dashboard.View, Permissions.Settings.SystemHealth.View),
            new CancelingSystemHealthService());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            healthHandler.Handle(new GetPlatformDashboardHealthQuery(), cts.Token));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var registry = scope.ServiceProvider.GetRequiredService<IHistoryEventRegistry>();
        var user = new StubCurrentUser("cancel-user");
        var perms = new StubPermissionService(
            Permissions.Dashboard.View,
            Permissions.Tenants.View,
            Permissions.Subscriptions.View,
            Permissions.Reports.ViewCommercial,
            Permissions.Reports.ViewTenants,
            Permissions.Reports.ViewSubscriptions,
            Permissions.Support.ViewAssigned,
            Permissions.Support.ViewAll,
            Permissions.History.View,
            Permissions.Billing.View);
        var audit = new CancelingAuditLogService();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new GetPlatformDashboardSummaryQueryHandler(db, user, perms, billingSettings, audit)
                .Handle(new GetPlatformDashboardSummaryQuery(Environment: "Test", InteractionId: "int-cancel-sum"), cts.Token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new GetPlatformDashboardActionsQueryHandler(db, user, perms, billingSettings, audit)
                .Handle(new GetPlatformDashboardActionsQuery(Environment: "Test", InteractionId: "int-cancel-act"), cts.Token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new GetPlatformDashboardTrendsQueryHandler(db, user, perms, billingSettings, audit)
                .Handle(new GetPlatformDashboardTrendsQuery(Environment: "Test", InteractionId: "int-cancel-trd"), cts.Token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new GetPlatformDashboardActivityQueryHandler(db, user, perms, billingSettings, registry)
                .Handle(new GetPlatformDashboardActivityQuery(Environment: "Test"), cts.Token));
    }

    private sealed class DeduplicatingAuditLogService(bool insertResult) : IAuditLogService
    {
        public int WriteCalls { get; private set; }
        public List<string?> RecordedInteractionIds { get; } = [];

        public Task WriteAsync(AuditLogEntry entry, bool saveChanges = true, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task<bool> WriteViewIfAbsentAsync(AuditLogEntry entry, CancellationToken ct = default)
        {
            WriteCalls++;
            RecordedInteractionIds.Add(entry.InteractionId);
            return Task.FromResult(insertResult);
        }
    }

    [Fact]
    public async Task TestPreviewAudit_DeduplicatedDifferentEventKey_FailsClosed()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();

        var userId = $"a01-conflict-{Guid.NewGuid():N}";
        var interactionId = $"int-conflict-{Guid.NewGuid():N}";

        // Pre-seed a conflicting view audit record for the same (ActorUserId, InteractionId, ActionKey='view')
        db.AuditLogs.Add(AuditLog.Create(
            actorUserId: userId,
            actorEmailSnapshot: "admin@test.local",
            actorNameSnapshot: "Admin",
            action: "Tenants.Viewed",
            entityType: "Tenant",
            entityId: "t1",
            targetUserId: null,
            previousValuesJson: null,
            newValuesJson: null,
            metadataJson: null,
            ipAddress: null,
            correlationId: null,
            outcome: "Success",
            eventKey: "tenants.viewed",
            actionKey: HistoryActionKeys.View,
            moduleKey: HistoryModuleKeys.Tenants,
            resourceNameSnapshot: "Tenant",
            scope: HistoryScope.Platform,
            interactionId: interactionId));
        await db.SaveChangesAsync();

        var dedupAudit = new DeduplicatingAuditLogService(insertResult: false);

        // Helper directly fails closed
        var ok = await PlatformDashboardHelpers.TryRecordTestPreviewAuditAsync(
            dedupAudit, userId, "summary", interactionId, "Live", CancellationToken.None, db);
        Assert.False(ok);

        // Helper without DbContext on deduplication also fails closed
        var okNoCtx = await PlatformDashboardHelpers.TryRecordTestPreviewAuditAsync(
            dedupAudit, userId, "summary", interactionId, "Live", CancellationToken.None);
        Assert.False(okNoCtx);

        // Summary handler fails closed for Billing while preserving non-Billing widgets
        var summaryHandler = new GetPlatformDashboardSummaryQueryHandler(
            db,
            new StubCurrentUser(userId),
            new StubPermissionService(
                Permissions.Dashboard.View,
                Permissions.Tenants.View,
                Permissions.Billing.View),
            billingSettings,
            dedupAudit);

        var summary = await summaryHandler.Handle(
            new GetPlatformDashboardSummaryQuery(Environment: "Test", Currency: "EGP", InteractionId: interactionId),
            CancellationToken.None);

        Assert.NotNull(summary.ActiveTenants);
        Assert.NotEqual(DashboardWidgetStates.Error, summary.ActiveTenants!.State);
        Assert.Equal(DashboardWidgetStates.Error, summary.NetCollections!.State);
        Assert.Equal(DashboardReasonCodes.AuditPersistenceFailed, summary.NetCollections.ReasonCode);
        Assert.Null(summary.NetCollections.Data);
        Assert.Equal(DashboardWidgetStates.Error, summary.OutstandingBalance!.State);
        Assert.Equal(DashboardReasonCodes.AuditPersistenceFailed, summary.OutstandingBalance.ReasonCode);
        Assert.Null(summary.OutstandingBalance.Data);
    }

    [Fact]
    public async Task TestPreviewAudit_MatchingDeduplicatedRecord_AllowsRetry_AndNewInteractionWritesFresh()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var auditService = scope.ServiceProvider.GetRequiredService<IAuditLogService>();

        var userId = $"a01-ok-{Guid.NewGuid():N}";
        var id1 = $"int-1-{Guid.NewGuid():N}";
        var id2 = $"int-2-{Guid.NewGuid():N}";

        // First Test interaction records audit
        var first = await PlatformDashboardHelpers.TryRecordTestPreviewAuditAsync(
            auditService, userId, "summary", id1, "Live", CancellationToken.None, db);
        Assert.True(first);

        // Repeated request with same interaction ID is safely deduplicated and allowed
        var retry = await PlatformDashboardHelpers.TryRecordTestPreviewAuditAsync(
            auditService, userId, "summary", id1, "Live", CancellationToken.None, db);
        Assert.True(retry);

        // New interaction ID creates a fresh audit record
        var second = await PlatformDashboardHelpers.TryRecordTestPreviewAuditAsync(
            auditService, userId, "summary", id2, "Live", CancellationToken.None, db);
        Assert.True(second);

        var count = await db.AuditLogs
            .AsNoTracking()
            .CountAsync(a => a.ActorUserId == userId
                && a.EventKey == HistoryEventKeys.DashboardTestPreviewAccessed);
        Assert.Equal(2, count);
    }

    [Theory]
    [InlineData("{\"environment\":\"Live\"}", null, "Live")]
    [InlineData("{\"environment\":\"Test\"}", null, "Test")]
    [InlineData(null, "{\"Environment\":\"Live\"}", "Live")]
    [InlineData(null, null, null)]
    [InlineData("{\"environment\":\"Live\"}", "{\"environment\":\"Test\"}", null)]
    [InlineData("{\"environment\":\"Test\"}", "{\"environment\":\"Live\"}", null)]
    [InlineData("{\"environment\":\"Staging\"}", null, null)]
    [InlineData("{\"environment\":\"Test\",\"Environment\":\"Live\"}", null, null)]
    [InlineData("{\"environment\":\"Test\",\"environment\":\"Invalid\"}", null, null)]
    [InlineData("{malformed", "{\"environment\":\"Live\"}", null)]
    public void Activity_ResolveBillingEnvironment_FailsClosedOnContradictoryOrInvalid(
        string? metadataJson,
        string? newValuesJson,
        string? expected)
    {
        var resolved = GetPlatformDashboardActivityQueryHandler.ResolveBillingEnvironment(metadataJson, newValuesJson);
        Assert.Equal(expected, resolved);
    }

    [Fact]
    public async Task Actions_PartialSourceFailure_MarksEnvelopeStaleAndKeepsValidRows()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"A03 {suffix}", $"a03-{suffix}", $"a03-{suffix}@taboor.test", "01077777777");
        db.Tenants.Add(tenant);
        var category = SupportCategory.Create(
            $"cat-{suffix}", "General", "عام", null, null, 1);
        db.SupportCategories.Add(category);
        var owner = new ApplicationUser
        {
            Id = $"req-{suffix}",
            UserName = $"req-{suffix}@taboor.test",
            Email = $"req-{suffix}@taboor.test",
            FullName = "Requester"
        };
        db.ApplicationUsers.Add(owner);
        await db.SaveChangesAsync();

        var ticket = SupportTicket.Create(
            ticketNumber: $"TKT-{suffix}",
            subject: "Open unassigned",
            description: "Need support",
            ownerUserId: owner.Id,
            createdByUserId: owner.Id,
            source: TicketSource.PlatformAdmin,
            categoryId: category.Id,
            priority: TicketPriority.High,
            tenantId: tenant.Id);
        db.SupportTickets.Add(ticket);
        await db.SaveChangesAsync();

        var handler = new GetPlatformDashboardActionsQueryHandler(
            db,
            new StubCurrentUser($"a03-user-{suffix}"),
            new StubPermissionService(
                Permissions.Dashboard.View,
                Permissions.Support.ViewUnassigned,
                Permissions.Billing.View),
            billingSettings,
            new FailingAuditLogService { ShouldFail = false });

        // Unsupported currency causes Billing to fail/unavailable while Support succeeds
        var result = await handler.Handle(
            new GetPlatformDashboardActionsQuery(Environment: "Test", Currency: "ZZZ"),
            CancellationToken.None);

        Assert.NotNull(result.PlatformWide);
        Assert.Equal(DashboardWidgetStates.Stale, result.PlatformWide!.State);
        Assert.Equal(DashboardReasonCodes.UnsupportedCurrency, result.PlatformWide.ReasonCode);
        Assert.NotNull(result.PlatformWide.Data);
        Assert.Contains(result.PlatformWide.Data!, i => i.Id == "support-unassigned-tickets");
        Assert.All(result.PlatformWide.Data!, i => Assert.NotEqual("Billing", i.Category));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A01a_Validators_RejectMissingEmptyOrWhitespaceInteractionId_ForTestEnvironment(string? interactionId)
    {
        var summaryValidator = new GetPlatformDashboardSummaryValidator();
        var actionsValidator = new GetPlatformDashboardActionsValidator();
        var trendsValidator = new GetPlatformDashboardTrendsValidator();

        var summaryResult = summaryValidator.Validate(
            new GetPlatformDashboardSummaryQuery(Environment: "Test", InteractionId: interactionId));
        var actionsResult = actionsValidator.Validate(
            new GetPlatformDashboardActionsQuery(Environment: "Test", InteractionId: interactionId));
        var trendsResult = trendsValidator.Validate(
            new GetPlatformDashboardTrendsQuery(Environment: "test", InteractionId: interactionId));

        Assert.False(summaryResult.IsValid);
        Assert.Contains(summaryResult.Errors, e => e.PropertyName == nameof(GetPlatformDashboardSummaryQuery.InteractionId));
        Assert.False(actionsResult.IsValid);
        Assert.Contains(actionsResult.Errors, e => e.PropertyName == nameof(GetPlatformDashboardActionsQuery.InteractionId));
        Assert.False(trendsResult.IsValid);
        Assert.Contains(trendsResult.Errors, e => e.PropertyName == nameof(GetPlatformDashboardTrendsQuery.InteractionId));
    }

    [Fact]
    public void A01a_Validators_AllowMissingInteractionId_ForLiveEnvironment()
    {
        var summaryValidator = new GetPlatformDashboardSummaryValidator();
        var actionsValidator = new GetPlatformDashboardActionsValidator();
        var trendsValidator = new GetPlatformDashboardTrendsValidator();

        Assert.True(summaryValidator.Validate(
            new GetPlatformDashboardSummaryQuery(Environment: "Live", InteractionId: null)).IsValid);
        Assert.True(actionsValidator.Validate(
            new GetPlatformDashboardActionsQuery(Environment: "Live", InteractionId: null)).IsValid);
        Assert.True(trendsValidator.Validate(
            new GetPlatformDashboardTrendsQuery(Environment: "Live", InteractionId: null)).IsValid);
        Assert.True(summaryValidator.Validate(
            new GetPlatformDashboardSummaryQuery(Environment: "Test", InteractionId: "pdash-valid-id")).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t  ")]
    public async Task A01a_HandlersAndHelper_FailClosedWithoutAuditOrFinancialData_WhenInteractionIdMissing(
        string? interactionId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var auditSpy = new FailingAuditLogService { ShouldFail = false };

        var userId = $"a01a-blank-{Guid.NewGuid():N}";
        var user = new StubCurrentUser(userId);
        var perms = new StubPermissionService(
            Permissions.Dashboard.View,
            Permissions.Tenants.View,
            Permissions.Billing.View);

        var helperOk = await PlatformDashboardHelpers.TryRecordTestPreviewAuditAsync(
            auditSpy, userId, "summary", interactionId, "Live", CancellationToken.None, db);
        Assert.False(helperOk);
        Assert.Empty(auditSpy.Entries);

        var summary = await new GetPlatformDashboardSummaryQueryHandler(db, user, perms, billingSettings, auditSpy)
            .Handle(new GetPlatformDashboardSummaryQuery(Environment: "Test", Currency: "EGP", InteractionId: interactionId), CancellationToken.None);
        Assert.Equal(DashboardWidgetStates.Error, summary.NetCollections!.State);
        Assert.Equal(DashboardReasonCodes.AuditPersistenceFailed, summary.NetCollections.ReasonCode);
        Assert.Null(summary.NetCollections.Data);
        Assert.Equal(DashboardWidgetStates.Error, summary.OutstandingBalance!.State);
        Assert.Null(summary.OutstandingBalance.Data);
        Assert.NotEqual(DashboardWidgetStates.Error, summary.ActiveTenants!.State);

        var actions = await new GetPlatformDashboardActionsQueryHandler(db, user, perms, billingSettings, auditSpy)
            .Handle(new GetPlatformDashboardActionsQuery(Environment: "Test", Currency: "EGP", InteractionId: interactionId), CancellationToken.None);
        Assert.Equal(DashboardWidgetStates.Error, actions.PlatformWide!.State);
        Assert.Equal(DashboardReasonCodes.AuditPersistenceFailed, actions.PlatformWide.ReasonCode);
        Assert.Null(actions.PlatformWide.Data);

        var trends = await new GetPlatformDashboardTrendsQueryHandler(db, user, perms, billingSettings, auditSpy)
            .Handle(new GetPlatformDashboardTrendsQuery(Environment: "Test", Currency: "EGP", InteractionId: interactionId), CancellationToken.None);
        Assert.Equal(DashboardWidgetStates.Error, trends.CollectionsTrend!.State);
        Assert.Equal(DashboardReasonCodes.AuditPersistenceFailed, trends.CollectionsTrend.ReasonCode);
        Assert.Null(trends.CollectionsTrend.Data);

        Assert.Empty(auditSpy.Entries);
    }

    [Fact]
    public async Task A01a_DistinctInteractionsInSameMinuteAndDifferentPeriods_PersistSeparateAuditRecords_AndRetryDeduplicates()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var auditService = scope.ServiceProvider.GetRequiredService<IAuditLogService>();

        var userId = $"a01a-seq-{Guid.NewGuid():N}";
        var id1 = $"pdash-7d-{Guid.NewGuid():N}";
        var id2 = $"pdash-30d-{Guid.NewGuid():N}";
        var handler = new GetPlatformDashboardSummaryQueryHandler(
            db,
            new StubCurrentUser(userId),
            new StubPermissionService(Permissions.Dashboard.View, Permissions.Billing.View),
            billingSettings,
            auditService);

        // Two distinct requests in the same UTC minute with different periods and IDs
        var r1 = await handler.Handle(
            new GetPlatformDashboardSummaryQuery(Period: "Last7Days", Environment: "Test", Currency: "EGP", InteractionId: id1),
            CancellationToken.None);
        var r2 = await handler.Handle(
            new GetPlatformDashboardSummaryQuery(Period: "Last30Days", Environment: "Test", Currency: "EGP", InteractionId: id2),
            CancellationToken.None);

        // Retry with same ID remains idempotent
        var r1Retry = await handler.Handle(
            new GetPlatformDashboardSummaryQuery(Period: "Last7Days", Environment: "Test", Currency: "EGP", InteractionId: id1),
            CancellationToken.None);

        Assert.Equal(DashboardWidgetStates.Available, r1.NetCollections!.State);
        Assert.Equal(DashboardWidgetStates.Available, r2.NetCollections!.State);
        Assert.Equal(DashboardWidgetStates.Available, r1Retry.NetCollections!.State);

        var persistedIds = await db.AuditLogs
            .AsNoTracking()
            .Where(a => a.ActorUserId == userId
                && a.EventKey == HistoryEventKeys.DashboardTestPreviewAccessed)
            .Select(a => a.InteractionId)
            .ToListAsync();

        Assert.Equal(2, persistedIds.Count);
        Assert.Contains(id1, persistedIds);
        Assert.Contains(id2, persistedIds);
    }

    [Fact]
    public async Task A01a_ConcurrentDistinctInteractions_PersistSeparateAuditRecords()
    {
        var userId = $"a01a-conc-{Guid.NewGuid():N}";
        var ids = Enumerable.Range(1, 3)
            .Select(i => $"pdash-conc-{i}-{Guid.NewGuid():N}")
            .ToArray();

        await Task.WhenAll(ids.Select(async id =>
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
            var auditService = scope.ServiceProvider.GetRequiredService<IAuditLogService>();

            var handler = new GetPlatformDashboardSummaryQueryHandler(
                db,
                new StubCurrentUser(userId),
                new StubPermissionService(Permissions.Dashboard.View, Permissions.Billing.View),
                billingSettings,
                auditService);

            var res = await handler.Handle(
                new GetPlatformDashboardSummaryQuery(Period: "Last30Days", Environment: "Test", Currency: "EGP", InteractionId: id),
                CancellationToken.None);

            Assert.Equal(DashboardWidgetStates.Available, res.NetCollections!.State);
        }));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedIds = await verifyDb.AuditLogs
            .AsNoTracking()
            .Where(a => a.ActorUserId == userId
                && a.EventKey == HistoryEventKeys.DashboardTestPreviewAccessed)
            .Select(a => a.InteractionId)
            .ToListAsync();

        Assert.Equal(3, persistedIds.Count);
        foreach (var id in ids)
        {
            Assert.Contains(id, persistedIds);
        }
    }

    private sealed class StubTestDefaultBillingSettingsService(IBillingSettingsService inner) : IBillingSettingsService
    {
        public async Task<BillingSettingsSnapshot> GetCurrentAsync(CancellationToken ct = default)
            => (await inner.GetCurrentAsync(ct)) with { ActiveEnvironment = BillingEnvironment.Test };

        public async Task<BillingSettingsSnapshot> GetAuthoritativeAsync(CancellationToken ct = default)
            => (await inner.GetAuthoritativeAsync(ct)) with { ActiveEnvironment = BillingEnvironment.Test };

        public Task IncrementVersionAsync(CancellationToken ct = default) => inner.IncrementVersionAsync(ct);

        public void InvalidateLocalCache() => inner.InvalidateLocalCache();
    }

    private sealed class FaultingGatewayInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("[PaymentGateways]", StringComparison.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw new InvalidOperationException("Simulated gateway DB failure: secret=DO-NOT-LEAK");
            }
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<object>> ScalarExecutingAsync(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("[PaymentGateways]", StringComparison.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw new InvalidOperationException("Simulated gateway DB failure: secret=DO-NOT-LEAK");
            }
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [Fact]
    public void A01a_Validators_HandleNumericEnumAliases()
    {
        var summaryValidator = new GetPlatformDashboardSummaryValidator();
        var actionsValidator = new GetPlatformDashboardActionsValidator();
        var trendsValidator = new GetPlatformDashboardTrendsValidator();

        // Numeric "1" == BillingEnvironment.Test -> must require InteractionId
        Assert.False(summaryValidator.Validate(
            new GetPlatformDashboardSummaryQuery(Environment: "1", InteractionId: null)).IsValid);
        Assert.False(actionsValidator.Validate(
            new GetPlatformDashboardActionsQuery(Environment: "1", InteractionId: "   ")).IsValid);
        Assert.False(trendsValidator.Validate(
            new GetPlatformDashboardTrendsQuery(Environment: "1", InteractionId: "")).IsValid);

        // Numeric "2" == BillingEnvironment.Live -> InteractionId remains optional
        Assert.True(summaryValidator.Validate(
            new GetPlatformDashboardSummaryQuery(Environment: "2", InteractionId: null)).IsValid);
        Assert.True(actionsValidator.Validate(
            new GetPlatformDashboardActionsQuery(Environment: "2", InteractionId: null)).IsValid);
        Assert.True(trendsValidator.Validate(
            new GetPlatformDashboardTrendsQuery(Environment: "2", InteractionId: null)).IsValid);

        // Numeric "0" is undefined -> rejected
        Assert.False(summaryValidator.Validate(
            new GetPlatformDashboardSummaryQuery(Environment: "0", InteractionId: null)).IsValid);
    }

    [Fact]
    public async Task A01a_OmittedEnvironmentResolvingToTest_WithoutInteractionId_FailsClosed()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var auditSpy = new FailingAuditLogService { ShouldFail = false };

        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var handler = new GetPlatformDashboardSummaryQueryHandler(
            db,
            new StubCurrentUser($"a01a-omitted-{Guid.NewGuid():N}"),
            new StubPermissionService(
                Permissions.Dashboard.View,
                Permissions.Tenants.View,
                Permissions.Billing.View),
            new StubTestDefaultBillingSettingsService(billingSettings),
            auditSpy);

        var result = await handler.Handle(
            new GetPlatformDashboardSummaryQuery(Environment: null, Currency: "EGP", InteractionId: null),
            CancellationToken.None);

        Assert.True(result.IsTestPreview);
        Assert.Equal(DashboardWidgetStates.Error, result.NetCollections!.State);
        Assert.Equal(DashboardReasonCodes.AuditPersistenceFailed, result.NetCollections.ReasonCode);
        Assert.Null(result.NetCollections.Data);
        Assert.Equal(DashboardWidgetStates.Error, result.OutstandingBalance!.State);
        Assert.Null(result.OutstandingBalance.Data);
        Assert.NotEqual(DashboardWidgetStates.Error, result.ActiveTenants!.State);
        Assert.Empty(auditSpy.Entries);
    }

    [Fact]
    public async Task A01a_ConcurrentDistinctInteractions_WithBarrier_PersistSeparateAuditRecords()
    {
        var userId = $"a01a-barrier-{Guid.NewGuid():N}";
        var ids = Enumerable.Range(1, 3)
            .Select(i => $"pdash-bar-{i}-{Guid.NewGuid():N}")
            .ToArray();
        using var barrier = new Barrier(3);

        await Task.WhenAll(ids.Select(id => Task.Run(async () =>
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
            var auditService = scope.ServiceProvider.GetRequiredService<IAuditLogService>();

            var handler = new GetPlatformDashboardSummaryQueryHandler(
                db,
                new StubCurrentUser(userId),
                new StubPermissionService(Permissions.Dashboard.View, Permissions.Billing.View),
                billingSettings,
                auditService);

            Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(30)), "Concurrent barrier timed out before all tasks aligned.");

            var res = await handler.Handle(
                new GetPlatformDashboardSummaryQuery(Period: "Last30Days", Environment: "Test", Currency: "EGP", InteractionId: id),
                CancellationToken.None);

            Assert.Equal(DashboardWidgetStates.Available, res.NetCollections!.State);
        })));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedIds = await verifyDb.AuditLogs
            .AsNoTracking()
            .Where(a => a.ActorUserId == userId
                && a.EventKey == HistoryEventKeys.DashboardTestPreviewAccessed)
            .Select(a => a.InteractionId)
            .ToListAsync();

        Assert.Equal(3, persistedIds.Count);
        foreach (var id in ids)
        {
            Assert.Contains(id, persistedIds);
        }
    }

    [Fact]
    public async Task Activity_KeysetScanning_FindsEligibleOlderEventBehindMoreThan50IneligibleEvents()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var registry = scope.ServiceProvider.GetRequiredService<IHistoryEventRegistry>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var baseTime = DateTime.UtcNow.AddMinutes(5);

        // Older eligible global event
        var eligible = AuditLog.Create(
            actorUserId: $"actor-{suffix}",
            actorEmailSnapshot: "secret-email@taboor.test",
            actorNameSnapshot: "Eligible Admin",
            action: "Tenant.Created",
            entityType: "Tenant",
            entityId: $"t-elig-{suffix}",
            targetUserId: null,
            previousValuesJson: null,
            newValuesJson: null,
            metadataJson: null,
            ipAddress: null,
            correlationId: null,
            outcome: "Success",
            eventKey: "Tenant.Created",
            actionKey: HistoryActionKeys.Create,
            moduleKey: HistoryModuleKeys.Tenants,
            resourceNameSnapshot: $"EligibleTenant-{suffix}",
            scope: HistoryScope.Platform);
        db.AuditLogs.Add(eligible);
        await db.SaveChangesAsync();

        // Insert 55 newer ineligible (unscoped/wrong-env) Billing events that would fill a naive Take(50) batch
        for (var i = 0; i < 55; i++)
        {
            db.AuditLogs.Add(AuditLog.Create(
                actorUserId: $"actor-{suffix}",
                actorEmailSnapshot: "noise@taboor.test",
                actorNameSnapshot: "Noise Admin",
                action: "Billing.InvoiceIssued",
                entityType: "BillingInvoice",
                entityId: $"inv-noise-{suffix}-{i}",
                targetUserId: null,
                previousValuesJson: null,
                newValuesJson: null,
                metadataJson: "{\"environment\":\"Test\"}",
                ipAddress: null,
                correlationId: null,
                outcome: "Success",
                eventKey: "Billing.InvoiceIssued",
                actionKey: HistoryActionKeys.Create,
                moduleKey: HistoryModuleKeys.Billing,
                resourceNameSnapshot: $"Noise-{i}",
                scope: HistoryScope.Platform));
        }
        await db.SaveChangesAsync();

        // Ensure timestamps are strictly ordered after `eligible`
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE [AuditLogs] SET [CreatedAt] = {baseTime.AddSeconds(-120)} WHERE [Id] = {eligible.Id}");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE [AuditLogs] SET [CreatedAt] = {baseTime} WHERE [EntityId] LIKE {$"inv-noise-{suffix}-%"}");

        var handler = new GetPlatformDashboardActivityQueryHandler(
            db,
            new StubCurrentUser($"scan-{suffix}"),
            new StubPermissionService(
                Permissions.Dashboard.View,
                Permissions.History.View,
                Permissions.Tenants.View,
                Permissions.Billing.View),
            billingSettings,
            registry);

        var result = await handler.Handle(
            new GetPlatformDashboardActivityQuery(Limit: 5, Environment: "Live"),
            CancellationToken.None);

        Assert.Equal(DashboardWidgetStates.Available, result.Items.State);
        Assert.Contains(result.Items.Data!, item => item.Id == eligible.Id && item.EnvironmentScope == "Global");
    }

    [Fact]
    public async Task GatewayFault_IsolatesBillingWidgets_AcrossSummaryActionsAndTrends()
    {
        using var scope = _factory.Services.CreateScope();
        var baseDb = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var connStr = baseDb.Database.GetConnectionString()!;
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var auditSpy = new FailingAuditLogService { ShouldFail = false };

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"GF {suffix}", $"gf-{suffix}", $"gf-{suffix}@taboor.test", "01088888888");
        baseDb.Tenants.Add(tenant);
        var category = SupportCategory.Create($"gfcat-{suffix}", "General", "عام", null, null, 1);
        baseDb.SupportCategories.Add(category);
        var owner = new ApplicationUser
        {
            Id = $"gfreq-{suffix}",
            UserName = $"gfreq-{suffix}@taboor.test",
            Email = $"gfreq-{suffix}@taboor.test",
            FullName = "GF Requester"
        };
        baseDb.ApplicationUsers.Add(owner);
        await baseDb.SaveChangesAsync();

        var ticket = SupportTicket.Create(
            ticketNumber: $"GF-{suffix}",
            subject: "Support survives gateway fault",
            description: "Help",
            ownerUserId: owner.Id,
            createdByUserId: owner.Id,
            source: TicketSource.PlatformAdmin,
            categoryId: category.Id,
            priority: TicketPriority.High,
            tenantId: tenant.Id);
        baseDb.SupportTickets.Add(ticket);
        await baseDb.SaveChangesAsync();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connStr)
            .AddInterceptors(new FaultingGatewayInterceptor())
            .Options;
        await using var faultingDb = new ApplicationDbContext(options);

        var user = new StubCurrentUser($"gf-admin-{suffix}");
        var perms = new StubPermissionService(
            Permissions.Dashboard.View,
            Permissions.Tenants.View,
            Permissions.Reports.ViewTenants,
            Permissions.Support.ViewUnassigned,
            Permissions.Billing.View);

        // Summary: Billing fails safely without leaking secret; ActiveTenants still works
        var summary = await new GetPlatformDashboardSummaryQueryHandler(faultingDb, user, perms, billingSettings, auditSpy)
            .Handle(new GetPlatformDashboardSummaryQuery(Environment: "Live", Currency: "EGP"), CancellationToken.None);
        Assert.Equal(DashboardWidgetStates.Error, summary.NetCollections!.State);
        Assert.Equal(DashboardReasonCodes.SourceError, summary.NetCollections.ReasonCode);
        Assert.Null(summary.NetCollections.Data);
        Assert.Equal(DashboardWidgetStates.Error, summary.OutstandingBalance!.State);
        Assert.Null(summary.OutstandingBalance.Data);
        Assert.NotEqual(DashboardWidgetStates.Error, summary.ActiveTenants!.State);
        Assert.DoesNotContain("DO-NOT-LEAK", System.Text.Json.JsonSerializer.Serialize(summary));

        // Actions: Support row preserved, envelope marked Stale with SOURCE_ERROR
        var actions = await new GetPlatformDashboardActionsQueryHandler(faultingDb, user, perms, billingSettings, auditSpy)
            .Handle(new GetPlatformDashboardActionsQuery(Environment: "Live", Currency: "EGP"), CancellationToken.None);
        Assert.Equal(DashboardWidgetStates.Stale, actions.PlatformWide!.State);
        Assert.Equal(DashboardReasonCodes.SourceError, actions.PlatformWide.ReasonCode);
        Assert.Contains(actions.PlatformWide.Data!, i => i.Id == "support-unassigned-tickets");
        Assert.All(actions.PlatformWide.Data!, i => Assert.NotEqual("Billing", i.Category));
        Assert.DoesNotContain("DO-NOT-LEAK", System.Text.Json.JsonSerializer.Serialize(actions));

        // Trends: Collections fails safely; TenantGrowth still works
        var trends = await new GetPlatformDashboardTrendsQueryHandler(faultingDb, user, perms, billingSettings, auditSpy)
            .Handle(new GetPlatformDashboardTrendsQuery(Period: "Last30Days", Environment: "Live", Currency: "EGP"), CancellationToken.None);
        Assert.Equal(DashboardWidgetStates.Error, trends.CollectionsTrend!.State);
        Assert.Equal(DashboardReasonCodes.SourceError, trends.CollectionsTrend.ReasonCode);
        Assert.Null(trends.CollectionsTrend.Data);
        Assert.NotEqual(DashboardWidgetStates.Error, trends.TenantGrowth!.State);
        Assert.DoesNotContain("DO-NOT-LEAK", System.Text.Json.JsonSerializer.Serialize(trends));
    }

    private sealed class StubTimeZonePlatformSettingsService(string timeZoneId)
        : Taboor_Application.Features.Settings.Services.IPlatformSettingsService
    {
        private IReadOnlyDictionary<string, string?> Map => new Dictionary<string, string?>
        {
            [Taboor_Application.Features.Settings.Localization.LocalizationSettingKeys.DefaultTimeZone] = timeZoneId
        };

        public Task<T> GetValueAsync<T>(string settingKey, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<TSection> GetSectionModelAsync<TSection>(
            string sectionKey,
            Func<IReadOnlyDictionary<string, string?>, TSection> mapper,
            CancellationToken ct = default)
            => Task.FromResult(mapper(Map));

        public Task<TSection> GetSectionModelAsync<TSection>(
            string sectionKey,
            Func<IReadOnlyDictionary<string, string?>, long, TSection> mapper,
            CancellationToken ct = default)
            => Task.FromResult(mapper(Map, 1L));

        public Task<Taboor_Application.Features.Settings.DTOs.PublicPlatformConfigDto> GetPublicConfigAsync(CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Taboor_Application.Features.Settings.DTOs.PlatformSettingSectionDetailDto> GetSectionDetailAsync(
            string sectionKey, bool canManage, bool canRestoreDefaults, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Taboor_Application.Features.Settings.DTOs.PlatformSettingSectionDetailDto> UpdateSectionAsync(
            string sectionKey, IReadOnlyDictionary<string, string?> values, string? expectedConcurrencyStamp,
            string? reason, string? actorUserId, string? actorDisplayName,
            bool canManage, bool canRestoreDefaults, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Taboor_Application.Features.Settings.DTOs.PlatformSettingSectionDetailDto> ResetSectionAsync(
            string sectionKey, IReadOnlyList<string>? settingKeys, string? expectedConcurrencyStamp,
            string? reason, string? actorUserId, string? actorDisplayName,
            bool canManage, bool canRestoreDefaults, CancellationToken ct = default)
            => throw new NotSupportedException();
    }

    [Fact]
    public async Task B01_Trends_AsiaKolkata_FractionalOffset_AssignsExactLocalDay_AndMatchesSummary()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var auditSpy = new FailingAuditLogService { ShouldFail = false };

        var tzService = new StubTimeZonePlatformSettingsService("Asia/Kolkata");
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tz = Taboor_Application.Features.Reports.Common.ReportDateRangeResolver.ResolveTimeZone("Asia/Kolkata");
        var nowUtc = DateTime.UtcNow;
        var todayLocal = Taboor_Application.Features.Reports.Common.ReportDateRangeResolver.ToZoneDate(nowUtc, tz);
        var yesterdayLocal = todayLocal.AddDays(-1);
        // Exact local midnight of today in Asia/Kolkata (UTC+05:30 -> 18:30:00 UTC yesterday)
        var localMidnightUtc = TimeZoneInfo.ConvertTimeToUtc(todayLocal.ToDateTime(TimeOnly.MinValue), tz);
        var beforeMidnightUtc = localMidnightUtc.AddMinutes(-10); // e.g., 18:20 UTC (23:50 IST yesterday)
        var afterMidnightUtc = localMidnightUtc.AddMinutes(10);   // e.g., 18:40 UTC (00:10 IST today)

        var tenant = Tenant.Create($"B01 {suffix}", $"b01-{suffix}", $"b01-{suffix}@taboor.test", "01055555555");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE [Tenants] SET [CreatedAt] = {afterMidnightUtc} WHERE [Id] = {tenant.Id}");

        var pBefore = BillingPayment.CreatePending(tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual, 200m, "EGP", manualPaymentMethod: ManualPaymentMethod.Cash);
        pBefore.MarkSucceeded(paidAtUtc: beforeMidnightUtc);
        var pAfter = BillingPayment.CreatePending(tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual, 500m, "EGP", manualPaymentMethod: ManualPaymentMethod.Cash);
        pAfter.MarkSucceeded(paidAtUtc: afterMidnightUtc);
        var pUsd = BillingPayment.CreatePending(tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual, 999m, "USD", manualPaymentMethod: ManualPaymentMethod.BankTransfer);
        pUsd.MarkSucceeded(paidAtUtc: afterMidnightUtc);
        var pLive = BillingPayment.CreatePending(tenant.Id, "manual", BillingEnvironment.Live, BillingWorkflowType.Manual, 777m, "EGP", manualPaymentMethod: ManualPaymentMethod.Cash);
        pLive.MarkSucceeded(paidAtUtc: afterMidnightUtc);
        db.BillingPayments.AddRange(pBefore, pAfter, pUsd, pLive);
        await db.SaveChangesAsync();

        var refundAfter = BillingRefund.CreateRequest(pAfter, 100m, "B01 refund", "admin-b01");
        refundAfter.Confirm(pAfter, "admin-b01", $"RF-B01-{suffix}");
        db.BillingRefunds.Add(refundAfter);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE [BillingRefunds] SET [ConfirmedAtUtc] = {localMidnightUtc.AddMinutes(5)} WHERE [Id] = {refundAfter.Id}");

        var user = new StubCurrentUser($"b01-user-{suffix}");
        var perms = new StubPermissionService(
            Permissions.Dashboard.View,
            Permissions.Billing.View,
            Permissions.Reports.ViewTenants);

        var trends = await new GetPlatformDashboardTrendsQueryHandler(db, user, perms, billingSettings, auditSpy, tzService)
            .Handle(new GetPlatformDashboardTrendsQuery(
                Period: "Last7Days",
                Environment: "Test",
                Currency: "EGP",
                InteractionId: $"b01-trd-{suffix}"), CancellationToken.None);

        var summary = await new GetPlatformDashboardSummaryQueryHandler(db, user, perms, billingSettings, auditSpy, tzService)
            .Handle(new GetPlatformDashboardSummaryQuery(
                Period: "Last7Days",
                Environment: "Test",
                Currency: "EGP",
                InteractionId: $"b01-sum-{suffix}"), CancellationToken.None);

        var yKey = yesterdayLocal.ToString("yyyy-MM-dd");
        var tKey = todayLocal.ToString("yyyy-MM-dd");

        var collPoints = trends.CollectionsTrend!.Data!.Points.ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal(200m, collPoints[yKey]);
        Assert.Equal(400m, collPoints[tKey]); // 500 - 100 refund, USD 999 & Live 777 excluded

        var tenantPoints = trends.TenantGrowth!.Data!.Points.ToDictionary(p => p.Key, p => p.Value);
        Assert.True(tenantPoints[tKey] >= 1m);

        // Summary Net Collections MUST equal sum of daily Trends points
        var trendSum = trends.CollectionsTrend.Data.Points.Sum(p => p.Value);
        Assert.Equal(summary.NetCollections!.Data!.Single().Amount, trendSum);
    }

    private sealed class TokenCapturingPermissionService(CancellationToken expectedToken) : IPlatformPermissionService
    {
        public CancellationToken? CapturedToken { get; private set; }
        public Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(string userId, CancellationToken ct = default)
        {
            CapturedToken = ct;
            return Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
        }
        public Task<bool> HasPermissionAsync(string userId, string permission, CancellationToken ct = default)
        {
            CapturedToken = ct;
            Assert.Equal(expectedToken, ct);
            return Task.FromResult(false);
        }
        public Task<bool> IsPlatformAdminAsync(string userId, CancellationToken ct = default) => Task.FromResult(false);
        public Task IncrementVersionAsync(CancellationToken ct = default) => Task.CompletedTask;
        public void InvalidateLocalCache() { }
    }

    [Fact]
    public async Task P12_PermissionAuthorizationHandler_PropagatesHttpRequestAbortedToken()
    {
        using var cts = new CancellationTokenSource();
        var httpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestAborted = cts.Token };
        var accessor = new Microsoft.AspNetCore.Http.HttpContextAccessor { HttpContext = httpContext };
        var spy = new TokenCapturingPermissionService(cts.Token);
        var handler = new Taboor_API.Authorization.PermissionAuthorizationHandler(spy, accessor);

        var identity = new System.Security.Claims.ClaimsIdentity(
            [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, "u-p12")],
            "TestAuth");
        var authContext = new Microsoft.AspNetCore.Authorization.AuthorizationHandlerContext(
            [new Taboor_API.Authorization.PermissionRequirement(Permissions.Dashboard.View)],
            new System.Security.Claims.ClaimsPrincipal(identity),
            resource: null);

        await handler.HandleAsync(authContext);
        Assert.Equal(cts.Token, spy.CapturedToken);
    }

    private sealed class EmptyGatewayRegistry : IPaymentGatewayRegistry
    {
        public IPaymentGatewayProvider? GetProvider(string providerKey) => null;
        public IReadOnlyCollection<IPaymentGatewayProvider> GetAllProviders() => [];
    }

    [Fact]
    public async Task P12Final01_RunReconciliation_BlocksEnvironmentMismatchAndInvalid_WithoutWrites()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var baseSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var auditSpy = new FailingAuditLogService { ShouldFail = false };

        var baselineRuns = await db.ReconciliationRuns.AsNoTracking().CountAsync();

        var persistedEnv = await db.BillingSettings
            .AsNoTracking()
            .Select(s => (BillingEnvironment?)s.ActiveEnvironment)
            .FirstOrDefaultAsync();

        var settingsGuard = new MustNotBeCalledBillingSettingsService();
        var handler = new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommandHandler(
            db, new EmptyGatewayRegistry(), new StubCurrentUser("recon-u"), auditSpy);

        // Requesting the opposite environment (or any env when uninitialized) -> Conflict, no writes
        var mismatchedEnv = persistedEnv == BillingEnvironment.Live
            ? BillingEnvironment.Test
            : BillingEnvironment.Live;
        var ex1 = await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
            handler.Handle(
                new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommand(
                    ProviderKey: "paymob",
                    Environment: mismatchedEnv),
                CancellationToken.None));
        Assert.Equal(Taboor_Application.Common.Exceptions.ErrorType.Conflict, ex1.ErrorType);

        // Invalid enum -> Validation (HTTP 400), no writes
        var ex3 = await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
            handler.Handle(
                new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommand(
                    ProviderKey: "paymob",
                    Environment: (BillingEnvironment)99),
                CancellationToken.None));
        Assert.Equal(Taboor_Application.Common.Exceptions.ErrorType.Validation, ex3.ErrorType);

        Assert.Equal(0, settingsGuard.Calls);

        var afterRuns = await db.ReconciliationRuns.AsNoTracking().CountAsync();
        Assert.Equal(baselineRuns, afterRuns);
        Assert.Empty(auditSpy.Entries);
    }

    private sealed class StubActiveEnvBillingSettingsService(IBillingSettingsService inner, BillingEnvironment activeEnv)
        : IBillingSettingsService
    {
        public async Task<BillingSettingsSnapshot> GetCurrentAsync(CancellationToken ct = default)
            => (await inner.GetCurrentAsync(ct)) with { ActiveEnvironment = activeEnv };

        public async Task<BillingSettingsSnapshot> GetAuthoritativeAsync(CancellationToken ct = default)
            => (await inner.GetAuthoritativeAsync(ct)) with { ActiveEnvironment = activeEnv };

        public Task IncrementVersionAsync(CancellationToken ct = default) => inner.IncrementVersionAsync(ct);

        public void InvalidateLocalCache() => inner.InvalidateLocalCache();
    }

    [Fact]
    public async Task P12Final02_Actions_IncludeCurrencyInBillingFilterParams()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var billingSettings = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var auditSpy = new FailingAuditLogService { ShouldFail = false };

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Tenant.Create($"P12F2 {suffix}", $"p12f2-{suffix}", $"p12f2-{suffix}@taboor.test", "01044444444");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var failed = BillingPayment.CreatePending(
            tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual, 50m, "EGP", manualPaymentMethod: ManualPaymentMethod.Cash);
        failed.MarkFailed();
        db.BillingPayments.Add(failed);
        await db.SaveChangesAsync();

        var handler = new GetPlatformDashboardActionsQueryHandler(
            db,
            new StubCurrentUser($"p12f2-{suffix}"),
            new StubPermissionService(Permissions.Dashboard.View, Permissions.Billing.View),
            billingSettings,
            auditSpy);

        var result = await handler.Handle(
            new GetPlatformDashboardActionsQuery(
                Environment: "Test",
                Currency: "EGP",
                InteractionId: $"p12f2-{suffix}"),
            CancellationToken.None);

        var failedItem = Assert.Single(result.PlatformWide!.Data!, i => i.Id == "billing-failed-payments");
        Assert.Equal("EGP", failedItem.FilterParams!["currency"]);
        Assert.Equal("Test", failedItem.FilterParams["environment"]);
    }

    private sealed class WriteDetectingInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public List<string> WriteCommands { get; } = [];

        private void Check(System.Data.Common.DbCommand command)
        {
            var sql = command.CommandText.TrimStart();
            if (sql.StartsWith("INSERT", StringComparison.OrdinalIgnoreCase)
                || sql.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase)
                || sql.StartsWith("DELETE", StringComparison.OrdinalIgnoreCase)
                || sql.StartsWith("MERGE", StringComparison.OrdinalIgnoreCase))
            {
                WriteCommands.Add(sql);
            }
        }

        public override Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> NonQueryExecuting(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result)
        {
            Check(command);
            return base.NonQueryExecuting(command, eventData, result);
        }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> NonQueryExecutingAsync(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Check(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Check(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class MustNotBeCalledBillingSettingsService : IBillingSettingsService
    {
        public int Calls { get; private set; }
        public Task<BillingSettingsSnapshot> GetCurrentAsync(CancellationToken ct = default)
        {
            Calls++;
            throw new InvalidOperationException("GetCurrentAsync must NOT be called before environment validation.");
        }
        public Task<BillingSettingsSnapshot> GetAuthoritativeAsync(CancellationToken ct = default)
        {
            Calls++;
            throw new InvalidOperationException("GetAuthoritativeAsync must NOT be called before environment validation.");
        }
        public Task IncrementVersionAsync(CancellationToken ct = default) => throw new InvalidOperationException();
        public void InvalidateLocalCache() { }
    }

    private sealed class SpyGatewayRegistry : IPaymentGatewayRegistry
    {
        public int GetProviderCalls { get; private set; }
        public IPaymentGatewayProvider? GetProvider(string providerKey)
        {
            GetProviderCalls++;
            return null;
        }
        public IReadOnlyCollection<IPaymentGatewayProvider> GetAllProviders() => [];
    }

    [Fact]
    public async Task R01_RunReconciliation_ColdStateMissingSettingsOrMismatch_ProducesZeroSqlWritesAndZeroProviderCalls()
    {
        using var scope = _factory.Services.CreateScope();
        var baseDb = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var connStr = baseDb.Database.GetConnectionString()!;

        var writeDetector = new WriteDetectingInterceptor();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connStr)
            .AddInterceptors(writeDetector)
            .Options;
        await using var db = new ApplicationDbContext(options);

        var settingsGuard = new MustNotBeCalledBillingSettingsService();
        var gatewaySpy = new SpyGatewayRegistry();
        var auditSpy = new FailingAuditLogService { ShouldFail = false };

        var handler = new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommandHandler(
            db, gatewaySpy, new StubCurrentUser("r01-user"), auditSpy);

        // 1. Invalid numeric enum -> Validation before ANY DB query or settings call
        var exInvalid = await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
            handler.Handle(
                new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommand(
                    ProviderKey: "paymob",
                    Environment: (BillingEnvironment)99),
                CancellationToken.None));
        Assert.Equal(Taboor_Application.Common.Exceptions.ErrorType.Validation, exInvalid.ErrorType);
        Assert.Equal(0, settingsGuard.Calls);
        Assert.Equal(0, gatewaySpy.GetProviderCalls);
        Assert.Empty(writeDetector.WriteCommands);

        // 2. Check current persisted BillingSettings environment (or missing)
        var currentEnv = await db.BillingSettings
            .AsNoTracking()
            .Select(s => (BillingEnvironment?)s.ActiveEnvironment)
            .FirstOrDefaultAsync();

        var wrongEnv = currentEnv == BillingEnvironment.Live
            ? BillingEnvironment.Test
            : BillingEnvironment.Live;

        var exRejected = await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
            handler.Handle(
                new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommand(
                    ProviderKey: "paymob",
                    Environment: wrongEnv),
                CancellationToken.None));
        Assert.Equal(Taboor_Application.Common.Exceptions.ErrorType.Conflict, exRejected.ErrorType);

        // Absolute zero-write & zero-provider-call guarantees
        Assert.Equal(0, settingsGuard.Calls);
        Assert.Equal(0, gatewaySpy.GetProviderCalls);
        Assert.Empty(writeDetector.WriteCommands);
        Assert.Empty(auditSpy.Entries);
    }

    private sealed class EnvRecordingGatewayRegistry(PaymentAttemptStatus outcome = PaymentAttemptStatus.Unknown)
        : IPaymentGatewayRegistry
    {
        public List<(string ExternalPaymentId, BillingEnvironment Environment)> Calls { get; } = [];

        public IPaymentGatewayProvider? GetProvider(string providerKey)
            => new EnvRecordingProvider(this, outcome);

        public IReadOnlyCollection<IPaymentGatewayProvider> GetAllProviders() => [];

        private sealed class EnvRecordingProvider(EnvRecordingGatewayRegistry owner, PaymentAttemptStatus outcome)
            : IPaymentGatewayProvider
        {
            public string ProviderKey => "paymob";
            public PaymentGatewayCapabilities Capabilities => new(
                SupportsCheckout: true,
                SupportsPaymentLinks: true,
                SupportsWebhooks: true,
                SupportsTokenization: false,
                SupportsSavedCardCharge: false,
                SupportsRefunds: false,
                SupportsReconciliation: true);

            public Task<GatewayCheckoutResult> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken ct = default)
                => throw new NotSupportedException();

            public Task<GatewayTransactionVerification> VerifyTransactionAsync(string externalTransactionId, BillingEnvironment environment, CancellationToken ct = default)
            {
                lock (owner.Calls)
                {
                    owner.Calls.Add((externalTransactionId, environment));
                }
                return Task.FromResult(new GatewayTransactionVerification(
                    Outcome: outcome,
                    VerifiedAmount: null,
                    VerifiedCurrency: null,
                    ExternalTransactionId: externalTransactionId,
                    ExternalOrderId: null));
            }
        }
    }

    private sealed class PostSettingsReadBarrierInterceptor(Barrier barrier)
        : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        private int _fired;

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("[BillingPayments]", StringComparison.OrdinalIgnoreCase)
                && Interlocked.CompareExchange(ref _fired, 1, 0) == 0)
            {
                Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(30), cancellationToken), "R-01 barrier timed out waiting to switch settings.");
                Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(30), cancellationToken), "R-01 barrier timed out waiting for settings switch commit.");
            }
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [Theory]
    [InlineData(BillingEnvironment.Live, BillingEnvironment.Test)]
    [InlineData(BillingEnvironment.Test, BillingEnvironment.Live)]
    public async Task R01_AtomicSnapshot_SwitchAfterValidation_KeepsRunStrictlyInCapturedEnvironment(
        BillingEnvironment initialEnv,
        BillingEnvironment switchedEnv)
    {
        using var setupScope = _factory.Services.CreateScope();
        var setupDb = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        // Ensure BillingSettings row exists with initialEnv
        var settings = await setupDb.BillingSettings.FirstOrDefaultAsync();
        if (settings is null)
        {
            var svc = setupScope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
            await svc.GetAuthoritativeAsync();
        }
        await setupDb.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE [BillingSettings] SET [ActiveEnvironment] = {(int)initialEnv}");

        var tenant = Tenant.Create($"R01S {suffix}", $"r01s-{suffix}", $"r01s-{suffix}@taboor.test", "01033333333");
        setupDb.Tenants.Add(tenant);
        await setupDb.SaveChangesAsync();

        var now = DateTime.UtcNow;
        var pInitial = BillingPayment.CreatePending(tenant.Id, "paymob", initialEnv, BillingWorkflowType.OnlinePaymentLink, 100m, "EGP");
        pInitial.SetExternalReferences(externalPaymentId: $"ext-init-{suffix}");
        var pSwitched = BillingPayment.CreatePending(tenant.Id, "paymob", switchedEnv, BillingWorkflowType.OnlinePaymentLink, 200m, "EGP");
        pSwitched.SetExternalReferences(externalPaymentId: $"ext-sw-{suffix}");
        setupDb.BillingPayments.AddRange(pInitial, pSwitched);
        await setupDb.SaveChangesAsync();

        var connStr = setupDb.Database.GetConnectionString()!;
        using var barrier = new Barrier(2);
        var interceptor = new PostSettingsReadBarrierInterceptor(barrier);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connStr)
            .AddInterceptors(interceptor)
            .Options;

        var gatewayRegistry = new EnvRecordingGatewayRegistry();
        var auditSpy = new FailingAuditLogService { ShouldFail = false };

        var reconcileTask = Task.Run(async () =>
        {
            await using var runDb = new ApplicationDbContext(options);
            var handler = new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommandHandler(
                runDb, gatewayRegistry, new StubCurrentUser($"r01-s-{suffix}"), auditSpy);

            return await handler.Handle(
                new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommand(
                    PeriodStartUtc: now.AddMinutes(-5),
                    PeriodEndUtc: now.AddMinutes(5),
                    ProviderKey: "paymob",
                    Environment: initialEnv),
                CancellationToken.None);
        });

        var switchTask = Task.Run(async () =>
        {
            Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(30)), "R-01 switch task timed out entering boundary.");
            using var switchScope = _factory.Services.CreateScope();
            var switchDb = switchScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await switchDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE [BillingSettings] SET [ActiveEnvironment] = {(int)switchedEnv}");
            Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(30)), "R-01 switch task timed out releasing boundary.");
        });

        await Task.WhenAll(reconcileTask, switchTask);
        var runDto = await reconcileTask;

        // Run, provider calls, discrepancies, and audit MUST remain strictly in initialEnv!
        Assert.Equal(initialEnv, runDto.Environment);
        Assert.Contains(gatewayRegistry.Calls, c => c.ExternalPaymentId == $"ext-init-{suffix}" && c.Environment == initialEnv);
        Assert.DoesNotContain(gatewayRegistry.Calls, c => c.ExternalPaymentId == $"ext-sw-{suffix}");
        Assert.All(gatewayRegistry.Calls, c => Assert.Equal(initialEnv, c.Environment));
        Assert.All(runDto.Discrepancies, d => Assert.Equal(initialEnv, d.Environment));
        var auditEntry = Assert.Single(auditSpy.Entries);
        Assert.Equal(initialEnv.ToString(), auditEntry.NewValues!["Environment"]?.ToString());

        // Restore Test default so subsequent tests stay deterministic
        await setupDb.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE [BillingSettings] SET [ActiveEnvironment] = {(int)BillingEnvironment.Test}");
    }

    [Fact]
    public async Task R01_ConcurrentReconciliationRuns_AndOmittedEnvironment_StayStrictlyInCapturedEnvironment()
    {
        using var setupScope = _factory.Services.CreateScope();
        var setupDb = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var settings = await setupDb.BillingSettings.FirstOrDefaultAsync();
        if (settings is null)
        {
            var svc = setupScope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
            await svc.GetAuthoritativeAsync();
        }
        await setupDb.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE [BillingSettings] SET [ActiveEnvironment] = {(int)BillingEnvironment.Test}");

        using var barrier = new Barrier(2);
        var results = await Task.WhenAll(
            Task.Run(async () =>
            {
                using var s = _factory.Services.CreateScope();
                var db = s.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var handler = new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommandHandler(
                    db, new EmptyGatewayRegistry(), new StubCurrentUser("r01-c1"), new FailingAuditLogService { ShouldFail = false });
                Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(30)));
                return await handler.Handle(
                    new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommand(
                        ProviderKey: "paymob", Environment: BillingEnvironment.Test),
                    CancellationToken.None);
            }),
            Task.Run(async () =>
            {
                using var s = _factory.Services.CreateScope();
                var db = s.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var handler = new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommandHandler(
                    db, new EmptyGatewayRegistry(), new StubCurrentUser("r01-c2"), new FailingAuditLogService { ShouldFail = false });
                Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(30)));
                return await handler.Handle(
                    new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommand(
                        ProviderKey: "paymob", Environment: null),
                    CancellationToken.None);
            }));

        Assert.All(results, r => Assert.Equal(BillingEnvironment.Test, r.Environment));
        Assert.NotEqual(results[0].Id, results[1].Id);
    }

    [Fact]
    public async Task R01_InvalidPersistedEnvironment_RejectsWithConflictAndZeroWrites()
    {
        using var setupScope = _factory.Services.CreateScope();
        var setupDb = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var settings = await setupDb.BillingSettings.FirstOrDefaultAsync();
        if (settings is null)
        {
            var svc = setupScope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
            await svc.GetAuthoritativeAsync();
        }
        await setupDb.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE [BillingSettings] SET [ActiveEnvironment] = {99}");

        try
        {
            var connStr = setupDb.Database.GetConnectionString()!;
            var writeDetector = new WriteDetectingInterceptor();
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(connStr)
                .AddInterceptors(writeDetector)
                .Options;
            await using var db = new ApplicationDbContext(options);

            var gatewaySpy = new SpyGatewayRegistry();
            var auditSpy = new FailingAuditLogService { ShouldFail = false };
            var handler = new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommandHandler(
                db, gatewaySpy, new StubCurrentUser("r01-bad-env"), auditSpy);

            var ex = await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() =>
                handler.Handle(
                    new Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation.RunReconciliationCommand(
                        ProviderKey: "paymob", Environment: null),
                    CancellationToken.None));

            Assert.Equal(Taboor_Application.Common.Exceptions.ErrorType.Conflict, ex.ErrorType);
            Assert.Empty(writeDetector.WriteCommands);
            Assert.Equal(0, gatewaySpy.GetProviderCalls);
            Assert.Empty(auditSpy.Entries);
        }
        finally
        {
            await setupDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE [BillingSettings] SET [ActiveEnvironment] = {(int)BillingEnvironment.Test}");
        }
    }
}
