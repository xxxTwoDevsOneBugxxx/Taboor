using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Credits.Commands.AutoApplyAccountCreditsToInvoice;

public sealed record AutoApplyAccountCreditsResult(
    Guid InvoiceId,
    decimal AppliedAmount,
    decimal RemainingInvoiceBalance,
    bool FullySettledByCredits);

public sealed record AutoApplyAccountCreditsToInvoiceCommand(
    Guid InvoiceId) : IRequest<AutoApplyAccountCreditsResult>;

public sealed class AutoApplyAccountCreditsToInvoiceCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<AutoApplyAccountCreditsToInvoiceCommand, AutoApplyAccountCreditsResult>
{
    public async Task<AutoApplyAccountCreditsResult> Handle(AutoApplyAccountCreditsToInvoiceCommand request, CancellationToken ct)
    {
        await using var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var invoiceMeta = await context.BillingInvoices
            .AsNoTracking()
            .Where(i => i.Id == request.InvoiceId)
            .Select(i => new { i.TenantId, i.Environment, i.Currency, i.Status, i.OutstandingBalance, i.TenantSubscriptionId })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        if (invoiceMeta.Status is not (InvoiceStatus.Unpaid or InvoiceStatus.PartiallyPaid or InvoiceStatus.Overdue)
            || invoiceMeta.OutstandingBalance <= 0m)
        {
            return new AutoApplyAccountCreditsResult(request.InvoiceId, 0m, invoiceMeta.OutstandingBalance, invoiceMeta.OutstandingBalance <= 0m);
        }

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
                && b.Currency == invoiceMeta.Currency
                && b.Balance > 0m)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);

        if (!balanceId.HasValue)
        {
            var currentInv = await context.BillingInvoices.AsNoTracking().FirstAsync(i => i.Id == request.InvoiceId, ct);
            return new AutoApplyAccountCreditsResult(request.InvoiceId, 0m, currentInv.OutstandingBalance, false);
        }

        await BillingLockHelper.LockAccountCreditBalanceAsync(context, balanceId.Value, ct);

        var invoice = await context.BillingInvoices.FirstAsync(i => i.Id == request.InvoiceId, ct);
        var balance = await context.TenantAccountCreditBalances.FirstAsync(b => b.Id == balanceId.Value, ct);

        if (invoice.Status is not (InvoiceStatus.Unpaid or InvoiceStatus.PartiallyPaid or InvoiceStatus.Overdue)
            || invoice.OutstandingBalance <= 0m
            || balance.Balance <= 0m)
        {
            return new AutoApplyAccountCreditsResult(invoice.Id, 0m, invoice.OutstandingBalance, invoice.OutstandingBalance <= 0m);
        }

        var applyAmount = BillingMoney.Round(Math.Min(balance.Balance, invoice.OutstandingBalance));
        var entry = balance.DebitForInvoice(
            invoice,
            applyAmount,
            $"Auto-applied to invoice {invoice.InvoiceNumber}",
            currentUserService.UserId ?? "system");
        context.TenantAccountCreditLedgerEntries.Add(entry);

        invoice.ApplyAllocation(applyAmount, DateTime.UtcNow);
        if (invoice.Status == InvoiceStatus.Paid && invoice.TenantSubscriptionId.HasValue)
        {
            await BillingEntitlementTerminationHelper.BindSubscriptionEntitlementOnInvoicePaidAsync(
                context,
                invoice,
                currentUserService.UserId ?? "system",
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
                    ["AutoApplied"] = true,
                    ["RemainingCreditBalance"] = balance.Balance,
                    ["InvoiceOutstandingBalance"] = invoice.OutstandingBalance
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

        return new AutoApplyAccountCreditsResult(
            invoice.Id,
            applyAmount,
            invoice.OutstandingBalance,
            invoice.OutstandingBalance <= 0m);
    }
}
