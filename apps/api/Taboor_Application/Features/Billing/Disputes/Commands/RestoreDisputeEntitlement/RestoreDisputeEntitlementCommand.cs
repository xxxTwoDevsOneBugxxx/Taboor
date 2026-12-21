using System.Data;
using FluentValidation;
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

namespace Taboor_Application.Features.Billing.Disputes.Commands.RestoreDisputeEntitlement;

public sealed record RestoreDisputeEntitlementCommand(
    Guid DisputeId,
    Guid SubscriptionId,
    Guid InvoiceId,
    string ExpectedSubscriptionConcurrencyStamp,
    string Reason,
    bool ConfirmRestoration) : IRequest<RestoreDisputeEntitlementResultDto>;

public sealed class RestoreDisputeEntitlementValidator : AbstractValidator<RestoreDisputeEntitlementCommand>
{
    public RestoreDisputeEntitlementValidator()
    {
        RuleFor(x => x.DisputeId).NotEmpty();
        RuleFor(x => x.SubscriptionId).NotEmpty();
        RuleFor(x => x.InvoiceId).NotEmpty();
        RuleFor(x => x.ExpectedSubscriptionConcurrencyStamp).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(5).MaximumLength(500);
        RuleFor(x => x.ConfirmRestoration)
            .Equal(true)
            .WithMessage("Explicit confirmation is required to restore an entitlement.");
    }
}

public sealed class RestoreDisputeEntitlementCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<RestoreDisputeEntitlementCommand, RestoreDisputeEntitlementResultDto>
{
    public async Task<RestoreDisputeEntitlementResultDto> Handle(
        RestoreDisputeEntitlementCommand request,
        CancellationToken ct)
    {
        var meta = await context.PaymentDisputes
            .AsNoTracking()
            .Where(d => d.Id == request.DisputeId)
            .Select(d => new { d.Id, d.TenantId, d.PaymentId, d.Status, d.Environment, d.Currency })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Dispute was not found.");

        await using var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // Canonical lock order: Tenant -> TenantSubscription -> BillingInvoice -> Payment
        await context.Tenants
            .Where(t => t.Id == meta.TenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);
        await BillingLockHelper.LockSubscriptionAsync(context, request.SubscriptionId, ct);
        await BillingLockHelper.LockInvoiceAsync(context, request.InvoiceId, ct);
        await BillingLockHelper.LockPaymentAsync(context, meta.PaymentId, ct);

        var tenant = await context.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == meta.TenantId, ct)
            ?? throw AppException.NotFound("Tenant was not found.");

        var dispute = await context.PaymentDisputes
            .FirstOrDefaultAsync(d => d.Id == request.DisputeId, ct)
            ?? throw AppException.NotFound("Dispute was not found.");

        var isAllocated = await context.BillingPaymentAllocations
            .AsNoTracking()
            .AnyAsync(a => a.PaymentId == dispute.PaymentId
                && a.InvoiceId == request.InvoiceId
                && a.TenantId == dispute.TenantId, ct);

        var invoice = await context.BillingInvoices
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        if (!isAllocated && invoice.Id != (await context.BillingPayments.AsNoTracking().Where(p => p.Id == dispute.PaymentId).Select(p => p.InvoiceId).FirstOrDefaultAsync(ct)))
            throw AppException.Conflict("Invoice is not funded by the disputed payment.");

        var sub = await context.TenantSubscriptions
            .FirstOrDefaultAsync(s => s.Id == request.SubscriptionId, ct)
            ?? throw AppException.NotFound("Subscription was not found.");

        if (!string.Equals(sub.ConcurrencyStamp, request.ExpectedSubscriptionConcurrencyStamp.Trim(), StringComparison.Ordinal))
            throw AppException.Conflict("Subscription was modified by another operation. Please reload and try again.");

        var nowUtc = DateTime.UtcNow;
        var eligibility = await BillingEntitlementTerminationHelper.EvaluateManualRestorationEligibilityAsync(
            context, dispute, tenant, invoice, sub, nowUtc, ct);

        if (!eligibility.IsEligible)
            throw AppException.Conflict(eligibility.IneligibilityReason ?? "Subscription is not eligible for manual entitlement restoration.");

        var actorUserId = string.IsNullOrWhiteSpace(currentUserService.UserId) ? "system" : currentUserService.UserId.Trim();
        var termHistory = sub.RestoreIncorrectlyTerminatedEntitlement(request.Reason, actorUserId, nowUtc);
        context.TenantSubscriptionTermHistories.Add(termHistory);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingDisputeResolved,
                EntityType: "TenantSubscription",
                EntityId: sub.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["Operation"] = "ManualEntitlementRestoration",
                    ["DisputeId"] = dispute.Id,
                    ["ProviderDisputeId"] = dispute.ProviderDisputeId,
                    ["InvoiceId"] = invoice.Id,
                    ["InvoiceNumber"] = invoice.InvoiceNumber,
                    ["FundedEntitlementId"] = invoice.FundedEntitlementId,
                    ["RemainingNetFunding"] = eligibility.RemainingNetFunding,
                    ["AutoRenew"] = sub.AutoRenew,
                    ["Reason"] = request.Reason.Trim()
                },
                EventKey: HistoryEventKeys.BillingDisputeResolved,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: invoice.InvoiceNumber,
                Scope: HistoryScope.Platform,
                TenantId: sub.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new RestoreDisputeEntitlementResultDto(
            dispute.Id,
            sub.Id,
            invoice.Id,
            sub.Status.ToString(),
            sub.AutoRenew,
            sub.EndDate,
            eligibility.RemainingNetFunding,
            sub.ConcurrencyStamp);
    }
}
