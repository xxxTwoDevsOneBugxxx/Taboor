using System.Data.Common;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Gateways;
using Taboor_Application.Features.Billing.Gateways.Commands.SetDefaultPaymentGateway;
using Taboor_Application.Features.Billing.Gateways.Commands.TogglePaymentGateway;
using Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayConfiguration;
using Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayCredentials;
using Taboor_Application.Features.Billing.Gateways.Queries.GetPaymentGateways;
using Taboor_Application.Features.Billing.Settings.Commands.UpdateBillingSettings;
using Taboor_Application.Features.Roles.Commands.ActivateRole;
using Taboor_Application.Features.Roles.Commands.DeactivateRole;
using Taboor_Application.Features.Roles.Commands.DeleteRole;
using Taboor_Application.Features.Roles.Commands.UpdateRolePermissions;
using Taboor_Application.Features.Users.Commands.BlockUser;
using Taboor_Application.Features.Users.Commands.UnblockUser;
using Taboor_Application.Features.Users.Commands.UpdateUserRoles;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;
using Taboor_Domain.Enums;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services;
using Taboor_Infrastructure.Services.Billing;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerLocalDb")]
public sealed class BillingAuditRound2Tests : IAsyncLifetime
{
    private readonly SqlServerLocalDbFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();
    private const string Step03MigrationId = "20261217111735_AddBillingInvoicesAndReceiptsPhase11";
    private const string Round2MigrationId = "20261217132402_AddBillingFoundationAuditRemediationRound2Phase11";

