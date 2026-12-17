using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Disputes.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Disputes.Commands.ResolvePaymentDispute;

public sealed record ResolvePaymentDisputeCommand(
    Guid DisputeId,
    bool Won,
    string? AdminNotes = null) : IRequest<PaymentDisputeDto>;

public sealed class ResolvePaymentDisputeCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<ResolvePaymentDisputeCommand, PaymentDisputeDto>
{
    public async Task<PaymentDisputeDto> Handle(ResolvePaymentDisputeCommand request, CancellationToken ct)
    {
        var meta = await context.PaymentDisputes
            .AsNoTracking()
            .Where(d => d.Id == request.DisputeId)
            .Select(d => new
            {
                d.Id,
                d.TenantId,
                d.PaymentId,
                d.Status,
                d.Payment.InvoiceId,
                d.Payment.TenantSubscriptionId
            })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Dispute was not found.");

        if (meta.Status is DisputeStatus.Won or DisputeStatus.Lost)
            throw AppException.Conflict($"Dispute is already resolved in '{meta.Status}' status.");

        await using var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await context.Tenants
            .Where(t => t.Id == meta.TenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);
        if (meta.TenantSubscriptionId.HasValue)
            await BillingLockHelper.LockSubscriptionAsync(context, meta.TenantSubscriptionId.Value, ct);
        if (meta.InvoiceId.HasValue)
            await BillingLockHelper.LockInvoiceAsync(context, meta.InvoiceId.Value, ct);
        await BillingLockHelper.LockPaymentAsync(context, meta.PaymentId, ct);

        var dispute = await context.PaymentDisputes
            .Include(d => d.Tenant)
            .Include(d => d.Payment)
            .FirstOrDefaultAsync(d => d.Id == request.DisputeId, ct)
            ?? throw AppException.NotFound("Dispute was not found.");

        if (dispute.Status is DisputeStatus.Won or DisputeStatus.Lost)
            throw AppException.Conflict($"Dispute is already resolved in '{dispute.Status}' status.");

        dispute.Resolve(request.Won, request.AdminNotes);

        // H4: Confirmed lost full chargeback terminates ONLY if it funded the current active period.
        if (!request.Won && dispute.DisputedAmount == dispute.Payment.Amount && dispute.Payment.TenantSubscriptionId.HasValue)
        {
            var sourceInvoiceId = dispute.Payment.InvoiceId;
            if (!sourceInvoiceId.HasValue)
            {
                sourceInvoiceId = await context.BillingPaymentAllocations
                    .AsNoTracking()
                    .Where(a => a.PaymentId == dispute.PaymentId && a.TenantId == dispute.TenantId)
                    .OrderByDescending(a => a.AllocatedAmount)
                    .Select(a => (Guid?)a.InvoiceId)
                    .FirstOrDefaultAsync(ct);
            }

            var sourceInvoice = sourceInvoiceId.HasValue
                ? await context.BillingInvoices.FirstOrDefaultAsync(i => i.Id == sourceInvoiceId.Value, ct)
                : null;

            await BillingEntitlementTerminationHelper.TerminateSubscriptionIfCurrentPeriodAsync(
                context,
                dispute.Payment.TenantSubscriptionId.Value,
                sourceInvoice,
                $"Terminated due to lost full chargeback ({dispute.ProviderDisputeId}).",
                ct,
                dispute.Payment.PaidAtUtc ?? dispute.Payment.CreatedAtUtc);
        }

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingDisputeResolved,
                EntityType: "PaymentDispute",
                EntityId: dispute.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["ProviderDisputeId"] = dispute.ProviderDisputeId,
                    ["Status"] = dispute.Status.ToString()
                },
                EventKey: HistoryEventKeys.BillingDisputeResolved,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: dispute.ProviderDisputeId,
                Scope: HistoryScope.Platform,
                TenantId: dispute.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new PaymentDisputeDto(
            dispute.Id, dispute.TenantId, dispute.Tenant.Name, dispute.PaymentId,
            dispute.Environment, dispute.ProviderKey, dispute.ProviderDisputeId,
            dispute.Currency, dispute.DisputedAmount, dispute.ChargebackFeeAmount,
            dispute.Status, dispute.Reason, dispute.AdminNotes,
            dispute.OpenedAtUtc, dispute.ResolvedAtUtc, dispute.ConcurrencyStamp);
    }
}
