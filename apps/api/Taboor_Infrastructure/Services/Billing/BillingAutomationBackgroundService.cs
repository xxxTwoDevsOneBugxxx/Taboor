using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Subscriptions.Common;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Infrastructure.Services.Billing;

/// <summary>
/// MonsterASP/IIS-safe durable billing automation worker.
/// Uses sp_getapplock, startup catch-up, stale-lock recovery, and PD-13 null-retry protection.
/// </summary>
public sealed class BillingAutomationBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<BillingAutomationBackgroundService> logger) : BackgroundService
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan StaleLeaseThreshold = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RunSweepOnceAsync(stoppingToken);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Initial billing automation catch-up sweep failed.");
        }

        using var timer = new PeriodicTimer(SweepInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunSweepOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Billing automation sweep failed.");
            }
        }
    }

    public async Task<int> RunSweepOnceAsync(CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var settingsService = scope.ServiceProvider.GetRequiredService<IBillingSettingsService>();

        var dbContext = context as DbContext;
        if (dbContext is null || !dbContext.Database.IsSqlServer())
            return 0;

        await using var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var lockAcquired = await TryAcquireAppLockAsync(dbContext, ct);
        if (!lockAcquired)
        {
            await tx.RollbackAsync(ct);
            return 0;
        }

        var nowUtc = DateTime.UtcNow;

        // 1. Recover interrupted Running jobs after IIS app-pool recycle.
        var staleThreshold = nowUtc - StaleLeaseThreshold;
        var staleJobs = await context.BillingScheduledJobs
            .Where(j => j.Status == BillingJobStatus.Running && j.LockedAtUtc <= staleThreshold)
            .Take(25)
            .ToListAsync(ct);

        foreach (var stale in staleJobs)
            stale.RequeueForRetry(nowUtc);

        // 2. Process due Scheduled / Pending jobs in bounded batch.
        var dueJobs = await context.BillingScheduledJobs
            .Where(j => (j.Status == BillingJobStatus.Scheduled || j.Status == BillingJobStatus.Pending)
                && j.ScheduledForUtc <= nowUtc)
            .OrderBy(j => j.ScheduledForUtc)
            .Take(25)
            .ToListAsync(ct);

        var settings = await settingsService.GetAuthoritativeAsync(ct);
        var processed = 0;

        foreach (var job in dueJobs)
        {
            job.MarkRunning(Environment.MachineName);
            try
            {
                switch (job.JobType)
                {
                    case BillingJobType.PaymentRetry:
                        if (!settings.MaxPaymentRetryAttempts.HasValue)
                        {
                            job.MarkFailed("Automated payment retry skipped: MaxPaymentRetryAttempts is unconfigured (PD-13).");
                        }
                        else
                        {
                            var hasSavedCardSupport = await context.PaymentGateways
                                .AsNoTracking()
                                .AnyAsync(g => g.Environment == settings.ActiveEnvironment
                                    && g.IsEnabled
                                    && g.SupportsSavedCardCharge, ct);

                            if (!hasSavedCardSupport)
                            {
                                job.MarkFailed("Automated payment retry blocked: no enabled payment gateway supports verified saved-card recurring charges.");
                            }
                            else if (!job.TargetEntityId.HasValue)
                            {
                                job.MarkFailed("Automated payment retry skipped: missing target invoice or subscription ID.");
                            }
                            else
                            {
                                var hasUnknownOutcome = await context.BillingPayments
                                    .AsNoTracking()
                                    .AnyAsync(p => (p.InvoiceId == job.TargetEntityId.Value || p.TenantSubscriptionId == job.TargetEntityId.Value)
                                        && p.Environment == settings.ActiveEnvironment
                                        && p.Status == PaymentStatus.Unknown, ct);

                                if (hasUnknownOutcome)
                                {
                                    job.MarkFailed("Automated payment retry blocked: unresolved payment with Unknown gateway outcome exists.");
                                }
                                else
                                {
                                    var hasActiveConsent = await context.SubscriptionBillingConsents
                                        .AsNoTracking()
                                        .AnyAsync(c => c.TenantId == job.TenantId
                                            && c.IsConsented
                                            && c.RevokedAtUtc == null, ct);

                                    var hasActiveMethod = await context.TenantPaymentMethods
                                        .AsNoTracking()
                                        .AnyAsync(pm => pm.TenantId == job.TenantId
                                            && pm.Environment == settings.ActiveEnvironment
                                            && pm.IsActive
                                            && pm.RemovedAtUtc == null, ct);

                                    if (!hasActiveConsent || !hasActiveMethod)
                                    {
                                        job.MarkFailed("Automated payment retry blocked: tenant lacks active saved payment method or billing consent.");
                                    }
                                    else
                                    {
                                        // Real off-session charge execution requires a verified saved-card charge provider adapter.
                                        job.MarkFailed("Automated payment retry deferred: no verified saved-card charge provider adapter is active.");
                                    }
                                }
                            }
                        }
                        break;

                    case BillingJobType.GracePeriodExpiration:
                        if (job.TargetEntityId.HasValue)
                        {
                            var sub = await context.TenantSubscriptions
                                .FirstOrDefaultAsync(s => s.Id == job.TargetEntityId.Value, ct);
                            if (sub is not null && sub.Status == SubscriptionStatus.PastDue &&
                                (!sub.GracePeriodEndsAtUtc.HasValue || sub.GracePeriodEndsAtUtc.Value <= nowUtc))
                            {
                                var hist = sub.Expire("billing-automation");
                                context.TenantSubscriptionTermHistories.Add(hist);
                            }
                        }
                        job.MarkCompleted();
                        break;

                    case BillingJobType.ScheduledPlanChangeExecution:
                        if (job.TargetEntityId.HasValue)
                        {
                            var change = await context.ScheduledPlanChanges
                                .FirstOrDefaultAsync(c => c.Id == job.TargetEntityId.Value, ct);
                            if (change is not null && change.Status == ScheduledPlanChangeStatus.Pending && change.EffectiveAtUtc <= nowUtc)
                            {
                                var sub = await context.TenantSubscriptions.FirstOrDefaultAsync(s => s.Id == change.TenantSubscriptionId, ct);
                                var targetPlan = await context.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == change.TargetPlanId && p.IsActive, ct);
                                var targetPrice = change.TargetPlanPriceId.HasValue
                                    ? await context.PlanPrices.AsNoTracking().FirstOrDefaultAsync(pp => pp.Id == change.TargetPlanPriceId.Value && pp.IsActive, ct)
                                    : null;
                                if (sub is not null && targetPlan is not null && targetPrice is not null)
                                {
                                    var elig = await SubscriptionPlanChangeEvaluator.EvaluateAsync(context, sub, targetPlan, targetPrice, ct);
                                    if (!elig.IsEligible)
                                    {
                                        job.MarkFailed("Scheduled downgrade blocked by active quota usage.");
                                        break;
                                    }
                                    var hist = sub.ApplyPaidUpgrade(
                                        targetPlan.Id, targetPrice.Id, targetPlan.Name,
                                        targetPrice.BillingCycle, targetPrice.Amount, targetPrice.Currency,
                                        targetPlan.GetLimits(), nowUtc, "billing-automation");
                                    context.TenantSubscriptionTermHistories.Add(hist);
                                    change.MarkExecuted();
                                }
                            }
                        }
                        job.MarkCompleted();
                        break;

                    default:
                        job.MarkCompleted();
                        break;
                }

                processed++;
            }
            catch (Exception ex)
            {
                job.MarkFailed(ex.Message);
            }
        }

        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return processed;
    }

    private static async Task<bool> TryAcquireAppLockAsync(DbContext dbContext, CancellationToken ct)
    {
        var conn = dbContext.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
            await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = dbContext.Database.CurrentTransaction?.GetDbTransaction();
        cmd.CommandText = """
            DECLARE @res INT;
            EXEC @res = sp_getapplock @Resource = N'Taboor_BillingAutomationSweep', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 0;
            SELECT @res;
            """;
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is int code && code >= 0;
    }
}