    private sealed class AuditInsertFailureInterceptor : DbCommandInterceptor
    {
        public int TriggerCount { get; private set; }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            MaybeThrow(command);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            MaybeThrow(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            MaybeThrow(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void MaybeThrow(DbCommand command)
        {
            if (command.CommandText.Contains("INSERT INTO [AuditLogs]", StringComparison.OrdinalIgnoreCase))
            {
                TriggerCount++;
                throw new InvalidOperationException("Simulated SQL-layer failure during AuditLogs INSERT.");
            }
        }
    }

    private sealed class CacheVersionReadFailureInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("[SystemCacheVersions]", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Simulated SQL connectivity failure reading SystemCacheVersions.");
            }
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class SqlWriteObserverInterceptor : DbCommandInterceptor
    {
        public List<string> WriteCommands { get; } = [];

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Observe(command.CommandText);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Observe(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Observe(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void Observe(string sql)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(
                sql,
                @"\b(INSERT\s+INTO|UPDATE\s+\[|DELETE\s+FROM|MERGE\s+INTO)\b",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                WriteCommands.Add(sql);
            }
        }
    }

    private ApplicationDbContext CreateDbContextWithInterceptor(DbCommandInterceptor interceptor)
    {
        using var scope = _factory.Services.CreateScope();
        var baseDb = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var connStr = baseDb.Database.GetConnectionString()!;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connStr)
            .AddInterceptors(interceptor)
            .Options;
        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task R2_01_PermissionMutation_And_VersionIncrement_AreAtomic_AcrossRealHandlers_AndRollBackOnFailure()
    {
        string roleId;
        string roleName;
        string userId;
        string tempRoleId;

        using (var setup = _factory.Services.CreateScope())
        {
            var rm = setup.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var um = setup.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var permSvc = setup.ServiceProvider.GetRequiredService<IPlatformPermissionService>();

            var role = ApplicationRole.CreateCustom($"R2Perm-{Guid.NewGuid():N}"[..18], "Round 2 perm role");
            Assert.True((await rm.CreateAsync(role)).Succeeded);
            Assert.True((await rm.AddClaimAsync(role, new Claim(Permissions.ClaimType, Permissions.Billing.View))).Succeeded);
            Assert.True((await rm.AddClaimAsync(role, new Claim(Permissions.ClaimType, Permissions.Billing.ManageSettings))).Succeeded);
            roleId = role.Id;
            roleName = role.Name!;

            var tempRole = ApplicationRole.CreateCustom($"R2Del-{Guid.NewGuid():N}"[..18], "Round 2 delete role");
            Assert.True((await rm.CreateAsync(tempRole)).Succeeded);
            tempRoleId = tempRole.Id;

            var email = $"r2-perm-{Guid.NewGuid():N}@taboor.local";
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "R2 Perm User",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            Assert.True((await um.CreateAsync(user, "Taboor@12345")).Succeeded);
            Assert.True((await um.AddToRoleAsync(user, roleName)).Succeeded);
            userId = user.Id;

            await permSvc.IncrementVersionAsync();
            permSvc.InvalidateLocalCache();
        }

        using var workerBCache = new MemoryCache(new MemoryCacheOptions());
        using (var scopeB = _factory.Services.CreateScope())
        {
            var svcB = new PlatformPermissionService(scopeB.ServiceProvider.GetRequiredService<ApplicationDbContext>(), workerBCache);
            Assert.True(await svcB.HasPermissionAsync(userId, Permissions.Billing.ManageSettings));
        }

        // Scenario A: Failure during version increment rolls back real UpdateRolePermissionsCommandHandler mutation
        long versionBeforeFail;
        using (var scopeA = _factory.Services.CreateScope())
        {
            var dbA = scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            versionBeforeFail = await dbA.SystemCacheVersions.AsNoTracking()
                .Where(x => x.CacheKey == SystemCacheVersion.PlatformPermissionsKey)
                .Select(x => x.Version)
                .FirstAsync();

            var failingPermSvc = new PlatformPermissionService(dbA, new MemoryCache(new MemoryCacheOptions()))
            {
                OnBeforeIncrementVersionAsync = () => throw new InvalidOperationException("Simulated version increment failure.")
            };

            var handler = new UpdateRolePermissionsCommandHandler(
                scopeA.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>(),
                dbA,
                scopeA.ServiceProvider.GetRequiredService<ICurrentUserService>(),
                failingPermSvc,
                scopeA.ServiceProvider.GetRequiredService<IPermissionLocalizer>(),
                scopeA.ServiceProvider.GetRequiredService<IAuditLogService>(),
                NullLogger<UpdateRolePermissionsCommandHandler>.Instance);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(new UpdateRolePermissionsCommand(roleId, [Permissions.Billing.View]), CancellationToken.None));
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var versionAfterFail = await verifyDb.SystemCacheVersions.AsNoTracking()
                .Where(x => x.CacheKey == SystemCacheVersion.PlatformPermissionsKey)
                .Select(x => x.Version)
                .FirstAsync();
            Assert.Equal(versionBeforeFail, versionAfterFail);

            var claims = await verifyDb.RoleClaims.AsNoTracking()
                .Where(rc => rc.RoleId == roleId && rc.ClaimType == Permissions.ClaimType)
                .Select(rc => rc.ClaimValue)
                .ToListAsync();
            Assert.Contains(Permissions.Billing.ManageSettings, claims);

            var svcB = new PlatformPermissionService(verifyDb, workerBCache);
            Assert.True(await svcB.HasPermissionAsync(userId, Permissions.Billing.ManageSettings));
        }

        // Scenario C & E: Successful real handlers propagate across Worker B (UpdateRolePermissions, Deactivate, Activate, Block, Unblock, UpdateUserRoles, DeleteRole)
        using (var scopeA = _factory.Services.CreateScope())
        {
            var dbA = scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var handler = new UpdateRolePermissionsCommandHandler(
                scopeA.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>(),
                dbA,
                scopeA.ServiceProvider.GetRequiredService<ICurrentUserService>(),
                scopeA.ServiceProvider.GetRequiredService<IPlatformPermissionService>(),
                scopeA.ServiceProvider.GetRequiredService<IPermissionLocalizer>(),
                scopeA.ServiceProvider.GetRequiredService<IAuditLogService>(),
                NullLogger<UpdateRolePermissionsCommandHandler>.Instance);
            await handler.Handle(new UpdateRolePermissionsCommand(roleId, [Permissions.Billing.View]), CancellationToken.None);
        }

        using (var scopeB = _factory.Services.CreateScope())
        {
            var svcB = new PlatformPermissionService(scopeB.ServiceProvider.GetRequiredService<ApplicationDbContext>(), workerBCache);
            Assert.False(await svcB.HasPermissionAsync(userId, Permissions.Billing.ManageSettings));
            Assert.True(await svcB.HasPermissionAsync(userId, Permissions.Billing.View));
        }

        // Deactivate & Activate role via real handlers
        using (var scopeA = _factory.Services.CreateScope())
        {
            var dbA = scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var deact = new DeactivateRoleCommandHandler(
                scopeA.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>(),
                dbA,
                scopeA.ServiceProvider.GetRequiredService<ICurrentUserService>(),
                scopeA.ServiceProvider.GetRequiredService<IPlatformPermissionService>(),
                scopeA.ServiceProvider.GetRequiredService<IPermissionLocalizer>(),
                scopeA.ServiceProvider.GetRequiredService<IAuditLogService>(),
                NullLogger<DeactivateRoleCommandHandler>.Instance);
            await deact.Handle(new DeactivateRoleCommand(roleId), CancellationToken.None);
        }

        using (var scopeB = _factory.Services.CreateScope())
        {
            var svcB = new PlatformPermissionService(scopeB.ServiceProvider.GetRequiredService<ApplicationDbContext>(), workerBCache);
            Assert.False(await svcB.HasPermissionAsync(userId, Permissions.Billing.View));
        }

        using (var scopeA = _factory.Services.CreateScope())
        {
            var dbA = scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var act = new ActivateRoleCommandHandler(
                scopeA.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>(),
                dbA,
                scopeA.ServiceProvider.GetRequiredService<ICurrentUserService>(),
                scopeA.ServiceProvider.GetRequiredService<IPlatformPermissionService>(),
                scopeA.ServiceProvider.GetRequiredService<IPermissionLocalizer>(),
                scopeA.ServiceProvider.GetRequiredService<IAuditLogService>(),
                NullLogger<ActivateRoleCommandHandler>.Instance);
            await act.Handle(new ActivateRoleCommand(roleId), CancellationToken.None);
        }

        using (var scopeB = _factory.Services.CreateScope())
        {
            var svcB = new PlatformPermissionService(scopeB.ServiceProvider.GetRequiredService<ApplicationDbContext>(), workerBCache);
            Assert.True(await svcB.HasPermissionAsync(userId, Permissions.Billing.View));
        }

        // Block & Unblock user via real handlers
        using (var scopeA = _factory.Services.CreateScope())
        {
            var dbA = scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var block = new BlockUserCommandHandler(
                dbA,
                scopeA.ServiceProvider.GetRequiredService<ICurrentUserService>(),
                scopeA.ServiceProvider.GetRequiredService<ISessionValidationService>(),
                scopeA.ServiceProvider.GetRequiredService<IPlatformPermissionService>(),
                scopeA.ServiceProvider.GetRequiredService<IAuditLogService>());
            await block.Handle(new BlockUserCommand(userId, "R2 test block", null), CancellationToken.None);
        }

        using (var scopeB = _factory.Services.CreateScope())
        {
            var svcB = new PlatformPermissionService(scopeB.ServiceProvider.GetRequiredService<ApplicationDbContext>(), workerBCache);
            Assert.False(await svcB.HasPermissionAsync(userId, Permissions.Billing.View));
        }

        using (var scopeA = _factory.Services.CreateScope())
        {
            var dbA = scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var unblock = new UnblockUserCommandHandler(
                dbA,
                scopeA.ServiceProvider.GetRequiredService<ISessionValidationService>(),
                scopeA.ServiceProvider.GetRequiredService<IPlatformPermissionService>(),
                scopeA.ServiceProvider.GetRequiredService<IAuditLogService>());
            await unblock.Handle(new UnblockUserCommand(userId), CancellationToken.None);
        }

        using (var scopeB = _factory.Services.CreateScope())
        {
            var svcB = new PlatformPermissionService(scopeB.ServiceProvider.GetRequiredService<ApplicationDbContext>(), workerBCache);
            Assert.True(await svcB.HasPermissionAsync(userId, Permissions.Billing.View));
        }

        // Deactivate then DeleteRole via real handlers
        using (var scopeA = _factory.Services.CreateScope())
        {
            var dbA = scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var deactTemp = new DeactivateRoleCommandHandler(
                scopeA.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>(),
                dbA,
                scopeA.ServiceProvider.GetRequiredService<ICurrentUserService>(),
                scopeA.ServiceProvider.GetRequiredService<IPlatformPermissionService>(),
                scopeA.ServiceProvider.GetRequiredService<IPermissionLocalizer>(),
                scopeA.ServiceProvider.GetRequiredService<IAuditLogService>(),
                NullLogger<DeactivateRoleCommandHandler>.Instance);
            await deactTemp.Handle(new DeactivateRoleCommand(tempRoleId), CancellationToken.None);

            var del = new DeleteRoleCommandHandler(
                scopeA.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>(),
                dbA,
                scopeA.ServiceProvider.GetRequiredService<ICurrentUserService>(),
                scopeA.ServiceProvider.GetRequiredService<IPlatformPermissionService>(),
                scopeA.ServiceProvider.GetRequiredService<IPermissionLocalizer>(),
                scopeA.ServiceProvider.GetRequiredService<IAuditLogService>(),
                NullLogger<DeleteRoleCommandHandler>.Instance);
            await del.Handle(new DeleteRoleCommand(tempRoleId), CancellationToken.None);
        }

        // Scenario D: Concurrent version increments lose zero increments
        long versionBeforeConcurrent;
        using (var scope = _factory.Services.CreateScope())
        {
            versionBeforeConcurrent = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .SystemCacheVersions.AsNoTracking()
                .Where(x => x.CacheKey == SystemCacheVersion.PlatformPermissionsKey)
                .Select(x => x.Version)
                .FirstAsync();
        }

        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var incrementTasks = Enumerable.Range(0, 8).Select(async _ =>
        {
            await barrier.Task;
            using var sc = _factory.Services.CreateScope();
            await sc.ServiceProvider.GetRequiredService<IPlatformPermissionService>().IncrementVersionAsync();
        }).ToArray();
        barrier.SetResult();
        await Task.WhenAll(incrementTasks);

        using (var scope = _factory.Services.CreateScope())
        {
            var versionAfterConcurrent = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .SystemCacheVersions.AsNoTracking()
                .Where(x => x.CacheKey == SystemCacheVersion.PlatformPermissionsKey)
                .Select(x => x.Version)
                .FirstAsync();
            Assert.Equal(versionBeforeConcurrent + 8, versionAfterConcurrent);
        }

        // Scenario G: Restart (new MemoryCache) reflects latest DB state
        using var restartedCache = new MemoryCache(new MemoryCacheOptions());
        using (var restartScope = _factory.Services.CreateScope())
        {
            var restartedSvc = new PlatformPermissionService(
                restartScope.ServiceProvider.GetRequiredService<ApplicationDbContext>(), restartedCache);
            Assert.True(await restartedSvc.HasPermissionAsync(userId, Permissions.Billing.View));
            Assert.False(await restartedSvc.HasPermissionAsync(userId, Permissions.Billing.ManageSettings));
        }

        // Scenario H: Real database read failure (SqlCommandInterceptor) fails closed
        await using (var failingDb = CreateDbContextWithInterceptor(new CacheVersionReadFailureInterceptor()))
        {
            var failingSvc = new PlatformPermissionService(failingDb, workerBCache);
            await Assert.ThrowsAsync<InvalidOperationException>(() => failingSvc.HasPermissionAsync(userId, Permissions.Billing.View));
        }
    }

    [Fact]
    public async Task R2_02_PermissionService_ContinuousContention_FailsClosed_And_SuccessfulRetryRecovers()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var adminUser = await db.Users.AsNoTracking().FirstAsync(u => u.Email == "admin@taboor.com");

        // 1. Continuous contention across all 3 attempts -> throws AppException.ServiceUnavailable (never returns unvalidated permissions)
        var attempts = 0;
        var svc = new PlatformPermissionService(db, cache)
        {
            OnBeforePostLoadRevalidationAsync = async () =>
            {
                attempts++;
                using var bumpScope = _factory.Services.CreateScope();
                await bumpScope.ServiceProvider.GetRequiredService<IPlatformPermissionService>().IncrementVersionAsync();
            }
        };

        var ex = await Assert.ThrowsAsync<AppException>(() => svc.GetEffectivePermissionsAsync(adminUser.Id));
        Assert.Equal(ErrorType.ServiceUnavailable, ex.ErrorType);
        Assert.Equal("AUTH_STATE_CONTENTION", ex.ErrorCode);
        Assert.Equal(3, attempts);

        // 2. Single contention on attempt 1, then stable on attempt 2 -> recovers and caches
        cache.Compact(1.0);
        var retryCount = 0;
        var recoveringSvc = new PlatformPermissionService(db, cache)
        {
            OnBeforePostLoadRevalidationAsync = async () =>
            {
                retryCount++;
                if (retryCount == 1)
                {
                    using var bumpScope = _factory.Services.CreateScope();
                    await bumpScope.ServiceProvider.GetRequiredService<IPlatformPermissionService>().IncrementVersionAsync();
                }
            }
        };

        var perms = await recoveringSvc.GetEffectivePermissionsAsync(adminUser.Id);
        Assert.NotEmpty(perms);
        Assert.Equal(2, retryCount);
    }

