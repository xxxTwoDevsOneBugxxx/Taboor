using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Options;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Taboor.Tests;

public class HistoryRegistryAndLocalizationTests
{
    [Fact]
    public void Registry_Default_Has_Unique_Keys_And_Rejects_Duplicates()
    {
        var all = HistoryEventRegistry.Default.All;
        Assert.NotEmpty(all);
        Assert.Equal(all.Count, all.Select(d => d.EventKey).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        var duplicateEvent = Assert.Throws<InvalidOperationException>(() =>
            HistoryEventRegistry.Create(
            [
                new("dup.key", "create", "roles", HistoryScope.Platform, "Role", null),
                new("dup.key", "update", "roles", HistoryScope.Platform, "Role", null)
            ]));
        Assert.Contains("dup.key", duplicateEvent.Message);

        var duplicateLegacy = Assert.Throws<InvalidOperationException>(() =>
            HistoryEventRegistry.Create(
            [
                new("k1", "create", "roles", HistoryScope.Platform, "Role", null, false, ["Role.Created"]),
                new("k2", "update", "roles", HistoryScope.Platform, "Role", null, false, ["Role.Created"])
            ]));
        Assert.Contains("Role.Created", duplicateLegacy.Message);
    }

    [Fact]
    public void Registry_Resolves_All_Legacy_Plan_User_Role_And_Subscription_Actions()
    {
        string[] legacyActions =
        [
            "Role.Created", "Role.Updated", "Role.PermissionsUpdated", "Role.Activated", "Role.Deactivated", "Role.Deleted",
            "User.Created", "User.Updated", "User.RolesUpdated", "User.Blocked", "User.BlockDurationUpdated",
            "User.Unblocked", "User.SoftDeleted", "User.Restored", "User.PermanentlyDeleted",
            "User.PasswordResetRequested", "User.EmailChanged", "User.EmailChangeRequested", "User.EmailChangeCompleted",
            "User.SessionRevoked", "User.AllSessionsRevoked",
            "User.MembershipAdded", "User.MembershipUpdated", "User.MembershipRemoved",
            "User.InvitationAccepted", "User.InvitationCancelled", "User.InvitationResent",
            "Plan.Created", "Plan.Updated", "Plan.PricingUpdated", "Plan.LimitsUpdated", "Plan.Activated", "Plan.Deactivated", "Plan.Deleted",
            "Subscription.PlanChanged", "Subscription.RenewedKeepingTerms", "Subscription.RenewedWithCurrentTerms", "Subscription.Cancelled",
            "Tenant.Created", "Tenant.Updated", "Tenant.Activated", "Tenant.Suspended"
        ];

        foreach (var action in legacyActions)
        {
            var def = HistoryEventRegistry.Default.FindByLegacyAction(action);
            Assert.NotNull(def);
            Assert.Equal(HistoryScope.Platform, def.Scope);
        }
    }

    [Fact]
    public void Localizer_Translates_En_And_Ar_And_Resolves_Bilingual_Search_Terms()
    {
        var factory = new Microsoft.Extensions.Localization.ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions()),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        var stringLocalizer = new StringLocalizer<HistoryResources>(factory);
        var localizer = new HistoryLocalizer(stringLocalizer, HistoryEventRegistry.Default);

        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("en");
            Assert.Equal("Created plan", localizer.GetEventTitle(HistoryEventKeys.PlanCreated));
            Assert.Equal("Plans Management", localizer.GetModuleLabel(HistoryModuleKeys.Plans));
            Assert.Equal("Monthly Price", localizer.GetFieldLabel("monthlyPrice"));

            CultureInfo.CurrentUICulture = new CultureInfo("ar");
            Assert.Equal("تم إنشاء باقة", localizer.GetEventTitle(HistoryEventKeys.PlanCreated));
            Assert.Equal("إدارة الباقات", localizer.GetModuleLabel(HistoryModuleKeys.Plans));
            Assert.Equal("السعر الشهري", localizer.GetFieldLabel("monthlyPrice"));

            // Bilingual search term resolution works regardless of active culture
            var arMatches = localizer.ResolveMatchingEventKeys("باقة");
            Assert.Contains(HistoryEventKeys.PlanCreated, arMatches);

            var enMatches = localizer.ResolveMatchingEventKeys("Blocked");
            Assert.Contains(HistoryEventKeys.UserBlocked, enMatches);
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [Fact]
    public async Task AuditLogService_Redacts_Sensitive_Fields_And_Sets_Prospective_Retention()
    {
        var dbOpts = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite("DataSource=:memory:")
            .Options;
        await using var db = new ApplicationDbContext(dbOpts);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var currentUser = new FakeCurrentUserService
        {
            UserId = "actor-1",
            IsAuthenticated = true,
            IpAddress = "10.0.0.5",
            UserAgent = "TaboorTest/1.0",
            CorrelationId = "corr-123"
        };

        var retentionOpts = Options.Create(new HistoryRetentionOptions
        {
            ViewRetentionDays = 90,
            MutationRetentionDays = null,
            PolicyVersion = 2
        });

        var service = new AuditLogService(db, currentUser, HistoryEventRegistry.Default, retentionOpts);

        await service.WriteAsync(new AuditLogEntry(
            Action: "User.Created",
            EntityType: "User",
            EntityId: "user-1",
            NewValues: new Dictionary<string, object?>
            {
                ["email"] = "a@b.com",
                ["password"] = "SuperSecret123!",
                ["apiKey"] = "key-999",
                ["nationalId"] = "29901011234567"
            },
            ResourceNameSnapshot: "Alice"), ct: CancellationToken.None);

        await service.WriteViewIfAbsentAsync(new AuditLogEntry(
            Action: "Plan.Viewed",
            EntityType: "Plan",
            EntityId: "5",
            EventKey: HistoryEventKeys.PlanViewed,
            ActionKey: HistoryActionKeys.View,
            ModuleKey: HistoryModuleKeys.Plans,
            ResourceNameSnapshot: "Starter",
            Scope: HistoryScope.Platform,
            InteractionId: "view-plan-5-once"), ct: CancellationToken.None);

        var logs = await db.AuditLogs.OrderBy(x => x.CreatedAt).ToListAsync();
        Assert.Equal(2, logs.Count);

        var mutation = logs[0];
        Assert.Equal(HistoryEventKeys.UserCreated, mutation.EventKey);
        Assert.Equal(HistoryScope.Platform, mutation.Scope);
        Assert.Null(mutation.RetentionExpiresAt);
        Assert.Equal(2, mutation.RetentionPolicyVersion);
        Assert.Contains("[REDACTED]", mutation.NewValuesJson);
        Assert.DoesNotContain("SuperSecret123!", mutation.NewValuesJson);
        Assert.DoesNotContain("key-999", mutation.NewValuesJson);
        Assert.Contains("**********4567", mutation.NewValuesJson);
        Assert.Equal("TaboorTest/1.0", mutation.UserAgent);

        var view = logs[1];
        Assert.Equal(HistoryEventKeys.PlanViewed, view.EventKey);
        Assert.NotNull(view.RetentionExpiresAt);
        var deltaDays = (view.RetentionExpiresAt!.Value - view.CreatedAt).TotalDays;
        Assert.InRange(deltaDays, 89.9, 90.1);

        // Exercise HistoryQueryProjector typed changes across all JSON value kinds
        var stringLocalizer = new StringLocalizer<HistoryResources>(
            new Microsoft.Extensions.Localization.ResourceManagerStringLocalizerFactory(
                Options.Create(new LocalizationOptions()),
                Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance));
        var histLocalizer = new HistoryLocalizer(stringLocalizer, HistoryEventRegistry.Default);

        var prevJson = """{"maxBranches":0,"isActive":false,"roles":["A"],"expiresAt":"2026-12-01T10:00:00Z"}""";
        var nextJson = """{"maxBranches":null,"isActive":true,"roles":["A","B"],"meta":{"k":1},"emptyStr":""}""";
        var changes = Taboor_Application.Features.History.Common.HistoryQueryProjector.ParseChanges(
            prevJson, nextJson, histLocalizer, canViewSensitiveData: true);
        Assert.Contains(changes, c => c.FieldKey == "maxBranches" && c.NewValue == "Unlimited");
        Assert.Contains(changes, c => c.FieldKey == "isActive" && c.NewValue == "Yes");
        Assert.Contains(changes, c => c.FieldKey == "roles" && c.NewValue == "A, B");
        Assert.Empty(Taboor_Application.Features.History.Common.HistoryQueryProjector.ParseChanges(
            "{invalid-json", null, histLocalizer, true));

        // Cover HistoryLocalizer null/empty/unknown fallbacks & bilingual action/module resolution
        Assert.Equal("System activity", histLocalizer.GetEventTitle(null, null));
        Assert.Equal("Custom.Fallback", histLocalizer.GetEventTitle("unknown.event", "Custom.Fallback"));
        Assert.Equal("System", histLocalizer.GetModuleLabel(null));
        Assert.Equal("custom_mod", histLocalizer.GetModuleLabel("custom_mod"));
        Assert.Equal("Update", histLocalizer.GetActionLabel(null));
        Assert.Equal("custom_act", histLocalizer.GetActionLabel("custom_act"));
        Assert.Equal("", histLocalizer.GetFieldLabel(""));
        Assert.Equal("PascalField", histLocalizer.GetFieldLabel("PascalField"));
        Assert.Equal("Platform", histLocalizer.GetScopeLabel(HistoryScope.Platform));
        Assert.Equal("Success", histLocalizer.GetOutcomeLabel(null));
        Assert.Empty(histLocalizer.ResolveMatchingEventKeys(" "));
        Assert.NotEmpty(histLocalizer.ResolveMatchingModuleKeys("الباقات"));
        Assert.NotEmpty(histLocalizer.ResolveMatchingActionKeys("إنشاء"));
        Assert.Null(HistoryEventRegistry.Default.FindByEventKey(" "));
        Assert.Null(HistoryEventRegistry.Default.FindByLegacyAction(null));

        // Cover AuditLogService InferActionKey/InferModuleKey/MaskNationalId branches
        Assert.Null(AuditLogService.MaskNationalId(null));
        Assert.Equal("***", AuditLogService.MaskNationalId("123"));
        string[] inferredActions =
        [
            "Custom.Created", "Custom.Deleted", "Custom.Activated", "Custom.Deactivated",
            "Custom.Unblocked", "Custom.Blocked", "Custom.Restored", "Custom.Suspended",
            "Custom.Renewed", "Custom.Cancelled", "Custom.Viewed", "Custom.Updated", "Custom.Other"
        ];
        foreach (var act in inferredActions)
        {
            await service.WriteAsync(new AuditLogEntry(act, "Role", "r-1", ActorUserIdOverride: null));
        }
        await service.WriteAsync(new AuditLogEntry("Tenant.Custom", "Tenant", "t-1", TenantId: Guid.NewGuid()));
        await service.WriteAsync(new AuditLogEntry("History.Custom", "History", "h-1"));
        await service.WriteAsync(new AuditLogEntry("Other.Custom", "Unknown", "u-1"));

        // Cover nested object and collection secret redaction
        using var nestedJson = System.Text.Json.JsonDocument.Parse("""{"nestedToken":"tok-abc","items":["ok",{"clientSecret":"sec-1","nationalId":"29901011234567"}]}""");
        await service.WriteAsync(new AuditLogEntry(
            Action: "User.Updated",
            EntityType: "User",
            EntityId: "nested-1",
            NewValues: new Dictionary<string, object?>
            {
                ["profile"] = new Dictionary<string, object?>
                {
                    ["otp"] = "654321",
                    ["nationalId"] = "29001011239999",
                    ["tags"] = new List<object?> { "vip", new Dictionary<string, object?> { ["apiKey"] = "ak-live" } }
                },
                ["rawJson"] = nestedJson.RootElement.Clone()
            }));

        var nestedLog = await db.AuditLogs.AsNoTracking().FirstAsync(a => a.EntityId == "nested-1");
        Assert.DoesNotContain("654321", nestedLog.NewValuesJson);
        Assert.DoesNotContain("ak-live", nestedLog.NewValuesJson);
        Assert.DoesNotContain("tok-abc", nestedLog.NewValuesJson);
        Assert.DoesNotContain("sec-1", nestedLog.NewValuesJson);
        Assert.Contains("[REDACTED]", nestedLog.NewValuesJson);
        Assert.Contains("**********9999", nestedLog.NewValuesJson);
        Assert.Contains("**********4567", nestedLog.NewValuesJson);

        // Cover non-SQL-Server retention cleanup (expired deletion & empty early exit)
        var expiredLog = AuditLog.Create(
            "actor-1", "a@b.com", "Actor", "Plan.Viewed", "Plan", "9",
            scope: HistoryScope.Platform, actionKey: HistoryActionKeys.View,
            retentionExpiresAt: DateTime.UtcNow.AddDays(-1));
        db.AuditLogs.Add(expiredLog);
        await db.SaveChangesAsync();

        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        services.AddSingleton(db);
        var sp = services.BuildServiceProvider();
        var cleanup = new HistoryRetentionCleanupService(
            sp.GetRequiredService<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>(),
            Options.Create(new HistoryRetentionOptions { BatchSize = 10, MaxBatchesPerRun = 5 }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<HistoryRetentionCleanupService>.Instance);

        var removed = await cleanup.RunCleanupOnceAsync(DateTime.UtcNow);
        Assert.Equal(1, removed);
        var removedSecond = await cleanup.RunCleanupOnceAsync(DateTime.UtcNow);
        Assert.Equal(0, removedSecond);
    }

    [Fact]
    public void UtcDateTimeJsonConverter_Serializes_With_Z_And_Normalizes_On_Read()
    {
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        options.Converters.Add(new Taboor_API.Serialization.UtcDateTimeJsonConverter());
        options.Converters.Add(new Taboor_API.Serialization.NullableUtcDateTimeJsonConverter());

        var payload = new DateSerializationSample(
            UnspecifiedDt: new DateTime(2026, 6, 15, 21, 30, 0, DateTimeKind.Unspecified),
            UtcDt: new DateTime(2026, 6, 15, 21, 30, 0, DateTimeKind.Utc),
            LocalDt: new DateTime(2026, 6, 15, 21, 30, 0, DateTimeKind.Local),
            NullableSet: new DateTime(2026, 12, 8, 21, 24, 0, DateTimeKind.Unspecified),
            NullableNull: null,
            WorkingOpenTime: new TimeOnly(9, 0),
            CalendarDate: new DateOnly(2026, 6, 15));

        var json = System.Text.Json.JsonSerializer.Serialize(payload, options);

        Assert.Contains("\"unspecifiedDt\":\"2026-06-15T21:30:00.0000000Z\"", json);
        Assert.Contains("\"utcDt\":\"2026-06-15T21:30:00.0000000Z\"", json);
        Assert.Contains("\"nullableSet\":\"2026-12-08T21:24:00.0000000Z\"", json);
        Assert.Contains("\"nullableNull\":null", json);
        Assert.Contains("\"workingOpenTime\":\"09:00:00\"", json);
        Assert.Contains("\"calendarDate\":\"2026-06-15\"", json);

        var roundTripped = System.Text.Json.JsonSerializer.Deserialize<DateSerializationSample>(json, options)!;
        Assert.Equal(DateTimeKind.Utc, roundTripped.UnspecifiedDt.Kind);
        Assert.Equal(DateTimeKind.Utc, roundTripped.UtcDt.Kind);
        Assert.Equal(DateTimeKind.Utc, roundTripped.LocalDt.Kind);
        Assert.Equal(DateTimeKind.Utc, roundTripped.NullableSet!.Value.Kind);
        Assert.Null(roundTripped.NullableNull);
        Assert.Equal(new TimeOnly(9, 0), roundTripped.WorkingOpenTime);
        Assert.Equal(new DateOnly(2026, 6, 15), roundTripped.CalendarDate);

        // Deserializing an explicit offset converts to the equivalent UTC instant
        const string offsetJson = """
            {
              "unspecifiedDt": "2026-06-15T23:30:00+02:00",
              "utcDt": "2026-06-15T21:30:00Z",
              "localDt": "2026-06-15T17:30:00-04:00",
              "nullableSet": "2026-06-15T23:30:00",
              "nullableNull": null,
              "workingOpenTime": "09:00:00",
              "calendarDate": "2026-06-15"
            }
            """;
        var parsed = System.Text.Json.JsonSerializer.Deserialize<DateSerializationSample>(offsetJson, options)!;
        Assert.Equal(new DateTime(2026, 6, 15, 21, 30, 0, DateTimeKind.Utc), parsed.UnspecifiedDt);
        Assert.Equal(new DateTime(2026, 6, 15, 21, 30, 0, DateTimeKind.Utc), parsed.LocalDt);
        Assert.Equal(DateTimeKind.Utc, parsed.NullableSet!.Value.Kind);
        Assert.Equal(new DateTime(2026, 6, 15, 23, 30, 0, DateTimeKind.Utc), parsed.NullableSet.Value);
    }

    [Fact]
    public void ResolveDateRange_Respects_BrowserOffset_Dst_And_Custom_Ranges()
    {
        // Today & Yesterday in UTC+2 (-120) vs UTC+3 DST (-180) vs UTC-5 (+300)
        var (todayStart, todayEnd) = Taboor_Application.Features.History.Queries.GetHistory.GetHistoryQueryHandler
            .ResolveDateRange("today", null, null, tzOffsetMinutes: -120);
        Assert.NotNull(todayStart);
        Assert.NotNull(todayEnd);
        Assert.Equal(TimeSpan.FromDays(1).Add(TimeSpan.FromTicks(-1)), todayEnd!.Value - todayStart!.Value);
        Assert.Equal(22, todayStart.Value.Hour); // 00:00 UTC+2 == 22:00 UTC previous day

        var (dstTodayStart, _) = Taboor_Application.Features.History.Queries.GetHistory.GetHistoryQueryHandler
            .ResolveDateRange("today", null, null, tzOffsetMinutes: -180);
        Assert.Equal(21, dstTodayStart!.Value.Hour); // 00:00 UTC+3 (DST) == 21:00 UTC previous day

        var (nyYesterdayStart, nyYesterdayEnd) = Taboor_Application.Features.History.Queries.GetHistory.GetHistoryQueryHandler
            .ResolveDateRange("yesterday", null, null, tzOffsetMinutes: 300);
        Assert.Equal(5, nyYesterdayStart!.Value.Hour); // 00:00 UTC-5 == 05:00 UTC
        Assert.Equal(TimeSpan.FromDays(1).Add(TimeSpan.FromTicks(-1)), nyYesterdayEnd!.Value - nyYesterdayStart.Value);

        // Custom range across a spring-forward 23-hour DST day (local offsets -05:00 -> -04:00)
        var springFrom = new DateTimeOffset(2026, 3, 8, 0, 0, 0, TimeSpan.FromHours(-5)).UtcDateTime;
        var springTo = new DateTimeOffset(2026, 3, 8, 23, 59, 59, 999, TimeSpan.FromHours(-4)).UtcDateTime;
        var (resolvedSpringFrom, resolvedSpringTo) = Taboor_Application.Features.History.Queries.GetHistory.GetHistoryQueryHandler
            .ResolveDateRange(null, springFrom, springTo, tzOffsetMinutes: 240);
        Assert.Equal(springFrom, resolvedSpringFrom);
        Assert.Equal(springTo, resolvedSpringTo);
        Assert.Equal(23, Math.Round((resolvedSpringTo!.Value - resolvedSpringFrom!.Value).TotalHours));
    }

    private sealed record DateSerializationSample(
        DateTime UnspecifiedDt,
        DateTime UtcDt,
        DateTime LocalDt,
        DateTime? NullableSet,
        DateTime? NullableNull,
        TimeOnly WorkingOpenTime,
        DateOnly CalendarDate);

    private sealed class FakeCurrentUserService : ICurrentUserService
    {
        public string? UserId { get; set; }
        public string? RequestedTenantIdRaw { get; set; }
        public bool IsAuthenticated { get; set; }
        public string? IpAddress { get; set; }
        public string? CorrelationId { get; set; }
        public string? ClientType { get; set; }
        public string? DeviceName { get; set; }
        public string? OperatingSystem { get; set; }
        public string? Browser { get; set; }
        public string? UserAgent { get; set; }
    }
}
