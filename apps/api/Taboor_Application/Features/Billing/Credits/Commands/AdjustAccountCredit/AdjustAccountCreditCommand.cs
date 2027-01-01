using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Credits.DTOs;
using Taboor_Application.Features.Billing.Credits.Queries.GetTenantAccountCredits;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Credits.Commands.AdjustAccountCredit;

public sealed record AdjustAccountCreditCommand(
    Guid TenantId,
    decimal Amount,
    AccountCreditSourceType SourceType,
    string Reason,
    string? Currency = null,
    string? IdempotencyKey = null) : IRequest<TenantAccountCreditSummaryDto>;

public sealed class AdjustAccountCreditValidator : AbstractValidator<AdjustAccountCreditCommand>
{
    public AdjustAccountCreditValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.Amount).NotEqual(0);
        RuleFor(x => x.SourceType).IsInEnum();
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(5).MaximumLength(500);
        RuleFor(x => x.IdempotencyKey).MaximumLength(128);
    }
}

public sealed class AdjustAccountCreditCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    ISender sender)
    : IRequestHandler<AdjustAccountCreditCommand, TenantAccountCreditSummaryDto>
{
    public async Task<TenantAccountCreditSummaryDto> Handle(AdjustAccountCreditCommand request, CancellationToken ct)
    {
        if (request.SourceType == AccountCreditSourceType.InvoiceApplication)
            throw AppException.Validation(new Dictionary<string, string[]> { ["sourceType"] = ["Use apply-credits endpoint for invoice applications."] });

        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var env = settings.ActiveEnvironment;
        var currency = BillingMoney.NormalizeCurrency(request.Currency ?? settings.DefaultCurrency);

        await using var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var tenantExists = await context.Tenants.AsNoTracking().AnyAsync(t => t.Id == request.TenantId, ct);
        if (!tenantExists)
            throw AppException.NotFound("Tenant was not found.");

        // Use the same tenant-first lock order as payment confirmation before creating a balance row.
        await context.Tenants.Where(t => t.Id == request.TenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);

        var balance = await context.TenantAccountCreditBalances
            .FirstOrDefaultAsync(b => b.TenantId == request.TenantId && b.Environment == env && b.Currency == currency, ct);

        if (balance is null)
        {
            balance = TenantAccountCreditBalance.Create(request.TenantId, env, currency);
            context.TenantAccountCreditBalances.Add(balance);
            await context.SaveChangesAsync(ct);
        }

        await BillingLockHelper.LockAccountCreditBalanceAsync(context, balance.Id, ct);
        balance = await context.TenantAccountCreditBalances.FirstAsync(b => b.Id == balance.Id, ct);

        var trimmedIdempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? null
            : request.IdempotencyKey.Trim();
        var fingerprint = trimmedIdempotencyKey is null
            ? null
            : BillingEntitlementTerminationHelper.ComputeRequestFingerprint(
                request.TenantId, request.Amount, request.SourceType, request.Reason, currency, env);

        if (trimmedIdempotencyKey is not null)
        {
            var existingEntry = await context.TenantAccountCreditLedgerEntries
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.AccountCreditBalanceId == balance.Id
                    && e.IdempotencyKey == trimmedIdempotencyKey, ct);
            if (existingEntry is not null)
            {
                if (!BillingEntitlementTerminationHelper.MatchesRequestFingerprint(
                        existingEntry.RequestFingerprint,
                        request.TenantId, request.Amount, request.SourceType, request.Reason, currency, env))
                {
                    throw AppException.Conflict("Idempotency key was already used with different credit adjustment parameters.");
                }

                if (!BillingEntitlementTerminationHelper.IsV2RequestFingerprint(existingEntry.RequestFingerprint))
                {
                    var sameFields = existingEntry.TenantId == request.TenantId
                        && existingEntry.AmountDelta == BillingMoney.Round(request.Amount)
                        && existingEntry.SourceType == request.SourceType
                        && string.Equals(existingEntry.Reason, request.Reason.Trim(), StringComparison.Ordinal)
                        && string.Equals(existingEntry.Currency, currency, StringComparison.OrdinalIgnoreCase)
                        && existingEntry.Environment == env;

                    if (!sameFields)
                    {
                        throw AppException.Conflict(
                            "Legacy idempotency fingerprint mismatch; manual reconciliation required.");
                    }
                }

                await tx.CommitAsync(ct);
                return await sender.Send(new GetTenantAccountCreditsQuery(request.TenantId, env, currency), ct);
            }
        }

        if (request.Amount < 0m && Math.Abs(request.Amount) > balance.Balance)
            throw AppException.Conflict("Negative credit adjustment cannot reduce balance below zero.");

        var entry = request.Amount > 0m
            ? balance.Credit(
                request.Amount,
                request.SourceType,
                request.Reason,
                currentUserService.UserId,
                idempotencyKey: trimmedIdempotencyKey,
                requestFingerprint: fingerprint)
            : balance.DebitAdjustment(
                Math.Abs(request.Amount),
                request.SourceType,
                request.Reason,
                currentUserService.UserId,
                idempotencyKey: trimmedIdempotencyKey,
                requestFingerprint: fingerprint);
        context.TenantAccountCreditLedgerEntries.Add(entry);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingAccountCreditAdjusted,
                EntityType: "TenantAccountCreditBalance",
                EntityId: balance.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["Amount"] = entry.AmountDelta,
                    ["BalanceAfter"] = balance.Balance,
                    ["Currency"] = currency,
                    ["Environment"] = env.ToString(),
                    ["SourceType"] = request.SourceType.ToString(),
                    ["Reason"] = request.Reason.Trim()
                },
                EventKey: HistoryEventKeys.BillingAccountCreditAdjusted,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: $"{currency} {balance.Balance:0.00}",
                Scope: HistoryScope.Platform,
                TenantId: request.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await sender.Send(new GetTenantAccountCreditsQuery(request.TenantId, env, currency), ct);
    }
}
