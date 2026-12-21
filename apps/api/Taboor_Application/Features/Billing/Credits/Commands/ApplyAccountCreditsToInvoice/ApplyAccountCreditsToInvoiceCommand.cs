using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoiceById;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Credits.Commands.ApplyAccountCreditsToInvoice;

public sealed record ApplyAccountCreditsToInvoiceCommand(
    Guid InvoiceId,
    decimal? MaxAmountToApply = null,
    string? IdempotencyKey = null) : IRequest<BillingInvoiceDetailDto>;

public sealed class ApplyAccountCreditsToInvoiceCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    ISender sender)
    : IRequestHandler<ApplyAccountCreditsToInvoiceCommand, BillingInvoiceDetailDto>
{
    public async Task<BillingInvoiceDetailDto> Handle(ApplyAccountCreditsToInvoiceCommand request, CancellationToken ct)
    {
        await using var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var invoiceMeta = await context.BillingInvoices
            .AsNoTracking()
            .Where(i => i.Id == request.InvoiceId)
            .Select(i => new { i.TenantId, i.Environment, i.Currency, i.TenantSubscriptionId })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        await context.Tenants
            .Where(t => t.Id == invoiceMeta.TenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);
        if (invoiceMeta.TenantSubscriptionId.HasValue)
        {
            await BillingLockHelper.LockSubscriptionAsync(context, invoiceMeta.TenantSubscriptionId.Value, ct);
        }
        await BillingLockHelper.LockInvoiceAsync(context, request.InvoiceId, ct);

        var balanceId = await context.TenantAccountCreditBalances
            .AsNoTracking()
            .Where(b => b.TenantId == invoiceMeta.TenantId
                && b.Environment == invoiceMeta.Environment
                && b.Currency == invoiceMeta.Currency)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);

        if (!balanceId.HasValue)
            throw AppException.Conflict("Tenant has no account credit balance in this currency and environment.");

        await BillingLockHelper.LockAccountCreditBalanceAsync(context, balanceId.Value, ct);

        var invoice = await context.BillingInvoices.FirstAsync(i => i.Id == request.InvoiceId, ct);
        var balance = await context.TenantAccountCreditBalances.FirstAsync(b => b.Id == balanceId.Value, ct);

        var trimmedIdempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? null
            : request.IdempotencyKey.Trim();
        var fingerprint = trimmedIdempotencyKey is null
            ? null
            : BillingEntitlementTerminationHelper.ComputeRequestFingerprint(
                request.InvoiceId, request.MaxAmountToApply);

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
                        request.InvoiceId, request.MaxAmountToApply))
                {
                    throw AppException.Conflict("Idempotency key was already used with different credit application parameters.");
                }

                if (!BillingEntitlementTerminationHelper.IsV2RequestFingerprint(existingEntry.RequestFingerprint))
                {
                    var sameInvoice = existingEntry.ReferenceId == request.InvoiceId
                        && existingEntry.SourceType == AccountCreditSourceType.InvoiceApplication;
                    var maxCapVerifiable = !request.MaxAmountToApply.HasValue
                        || Math.Abs(existingEntry.AmountDelta) == BillingMoney.Round(request.MaxAmountToApply.Value);

                    if (!sameInvoice || !maxCapVerifiable)
                    {
                        throw AppException.Conflict(
                            "Legacy idempotency fingerprint equivalence cannot be established; manual reconciliation required.");
                    }
                }

                await tx.CommitAsync(ct);
                return await sender.Send(new GetBillingInvoiceByIdQuery(request.InvoiceId), ct);
            }
        }

        if (invoice.Status is not (InvoiceStatus.Unpaid or InvoiceStatus.PartiallyPaid or InvoiceStatus.Overdue))
            throw AppException.Conflict($"Cannot apply credits to an invoice in '{invoice.Status}' status.");

        if (balance.Balance <= 0m)
            throw AppException.Conflict("Available account credit balance is zero.");

        var cap = request.MaxAmountToApply.HasValue
            ? BillingMoney.RequirePositive(request.MaxAmountToApply.Value, nameof(request.MaxAmountToApply))
            : invoice.OutstandingBalance;

        var applyAmount = BillingMoney.Round(Math.Min(balance.Balance, Math.Min(invoice.OutstandingBalance, cap)));
        if (applyAmount <= 0m)
            throw AppException.Conflict("No applicable credit amount available.");

        var entry = balance.DebitForInvoice(
            invoice,
            applyAmount,
            $"Applied to invoice {invoice.InvoiceNumber}",
            currentUserService.UserId,
            trimmedIdempotencyKey,
            fingerprint);
        context.TenantAccountCreditLedgerEntries.Add(entry);

        // Internal credit application settles invoice balance without creating an external cash BillingPayment.
        invoice.ApplyAllocation(applyAmount, DateTime.UtcNow);
        EntitlementBindingResult? bindingResult = null;
        if (invoice.Status == InvoiceStatus.Paid && invoice.TenantSubscriptionId.HasValue)
        {
            bindingResult = await BillingEntitlementTerminationHelper.BindSubscriptionEntitlementOnInvoicePaidAsync(
                context,
                invoice,
                currentUserService.UserId,
                ct,
                paymentId: null,
                providerKey: "account-credit");
        }

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingAccountCreditApplied,
                EntityType: "TenantAccountCreditBalance",
                EntityId: balance.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["InvoiceNumber"] = invoice.InvoiceNumber,
                    ["AppliedAmount"] = applyAmount,
                    ["RemainingCreditBalance"] = balance.Balance,
                    ["InvoiceOutstandingBalance"] = invoice.OutstandingBalance,
                    ["EntitlementBound"] = bindingResult?.Bound ?? false,
                    ["EntitlementBindingOutcome"] = bindingResult?.Outcome,
                    ["RequiresReconciliation"] = bindingResult?.RequiresReconciliation ?? false,
                    ["EntitlementBindingReason"] = bindingResult?.Reason
                },
                EventKey: HistoryEventKeys.BillingAccountCreditApplied,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: invoice.InvoiceNumber,
                Scope: HistoryScope.Platform,
                TenantId: invoice.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await sender.Send(new GetBillingInvoiceByIdQuery(invoice.Id), ct);
    }
}