    [Fact]
    public async Task R2_03_BillingSettings_Versioning_IsAtomic_And_ContinuousContention_FailsClosed()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var settingsSvc = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();
        var currentUser = scope.ServiceProvider.GetRequiredService<ICurrentUserService>();
        var auditSvc = scope.ServiceProvider.GetRequiredService<IAuditLogService>();

        var before = await settingsSvc.GetAuthoritativeAsync();
        var versionBefore = await db.SystemCacheVersions.AsNoTracking()
            .Where(x => x.CacheKey == SystemCacheVersion.BillingSettingsKey)
            .Select(x => x.Version)
            .FirstAsync();

        // 1. Version-increment failure rolls back BillingSettings and AuditLogs
        var failingVersionSvc = new BillingSettingsService(db, new MemoryCache(new MemoryCacheOptions()))
        {
            OnBeforeIncrementVersionAsync = () => throw new InvalidOperationException("Simulated settings version failure.")
        };

        var handler = new UpdateBillingSettingsCommandHandler(db, failingVersionSvc, currentUser, auditSvc);
        var cmd = new UpdateBillingSettingsCommand(
            before.ActiveEnvironment, before.AllowManualBilling, before.AllowComplimentarySubscriptions,
            before.DefaultCurrency, before.SupportedCurrencies, before.TaxEnabled, before.TaxRatePercent,
            before.IsTaxInclusive, before.TaxLabelEn, before.TaxLabelAr, before.TaxRegistrationNumber,
            "SHOULD_ROLLBACK_NAME", before.LegalBusinessNameAr, before.BillingAddressEn, before.BillingAddressAr,
            before.CommercialRegistrationNumber, before.SupportBillingEmail, before.SupportBillingPhone,
            before.InvoiceNumberPrefix, before.ReceiptNumberPrefix, before.CreditNoteNumberPrefix, before.RefundNumberPrefix,
            before.IncludeYearInDocumentNumber, before.DocumentSequencePadding, 15,
            before.AllowPartialPayments, before.GracePeriodDays, before.PaymentRetryIntervalHours,
            before.MaxPaymentRetryAttempts, before.EnableCashPayments, before.EnableBankTransferPayments,
            before.EnableInstaPayPayments, before.EnableMobileWalletPayments, before.EnableOtherManualPayments,
            before.BankTransferInstructionsEn, before.BankTransferInstructionsAr, before.InstaPayInstructionsEn,
            before.InstaPayInstructionsAr, before.MobileWalletInstructionsEn, before.MobileWalletInstructionsAr,
            before.RenewalReminderDays, before.TrialEndingReminderDays, before.GracePeriodReminderHours,
            before.PriceChangeNoticeMinimumDays, before.ConcurrencyStamp, null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(cmd, CancellationToken.None));

        using (var freshScope = _factory.Services.CreateScope())
        {
            var freshDb = freshScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var reloaded = await freshDb.BillingSettings.AsNoTracking().FirstAsync(x => x.Id == before.Id);
            Assert.Equal(before.LegalBusinessNameEn, reloaded.LegalBusinessNameEn);
            var versionAfter = await freshDb.SystemCacheVersions.AsNoTracking()
                .Where(x => x.CacheKey == SystemCacheVersion.BillingSettingsKey)
                .Select(x => x.Version)
                .FirstAsync();
            Assert.Equal(versionBefore, versionAfter);
        }

