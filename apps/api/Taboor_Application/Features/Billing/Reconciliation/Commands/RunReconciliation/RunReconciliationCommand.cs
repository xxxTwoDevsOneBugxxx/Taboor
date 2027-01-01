using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Reconciliation.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Reconciliation.Commands.RunReconciliation;

public sealed record RunReconciliationCommand(
    DateTime? PeriodStartUtc = null,
    DateTime? PeriodEndUtc = null,
    string? ProviderKey = null,
    int PageSize = 100,
    Guid? AfterPaymentId = null,
    string? Currency = null,
    BillingEnvironment? Environment = null) : IRequest<ReconciliationRunDto>;

public sealed class RunReconciliationCommandHandler(
    IApplicationDbContext context,
    IPaymentGatewayRegistry gatewayRegistry,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<RunReconciliationCommand, ReconciliationRunDto>
{
    public async Task<ReconciliationRunDto> Handle(RunReconciliationCommand request, CancellationToken ct)
    {
        // R-01: Validate explicit environment strictly BEFORE any initialization-capable settings load.
        if (request.Environment.HasValue && !Enum.IsDefined(request.Environment.Value))
        {
            throw AppException.Validation("Environment must be either Test or Live.");
        }

        var persistedEnv = await context.BillingSettings
                .AsNoTracking()
                .Select(s => (BillingEnvironment?)s.ActiveEnvironment)
                .FirstOrDefaultAsync(ct);

        if (!persistedEnv.HasValue)
        {
            throw AppException.Conflict(
                "Billing settings are not initialized. Reconciliation cannot run until billing settings exist.");
        }

        if (!Enum.IsDefined(persistedEnv.Value))
        {
            throw AppException.Conflict("The active billing environment is invalid.");
        }

        if (request.Environment.HasValue && request.Environment.Value != persistedEnv.Value)
        {
            throw AppException.Conflict(
                $"Reconciliation environment mismatch: requested '{request.Environment.Value}' while active billing environment is '{persistedEnv.Value}'.");
        }

        // Bind the complete run to the environment validated by this single read.
        var env = persistedEnv.Value;
        var endUtc = request.PeriodEndUtc ?? DateTime.UtcNow;
        var startUtc = request.PeriodStartUtc ?? endUtc.AddDays(-7);
        var providerKey = string.IsNullOrWhiteSpace(request.ProviderKey) ? "paymob" : request.ProviderKey.Trim().ToLowerInvariant();
        var pageSize = Math.Clamp(request.PageSize, 1, 500);
        var normalizedCurrency = string.IsNullOrWhiteSpace(request.Currency) ? null : BillingMoney.NormalizeCurrency(request.Currency);

        var query = context.BillingPayments
            .AsNoTracking()
            .Where(p => p.Environment == env
                && p.WorkflowType != BillingWorkflowType.Manual
                && p.GatewayKey == providerKey
                && p.CreatedAtUtc >= startUtc
                && p.CreatedAtUtc <= endUtc);

        if (normalizedCurrency is not null)
            query = query.Where(p => p.Currency == normalizedCurrency);

        if (request.AfterPaymentId.HasValue)
            query = query.Where(p => p.Id.CompareTo(request.AfterPaymentId.Value) > 0);

        var pageRows = await query
            .OrderBy(p => p.Id)
            .Take(pageSize + 1)
            .ToListAsync(ct);

        var hasMore = pageRows.Count > pageSize;
        var payments = hasMore ? pageRows.Take(pageSize).ToList() : pageRows;
        Guid? nextCursor = hasMore && payments.Count > 0 ? payments[^1].Id : null;

        var openDiscrepancies = await context.ReconciliationDiscrepancies
            .AsNoTracking()
            .Where(d => d.Status == ReconciliationDiscrepancyStatus.Open && d.Environment == env)
            .Select(d => new { d.PaymentId, d.DiscrepancyType })
            .ToListAsync(ct);

        var run = ReconciliationRun.Start(env, providerKey, startUtc, endUtc, currentUserService.UserId);
        var provider = gatewayRegistry.GetProvider(providerKey);

        foreach (var p in payments)
        {
            if (p.Status is PaymentStatus.Unknown or PaymentStatus.Pending)
            {
                if (!string.IsNullOrWhiteSpace(p.ExternalPaymentId) && provider is not null)
                {
                    var verified = await provider.VerifyTransactionAsync(p.ExternalPaymentId, env, ct);
                    if (verified.Outcome == PaymentAttemptStatus.Succeeded && verified.VerifiedAmount.HasValue && verified.VerifiedAmount.Value != p.Amount)
                    {
                        AddIfNotOpen(run, openDiscrepancies, p.TenantId, p.Id, p.ExternalPaymentId,
                            ReconciliationDiscrepancyType.AmountMismatch, p.Amount, verified.VerifiedAmount, p.Currency,
                            $"Provider verified amount {verified.VerifiedAmount:0.00} differs from internal {p.Amount:0.00}.");
                    }
                    else if (verified.Outcome == PaymentAttemptStatus.Succeeded)
                    {
                        AddIfNotOpen(run, openDiscrepancies, p.TenantId, p.Id, p.ExternalPaymentId,
                            ReconciliationDiscrepancyType.MissingWebhook, p.Amount, verified.VerifiedAmount, p.Currency,
                            "Provider reports Succeeded while internal payment remains Pending/Unknown.");
                    }
                    else if (verified.Outcome == PaymentAttemptStatus.Unknown)
                    {
                        AddIfNotOpen(run, openDiscrepancies, p.TenantId, p.Id, p.ExternalPaymentId,
                            ReconciliationDiscrepancyType.UnknownOutcome, p.Amount, null, p.Currency,
                            "Payment outcome remains Unknown after provider verification.");
                    }
                }
                else
                {
                    AddIfNotOpen(run, openDiscrepancies, p.TenantId, p.Id, p.ExternalPaymentId,
                        ReconciliationDiscrepancyType.UnknownOutcome, p.Amount, null, p.Currency,
                        $"Online payment in '{p.Status}' status without confirmed outcome.");
                }
            }
        }

        run.Complete(payments.Count, run.Discrepancies.Count);
        context.ReconciliationRuns.Add(run);
        foreach (var d in run.Discrepancies)
            context.ReconciliationDiscrepancies.Add(d);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingReconciliationRun,
                EntityType: "ReconciliationRun",
                EntityId: run.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["ProviderKey"] = run.ProviderKey,
                    ["Environment"] = run.Environment.ToString(),
                    ["TotalChecked"] = run.TotalChecked,
                    ["DiscrepanciesFound"] = run.DiscrepanciesFound
                },
                EventKey: HistoryEventKeys.BillingReconciliationRun,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: $"{run.ProviderKey} ({run.DiscrepanciesFound} issues)",
                Scope: HistoryScope.Platform),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);

        return new ReconciliationRunDto(
            run.Id, run.Environment, run.ProviderKey, run.PeriodStartUtc, run.PeriodEndUtc,
            run.TotalChecked, run.DiscrepanciesFound, run.StartedAtUtc, run.CompletedAtUtc,
            run.Discrepancies.Select(d => new ReconciliationDiscrepancyDto(
                d.Id, d.TenantId, d.PaymentId, d.Environment, d.ProviderKey, d.ExternalTransactionId,
                d.DiscrepancyType, d.Status, d.ExpectedAmount, d.ObservedAmount, d.Currency,
                d.Summary, d.ResolutionNotes, d.CreatedAtUtc, d.ResolvedAtUtc)).ToList(),
            HasMore: hasMore,
            NextCursorPaymentId: nextCursor,
            ProviderListingSupported: false);
    }

    private static void AddIfNotOpen(
        ReconciliationRun run,
        IEnumerable<dynamic> openList,
        Guid tenantId,
        Guid paymentId,
        string? externalTxId,
        ReconciliationDiscrepancyType type,
        decimal? expected,
        decimal? observed,
        string? currency,
        string summary)
    {
        if (openList.Any(o => o.PaymentId == paymentId && o.DiscrepancyType == type))
            return;

        run.AddDiscrepancy(tenantId, paymentId, externalTxId, type, expected, observed, currency, summary);
    }
}