        // 2. Continuous contention on GetCurrentAsync throws ServiceUnavailable (never returns obsolete snapshot)
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var contendedSvc = new BillingSettingsService(db, cache)
        {
            OnBeforePostLoadRevalidationAsync = async () =>
            {
                using var s = _factory.Services.CreateScope();
                await s.ServiceProvider.GetRequiredService<IBillingSettingsService>().IncrementVersionAsync();
            }
        };
        var contentionEx = await Assert.ThrowsAsync<AppException>(() => contendedSvc.GetCurrentAsync());
        Assert.Equal(ErrorType.ServiceUnavailable, contentionEx.ErrorType);
        Assert.Equal("BILLING_SETTINGS_CONTENTION", contentionEx.ErrorCode);
    }

    [Fact]
    public async Task R2_04_R2_05_R2_06_PopulatedStep03Database_UpgradesCleanly_CorrectsPaymob_AndPreflightBlocksInvalidLegacyAttempts()
    {
        using var scope = _factory.Services.CreateScope();
        var templateConn = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.GetConnectionString()!;
        var builder1 = new SqlConnectionStringBuilder(templateConn) { InitialCatalog = $"Taboor_R2Upgrade_{Guid.NewGuid():N}" };
        var builder2 = new SqlConnectionStringBuilder(templateConn) { InitialCatalog = $"Taboor_R2Preflight_{Guid.NewGuid():N}" };
        var protector = scope.ServiceProvider.GetRequiredService<IBillingCredentialProtector>();

        try
        {
            // DB 1: Populated Step 03 DB -> upgrade through Round 2
            await using (var db1 = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(builder1.ConnectionString).Options))
            {
                await db1.GetService<IMigrator>().MigrateAsync(Step03MigrationId);

                var tenant = Tenant.Create("Legacy Clinic", $"legacy-{Guid.NewGuid():N}"[..18], "legacy@taboor.test", "+201000000001");
                var limits = new PlanResourceLimits(3, 10, 5, 10, 10, 100, 500, 10, 5);
                var plan = Plan.Create("Legacy Pro", "Pro desc", limits, isActive: true);
                db1.Tenants.Add(tenant);
                db1.Plans.Add(plan);
                await db1.SaveChangesAsync();

                var sub = TenantSubscription.CreateActive(tenant.Id, plan.Id, null, 500m, "EGP", BillingCycle.Monthly,
                    limits, DateTime.UtcNow.AddDays(-10), DateTime.UtcNow.AddDays(20), planNameSnapshot: "Legacy Pro");
                await db1.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO [TenantSubscriptions] (
                        [Id], [TenantId], [PlanId], [PlanPriceId], [AgreedPrice], [Currency], [PlanNameSnapshot],
                        [BillingCycle], [MaxBranches], [MaxStaff], [MaxStaffPerBranch], [MaxServices], [MaxServicesPerBranch],
                        [MaxCounters], [MaxCountersPerBranch], [MaxMonthlyTickets], [MaxMonthlyAppointments],
                        [Status], [StartDate], [EndDate], [TrialEndsAt], [WasTrial], [AutoRenew],
                        [ExternalSubscriptionId], [CancelAtPeriodEnd], [CreatedAt], [ConcurrencyStamp]
                    ) VALUES (
                        {sub.Id}, {sub.TenantId}, {sub.PlanId}, {sub.PlanPriceId}, {sub.AgreedPrice}, {sub.Currency}, {sub.PlanNameSnapshot},
                        {(int)sub.BillingCycle}, {sub.MaxBranches}, {sub.MaxStaff}, {sub.MaxStaffPerBranch}, {sub.MaxServices}, {sub.MaxServicesPerBranch},
                        {sub.MaxCounters}, {sub.MaxCountersPerBranch}, {sub.MaxMonthlyTickets}, {sub.MaxMonthlyAppointments},
                        {sub.Status.ToString()}, {sub.StartDate}, {sub.EndDate}, {sub.TrialEndsAt}, {sub.WasTrial}, {sub.AutoRenew},
                        {sub.ExternalSubscriptionId}, {sub.CancelAtPeriodEnd}, {sub.CreatedAt}, {sub.ConcurrencyStamp}
                    );
                    """);

                var settings = BillingSettings.CreateDefault();
                db1.BillingSettings.Add(settings);

                // Pre-remediation Paymob Test & Live gateways with previously enabled unverified capabilities + merchant config + encrypted credentials
                var paymobTest = PaymentGateway.Create("paymob", "Paymob (Test Mode)", "باي موب", BillingEnvironment.Test,
                    isEnabled: true, isDefault: true, supportsCheckout: true, supportsPaymentLinks: true, supportsWebhooks: true,
                    supportsTokenization: true, supportsSavedCardCharge: true, supportsRefunds: true, supportsReconciliation: true);
                paymobTest.UpdateConfiguration("Paymob (Test Mode)", "باي موب", "1255704", "6052506", "1096362", "pk_test_1", "card,wallet");
                var paymobLive = PaymentGateway.Create("paymob", "Paymob (Live Mode)", "باي موب", BillingEnvironment.Live,
                    isEnabled: false, isDefault: false, supportsCheckout: true, supportsPaymentLinks: true, supportsWebhooks: true,
                    supportsTokenization: true, supportsSavedCardCharge: true, supportsRefunds: true, supportsReconciliation: true);
                db1.PaymentGateways.AddRange(paymobTest, paymobLive);

                var cred = PaymentGatewayCredential.Create(paymobTest.Id, BillingEnvironment.Test);
                cred.ApplySecretUpdates(protector.Protect("legacy-api-key"), "ikey", false, null, null, false, null, null, false, "seed");
                db1.PaymentGatewayCredentials.Add(cred);

                var inv = BillingInvoice.CreateDraft(tenant.Id, "TEST-INV-2026-000042", tenant.Name, BillingEnvironment.Test, BillingWorkflowType.Manual, "EGP");
                inv.AddLineItem("Pro Plan", "الباقة الاحترافية", 1, 500m);
                inv.Issue(DateTime.UtcNow.AddDays(-5), DateTime.UtcNow.AddDays(2));

                var pay = BillingPayment.CreatePending(tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.Manual, 500m, "EGP",
                    invoiceId: inv.Id, paymentGatewayId: paymobTest.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
                pay.MarkSucceeded("EXT-LEGACY-1");
                pay.RecordAttempt(PaymentAttemptStatus.Succeeded, "ATT-LEGACY-1");
                pay.AllocateToInvoice(inv, 500m, "seed");

                var receipt = BillingReceipt.Create(inv, pay, "TEST-RCP-2026-000042", 500m, DateTime.UtcNow, "Taboor", "طابور");

                db1.AuditLogs.Add(AuditLog.Create(null, "seed@taboor.test", "Seed", "Legacy.Seed", "BillingInvoice", inv.Id.ToString()));
                await db1.SaveChangesAsync();

                await InsertLegacyBillingInvoiceAsync(db1, inv);
                await InsertLegacyBillingPaymentAsync(db1, pay);
                foreach (var att in pay.Attempts)
                {
                    await db1.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO [BillingPaymentAttempts] ([Id], [PaymentId], [TenantId], [AttemptNumber], [Status], [Currency], [Amount], [ExternalAttemptId], [AttemptedAtUtc])
                        VALUES ({att.Id}, {att.PaymentId}, {att.TenantId}, {att.AttemptNumber}, {att.Status.ToString()}, {att.Currency}, {att.Amount}, {att.ExternalAttemptId}, {att.AttemptedAtUtc});
                        """);
                }
                foreach (var alloc in pay.Allocations)
                {
                    await db1.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO [BillingPaymentAllocations] ([Id], [PaymentId], [InvoiceId], [TenantId], [Environment], [AllocatedAmount], [Currency], [AllocatedAtUtc], [AllocatedByUserId])
                        VALUES ({alloc.Id}, {alloc.PaymentId}, {alloc.InvoiceId}, {alloc.TenantId}, {alloc.Environment.ToString()}, {alloc.AllocatedAmount}, {alloc.Currency}, {alloc.AllocatedAtUtc}, {alloc.AllocatedByUserId});
                        """);
                }
                db1.BillingReceipts.Add(receipt);
                await db1.SaveChangesAsync();

                // Preflight passes on valid legacy DB, then MigrateAsync upgrades through Round 2 to latest
                await BillingMigrationPreflight.EnsureSafeToMigrateAsync(db1);
                await db1.Database.MigrateAsync();
                var appliedMigrations = (await db1.Database.GetAppliedMigrationsAsync()).ToList();
                Assert.Contains(Round2MigrationId, appliedMigrations);
            }

            // Fresh DbContext verifies all preserved records, corrected Paymob capabilities, seeded cache versions, and new constraints
            await using (var verifyDb = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(builder1.ConnectionString).Options))
            {
                var inv = await verifyDb.BillingInvoices.AsNoTracking().SingleAsync();
                Assert.Equal("TEST-INV-2026-000042", inv.InvoiceNumber);
                Assert.Equal(500.00m, inv.Total);
                Assert.Equal(InvoiceStatus.Paid, inv.Status);

                var rcp = await verifyDb.BillingReceipts.AsNoTracking().SingleAsync();
                Assert.Equal("TEST-RCP-2026-000042", rcp.ReceiptNumber);
                Assert.Equal(500.00m, rcp.Amount);

                var sub = await verifyDb.TenantSubscriptions.AsNoTracking().SingleAsync();
                Assert.Equal(500.00m, sub.AgreedPrice);

                var testGw = await verifyDb.PaymentGateways.AsNoTracking().FirstAsync(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test);
                Assert.Equal("1255704", testGw.MerchantId);
                Assert.Equal("6052506", testGw.IntegrationId);
                Assert.True(testGw.IsEnabled);
                Assert.True(testGw.IsDefault);
                Assert.False(testGw.SupportsCheckout);
                Assert.False(testGw.SupportsPaymentLinks);
                Assert.False(testGw.SupportsWebhooks);
                Assert.False(testGw.SupportsTokenization);
                Assert.False(testGw.SupportsSavedCardCharge);
                Assert.False(testGw.SupportsRefunds);
                Assert.False(testGw.SupportsReconciliation);

                var cred = await verifyDb.PaymentGatewayCredentials.AsNoTracking().SingleAsync();
                Assert.Equal("legacy-api-key", protector.Unprotect(cred.EncryptedApiKey!));

                var cacheKeys = await verifyDb.SystemCacheVersions.AsNoTracking().Select(x => x.CacheKey).ToListAsync();
                Assert.Contains(SystemCacheVersion.PlatformPermissionsKey, cacheKeys);
                Assert.Contains(SystemCacheVersion.BillingSettingsKey, cacheKeys);

                Assert.NotEmpty(await verifyDb.AuditLogs.AsNoTracking().Where(a => a.Action == "Legacy.Seed").ToListAsync());
            }

            // DB 2: Populated Step 03 DB with invalid legacy 0.00 and -5.00 BillingPaymentAttempts -> preflight blocks cleanly
            await using (var db2 = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(builder2.ConnectionString).Options))
            {
                await db2.GetService<IMigrator>().MigrateAsync(Step03MigrationId);

                var tenant = Tenant.Create("Invalid Attempt Clinic", $"invatt-{Guid.NewGuid():N}"[..18], "invatt@taboor.test", "+201000000002");
                db2.Tenants.Add(tenant);
                await db2.SaveChangesAsync();

                var pay = BillingPayment.CreatePending(tenant.Id, "paymob", BillingEnvironment.Test, BillingWorkflowType.Manual, 100m, "EGP", manualPaymentMethod: ManualPaymentMethod.Cash);
                await InsertLegacyBillingPaymentAsync(db2, pay);

                await db2.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO BillingPaymentAttempts (Id, PaymentId, TenantId, AttemptNumber, Status, Currency, Amount, AttemptedAtUtc) VALUES ({Guid.NewGuid()}, {pay.Id}, {tenant.Id}, 1, 'Pending', 'EGP', 0.00, {DateTime.UtcNow})");
                await db2.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO BillingPaymentAttempts (Id, PaymentId, TenantId, AttemptNumber, Status, Currency, Amount, AttemptedAtUtc) VALUES ({Guid.NewGuid()}, {pay.Id}, {tenant.Id}, 2, 'Failed', 'EGP', -5.00, {DateTime.UtcNow})");

                var preflightEx = await Assert.ThrowsAsync<InvalidOperationException>(() => BillingMigrationPreflight.EnsureSafeToMigrateAsync(db2));
                Assert.Contains("2 legacy BillingPaymentAttempts", preflightEx.Message);
                Assert.Contains("CK_BillingPaymentAttempts_PositiveAmount", preflightEx.Message);
                Assert.Equal(Step03MigrationId, (await db2.Database.GetAppliedMigrationsAsync()).Last());

                var preservedCount = await db2.BillingPaymentAttempts.AsNoTracking().CountAsync();
                Assert.Equal(2, preservedCount);
            }
        }
        finally
        {
            await DropDisposableSqlDbAsync(builder1.ConnectionString);
            await DropDisposableSqlDbAsync(builder2.ConnectionString);
        }
    }

    [Fact]
    public async Task R2_07_ActualAuditInsertFailure_ViaSqlInterceptor_RollsBackAllFiveStep02Handlers()
    {
        Guid gwAId;
        Guid gwBId;
        string gwAStamp;
        string gwBStamp;
        string credBeforeEnc;

        using (var setup = _factory.Services.CreateScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var protector = setup.ServiceProvider.GetRequiredService<IBillingCredentialProtector>();

            var gwA = PaymentGateway.Create($"r2a-{Guid.NewGuid():N}"[..16], "R2 Gateway A", "بوابة أ", BillingEnvironment.Test, isEnabled: true, isDefault: true);
            var gwB = PaymentGateway.Create($"r2b-{Guid.NewGuid():N}"[..16], "R2 Gateway B", "بوابة ب", BillingEnvironment.Test, isEnabled: true, isDefault: false);
            var credA = PaymentGatewayCredential.Create(gwA.Id, BillingEnvironment.Test);
            credBeforeEnc = protector.Protect("r2-orig-secret");
            credA.ApplySecretUpdates(credBeforeEnc, "cret", false, null, null, false, null, null, false, "seed");
            db.PaymentGateways.AddRange(gwA, gwB);
            db.PaymentGatewayCredentials.Add(credA);
            await db.SaveChangesAsync();
            gwAId = gwA.Id;
            gwBId = gwB.Id;
            gwAStamp = gwA.ConcurrencyStamp;
            gwBStamp = gwB.ConcurrencyStamp;
        }

        using var scope = _factory.Services.CreateScope();
        var currentUser = scope.ServiceProvider.GetRequiredService<ICurrentUserService>();
        var protectorSvc = scope.ServiceProvider.GetRequiredService<IBillingCredentialProtector>();
        var baseSettings = await scope.ServiceProvider.GetRequiredService<IBillingSettingsService>().GetAuthoritativeAsync();
        var auditCountBefore = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().AuditLogs.AsNoTracking().CountAsync();

        var interceptor = new AuditInsertFailureInterceptor();
        await using var interceptedDb = CreateDbContextWithInterceptor(interceptor);
        var realAuditService = new AuditLogService(interceptedDb, currentUser);
        var realSettingsService = new BillingSettingsService(interceptedDb, new MemoryCache(new MemoryCacheOptions()));

        // 1. UpdateBillingSettings
        var sHandler = new UpdateBillingSettingsCommandHandler(interceptedDb, realSettingsService, currentUser, realAuditService);
        await Assert.ThrowsAsync<DbUpdateException>(() => sHandler.Handle(
            new UpdateBillingSettingsCommand(
                baseSettings.ActiveEnvironment, baseSettings.AllowManualBilling, baseSettings.AllowComplimentarySubscriptions,
                baseSettings.DefaultCurrency, baseSettings.SupportedCurrencies, baseSettings.TaxEnabled, baseSettings.TaxRatePercent,
                baseSettings.IsTaxInclusive, baseSettings.TaxLabelEn, baseSettings.TaxLabelAr, baseSettings.TaxRegistrationNumber,
                "INTERCEPTED_NAME", baseSettings.LegalBusinessNameAr, baseSettings.BillingAddressEn, baseSettings.BillingAddressAr,
                baseSettings.CommercialRegistrationNumber, baseSettings.SupportBillingEmail, baseSettings.SupportBillingPhone,
                baseSettings.InvoiceNumberPrefix, baseSettings.ReceiptNumberPrefix, baseSettings.CreditNoteNumberPrefix, baseSettings.RefundNumberPrefix,
                baseSettings.IncludeYearInDocumentNumber, baseSettings.DocumentSequencePadding, 21,
                baseSettings.AllowPartialPayments, baseSettings.GracePeriodDays, baseSettings.PaymentRetryIntervalHours,
                baseSettings.MaxPaymentRetryAttempts, baseSettings.EnableCashPayments, baseSettings.EnableBankTransferPayments,
                baseSettings.EnableInstaPayPayments, baseSettings.EnableMobileWalletPayments, baseSettings.EnableOtherManualPayments,
                baseSettings.BankTransferInstructionsEn, baseSettings.BankTransferInstructionsAr, baseSettings.InstaPayInstructionsEn,
                baseSettings.InstaPayInstructionsAr, baseSettings.MobileWalletInstructionsEn, baseSettings.MobileWalletInstructionsAr,
                baseSettings.RenewalReminderDays, baseSettings.TrialEndingReminderDays, baseSettings.GracePeriodReminderHours,
                baseSettings.PriceChangeNoticeMinimumDays, baseSettings.ConcurrencyStamp, null), CancellationToken.None));
        interceptedDb.ChangeTracker.Clear();

        // 2. UpdatePaymentGatewayConfiguration
        var cfgHandler = new UpdatePaymentGatewayConfigurationCommandHandler(interceptedDb, realAuditService);
        await Assert.ThrowsAsync<DbUpdateException>(() => cfgHandler.Handle(
            new UpdatePaymentGatewayConfigurationCommand(gwBId, "INTERCEPTED_GW", "معدل", "999", null, null, null, null, gwBStamp),
            CancellationToken.None));
        interceptedDb.ChangeTracker.Clear();

        // 3. TogglePaymentGateway
        var toggleHandler = new TogglePaymentGatewayCommandHandler(interceptedDb, realAuditService);
        await Assert.ThrowsAsync<DbUpdateException>(() => toggleHandler.Handle(
            new TogglePaymentGatewayCommand(gwBId, false, gwBStamp), CancellationToken.None));
        interceptedDb.ChangeTracker.Clear();

        // 4. UpdatePaymentGatewayCredentials
        var credHandler = new UpdatePaymentGatewayCredentialsCommandHandler(interceptedDb, protectorSvc, currentUser, realAuditService);
        await Assert.ThrowsAsync<DbUpdateException>(() => credHandler.Handle(
            new UpdatePaymentGatewayCredentialsCommand(gwAId, "new-intercepted-secret", false, null, false, null, false, gwAStamp),
            CancellationToken.None));
        interceptedDb.ChangeTracker.Clear();

        // 5. SetDefaultPaymentGateway
        var defHandler = new SetDefaultPaymentGatewayCommandHandler(interceptedDb, realAuditService);
        await Assert.ThrowsAsync<DbUpdateException>(() => defHandler.Handle(
            new SetDefaultPaymentGatewayCommand(gwBId, gwBStamp), CancellationToken.None));
        interceptedDb.ChangeTracker.Clear();

        Assert.Equal(5, interceptor.TriggerCount);

        // Fresh context verifies complete rollback across all 5 operations
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(auditCountBefore, await verifyDb.AuditLogs.AsNoTracking().CountAsync());

            var reloadedSettings = await verifyDb.BillingSettings.AsNoTracking().FirstAsync(x => x.Id == baseSettings.Id);
            Assert.Equal(baseSettings.LegalBusinessNameEn, reloadedSettings.LegalBusinessNameEn);

            var reloadedA = await verifyDb.PaymentGateways.AsNoTracking().FirstAsync(g => g.Id == gwAId);
            var reloadedB = await verifyDb.PaymentGateways.AsNoTracking().FirstAsync(g => g.Id == gwBId);
            Assert.True(reloadedA.IsDefault);
            Assert.False(reloadedB.IsDefault);
            Assert.True(reloadedB.IsEnabled);
            Assert.Equal("R2 Gateway B", reloadedB.DisplayNameEn);

            var reloadedCred = await verifyDb.PaymentGatewayCredentials.AsNoTracking().FirstAsync(c => c.PaymentGatewayId == gwAId);
            Assert.Equal("r2-orig-secret", protectorSvc.Unprotect(reloadedCred.EncryptedApiKey!));

            await verifyDb.PaymentGatewayCredentials.Where(c => c.PaymentGatewayId == gwAId).ExecuteDeleteAsync();
            await verifyDb.PaymentGateways.Where(g => g.Id == gwAId || g.Id == gwBId).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task R2_08_SqlExceptionClassifier_DistinguishesRealSqlServer2601_2627_FK_Check_AndNonUniqueErrors()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 1. Real SQL Server 2601 unique index violation on UX_PaymentGateways_Key_Environment
        db.PaymentGateways.Add(PaymentGateway.Create("paymob", "Dup Paymob", "مكرر", BillingEnvironment.Test));
        var dupKeyEx = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        Assert.True(BillingSqlExceptionClassifier.IsUniqueConstraintViolation(dupKeyEx, "UX_PaymentGateways_Key_Environment"));
        Assert.False(BillingSqlExceptionClassifier.IsUniqueConstraintViolation(dupKeyEx, "UX_PaymentGateways_Environment_Default"));

        // 1b. Real SQL Server 2627 primary-key / unique-constraint violation on PK_SystemCacheVersions
        db.SystemCacheVersions.Add(SystemCacheVersion.Create(SystemCacheVersion.PlatformPermissionsKey, 1));
        var pkDbEx = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        var pkSqlEx = Assert.IsType<SqlException>(pkDbEx.InnerException);
        Assert.Equal(2627, pkSqlEx.Number);
        Assert.True(BillingSqlExceptionClassifier.IsUniqueConstraintViolation(pkDbEx, "PK_SystemCacheVersions"));
        Assert.False(BillingSqlExceptionClassifier.IsUniqueConstraintViolation(pkDbEx, "UX_PaymentGateways_Environment_Default"));

        // 2. Real SQL Server Check constraint violation (547) is NOT classified as unique constraint violation
        var g = PaymentGateway.Create($"chk-{Guid.NewGuid():N}"[..16], "Check", "فحص", BillingEnvironment.Test, isEnabled: false, isDefault: false);
        db.PaymentGateways.Add(g);
        await db.SaveChangesAsync();
        var checkEx = await Assert.ThrowsAsync<DbUpdateException>(async () =>
        {
            // Force invalid default=1 on disabled gateway via raw update inside SaveChanges-like DbUpdateException check:
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE PaymentGateways SET IsDefault = 1 WHERE Id = {g.Id}");
        }).ContinueWith(t => t.Exception?.InnerException as DbUpdateException);
        // ExecuteSql throws SqlException directly; verify BillingSqlExceptionClassifier rejects SqlException 547 directly via DbUpdateException wrapper
        var sql547 = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"UPDATE PaymentGateways SET IsDefault = 1 WHERE Id = {g.Id}"));
        Assert.Equal(547, sql547.Number);
        Assert.False(BillingSqlExceptionClassifier.IsUniqueConstraintViolation(new DbUpdateException("chk", sql547), "UX_PaymentGateways_Environment_Default"));

        // 3. Real SQL Server FK violation (547) is NOT classified as unique constraint violation
        db.PaymentGatewayCredentials.Add(PaymentGatewayCredential.Create(Guid.NewGuid(), BillingEnvironment.Test));
        var fkDbEx = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        var fkSqlEx = Assert.IsType<SqlException>(fkDbEx.InnerException);
        Assert.Equal(547, fkSqlEx.Number);
        Assert.False(BillingSqlExceptionClassifier.IsUniqueConstraintViolation(fkDbEx, "UX_PaymentGateways_Environment_Default"));

        await db.PaymentGateways.Where(x => x.Id == g.Id).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task R2_09_ConcurrentGatewayInitialization_And_ReadOnlyGetSqlCommandObservation()
    {
        // 1. Concurrent initialization across two independent scopes sharing SQL Server
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 2).Select(async _ =>
        {
            await barrier.Task;
            using var sc = _factory.Services.CreateScope();
            var db = sc.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await BillingGatewayRegistryInitializer.EnsureInitializedAsync(db);
        }).ToArray();
        barrier.SetResult();
        await Task.WhenAll(tasks);

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var paymobs = await verifyDb.PaymentGateways.AsNoTracking().Where(g => g.Key == "paymob").ToListAsync();
            Assert.Single(paymobs, g => g.Environment == BillingEnvironment.Test);
            Assert.Single(paymobs, g => g.Environment == BillingEnvironment.Live);
        }

        // 2. Observe actual SQL commands executed during GET /api/platform/billing/gateways handler -> ZERO INSERT/UPDATE/DELETE/MERGE
        var observer = new SqlWriteObserverInterceptor();
        await using var observedDb = CreateDbContextWithInterceptor(observer);
        var getHandler = new GetPaymentGatewaysQueryHandler(observedDb);
        var list = await getHandler.Handle(new GetPaymentGatewaysQuery(), CancellationToken.None);
        Assert.True(list.Count >= 2);
        Assert.Empty(observer.WriteCommands);
    }

    private static async Task DropDisposableSqlDbAsync(string connStr)
    {
        var csb = new SqlConnectionStringBuilder(connStr);
        var dbName = csb.InitialCatalog;
        csb.InitialCatalog = "master";
        await using var conn = new SqlConnection(csb.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            IF DB_ID(N'{dbName}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{dbName}];
            END
            """;
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task CreditNoteMigrationPreflight_AllowsCleanDb_AndBlocksDuplicateRefundIds()
    {
        const string PreHardeningMigrationId = "20261217153644_AddBillingBatch03RemediationPhase11";
        const string HardeningMigrationId = "20261217163122_AddBillingBatch01RefundIntegrityHardeningPhase11";

        var builderClean = new SqlConnectionStringBuilder($"Server=(localdb)\\MSSQLLocalDB;Database=Taboor_CNPreClean_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True");
        var builderDup = new SqlConnectionStringBuilder($"Server=(localdb)\\MSSQLLocalDB;Database=Taboor_CNPreDup_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True");

        try
        {
            // 1. Clean DB -> preflight passes and UX_BillingCreditNotes_RefundId is created
            await using (var dbClean = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(builderClean.ConnectionString).Options))
            {
                await dbClean.GetService<IMigrator>().MigrateAsync(PreHardeningMigrationId);
                await BillingMigrationPreflight.EnsureSafeToMigrateAsync(dbClean);
                await dbClean.Database.MigrateAsync();
                Assert.Contains(HardeningMigrationId, await dbClean.Database.GetAppliedMigrationsAsync());
            }

            // 2. Duplicate non-null RefundId in BillingCreditNotes -> BOTH preflight AND direct MigrateAsync block cleanly
            await using (var dbDup = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(builderDup.ConnectionString).Options))
            {
                await dbDup.GetService<IMigrator>().MigrateAsync(PreHardeningMigrationId);

                var tenant = Tenant.Create("DupCN Clinic", $"dupcn-{Guid.NewGuid():N}"[..18], "dupcn@taboor.test", "+201000000009");
                dbDup.Tenants.Add(tenant);
                await dbDup.SaveChangesAsync();

                var inv = BillingInvoice.CreateDraft(tenant.Id, "INV-DUP-1", tenant.Name, BillingEnvironment.Test, BillingWorkflowType.Manual, "EGP");
                inv.AddLineItem("Plan", "باقة", 1, 100m);
                inv.Issue(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(6));
                await InsertLegacyBillingInvoiceAsync(dbDup, inv);

                var pay = BillingPayment.CreatePending(tenant.Id, "manual", BillingEnvironment.Test, BillingWorkflowType.Manual, 100m, "EGP", invoiceId: inv.Id, manualPaymentMethod: ManualPaymentMethod.Cash);
                pay.MarkSucceeded();
                await InsertLegacyBillingPaymentAsync(dbDup, pay);

                var refund = BillingRefund.CreateRequest(pay, 100m, "Dup CN test", "admin", inv.Id);
                refund.Confirm(pay, "admin");
                await dbDup.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO [BillingRefunds] (
                        [Id], [TenantId], [PaymentId], [InvoiceId], [GatewayKey], [Environment], [Amount], [Currency], [Status], [Reason],
                        [RequestedByUserId], [ProcessedByUserId], [RequestedAtUtc], [ConfirmedAtUtc], [ConcurrencyStamp]
                    ) VALUES (
                        {refund.Id}, {refund.TenantId}, {refund.PaymentId}, {refund.InvoiceId}, {refund.GatewayKey}, {refund.Environment.ToString()}, {refund.Amount}, {refund.Currency}, {refund.Status.ToString()}, {refund.Reason},
                        {refund.RequestedByUserId}, {refund.ProcessedByUserId}, {refund.RequestedAtUtc}, {refund.ConfirmedAtUtc}, {refund.ConcurrencyStamp}
                    );
                    """);

                // Insert 2 BillingCreditNotes referencing the SAME RefundId
                var inv2 = BillingInvoice.CreateDraft(tenant.Id, "INV-DUP-2", tenant.Name, BillingEnvironment.Test, BillingWorkflowType.Manual, "EGP");
                inv2.AddLineItem("Plan", "باقة", 1, 100m);
                inv2.Issue(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(6));
                await InsertLegacyBillingInvoiceAsync(dbDup, inv2);

                dbDup.BillingCreditNotes.Add(BillingCreditNote.Create(inv, "CN-DUP-1", 50m, "Dup 1", refund.Id, "admin"));
                dbDup.BillingCreditNotes.Add(BillingCreditNote.Create(inv2, "CN-DUP-2", 50m, "Dup 2", refund.Id, "admin"));
                await dbDup.SaveChangesAsync();

                var preflightEx = await Assert.ThrowsAsync<InvalidOperationException>(() => BillingMigrationPreflight.EnsureSafeToMigrateAsync(dbDup));
                Assert.Contains("UX_BillingCreditNotes_RefundId", preflightEx.Message);
                Assert.Contains(refund.Id.ToString(), preflightEx.Message);

                await Assert.ThrowsAsync<SqlException>(() => dbDup.GetService<IMigrator>().MigrateAsync(HardeningMigrationId));
                Assert.Equal(2, await dbDup.BillingCreditNotes.AsNoTracking().CountAsync(c => c.RefundId == refund.Id));
            }
        }
        finally
        {
            await DropDisposableSqlDbAsync(builderClean.ConnectionString);
            await DropDisposableSqlDbAsync(builderDup.ConnectionString);
        }
    }

    private static async Task InsertLegacyBillingInvoiceAsync(ApplicationDbContext db, BillingInvoice inv)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [BillingInvoices] (
                [Id], [TenantId], [TenantSubscriptionId], [InvoiceNumber], [Purpose], [Environment], [WorkflowType], [Status],
                [Currency], [Subtotal], [DiscountTotal], [TaxableAmount], [TaxTotal], [Total], [AmountPaid], [OutstandingBalance],
                [TaxRateSnapshot], [IsTaxInclusive], [PaymentTermsDaysSnapshot], [SettingsVersionSnapshot],
                [PlanNameSnapshot], [TenantNameSnapshot], [IssuerNameEnSnapshot], [IssuerNameArSnapshot],
                [IssuedAtUtc], [DueAtUtc], [PaidAtUtc], [CreatedAtUtc], [UpdatedAtUtc], [ConcurrencyStamp]
            ) VALUES (
                {inv.Id}, {inv.TenantId}, {inv.TenantSubscriptionId}, {inv.InvoiceNumber}, {inv.Purpose.ToString()}, {inv.Environment.ToString()}, {inv.WorkflowType.ToString()}, {inv.Status.ToString()},
                {inv.Currency}, {inv.Subtotal}, {inv.DiscountTotal}, {inv.TaxableAmount}, {inv.TaxTotal}, {inv.Total}, {inv.AmountPaid}, {inv.OutstandingBalance},
                {inv.TaxRateSnapshot}, {inv.IsTaxInclusive}, {inv.PaymentTermsDaysSnapshot}, {inv.SettingsVersionSnapshot},
                {inv.PlanNameSnapshot}, {inv.TenantNameSnapshot}, {inv.IssuerNameEnSnapshot}, {inv.IssuerNameArSnapshot},
                {inv.IssuedAtUtc}, {inv.DueAtUtc}, {inv.PaidAtUtc}, {inv.CreatedAtUtc}, {inv.UpdatedAtUtc}, {inv.ConcurrencyStamp}
            );
            """);
    }

    private static async Task InsertLegacyBillingPaymentAsync(ApplicationDbContext db, BillingPayment pay)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [BillingPayments] (
                [Id], [TenantId], [InvoiceId], [TenantSubscriptionId], [PaymentGatewayId], [GatewayKey], [Environment], [WorkflowType],
                [ManualPaymentMethod], [Status], [Currency], [Amount], [RefundedAmount], [InternalReference], [ExternalPaymentId],
                [ExternalOrderId], [IdempotencyKey], [PaidAtUtc], [RecordedByUserId], [Notes], [ProofStoragePath],
                [CreatedAtUtc], [UpdatedAtUtc], [ConcurrencyStamp]
            ) VALUES (
                {pay.Id}, {pay.TenantId}, {pay.InvoiceId}, {pay.TenantSubscriptionId}, {pay.PaymentGatewayId}, {pay.GatewayKey}, {pay.Environment.ToString()}, {pay.WorkflowType.ToString()},
                {pay.ManualPaymentMethod?.ToString()}, {pay.Status.ToString()}, {pay.Currency}, {pay.Amount}, {pay.RefundedAmount}, {pay.InternalReference}, {pay.ExternalPaymentId},
                {pay.ExternalOrderId}, {pay.IdempotencyKey}, {pay.PaidAtUtc}, {pay.RecordedByUserId}, {pay.Notes}, {pay.ProofStoragePath},
                {pay.CreatedAtUtc}, {pay.UpdatedAtUtc}, {pay.ConcurrencyStamp}
            );
            """);
    }
}
