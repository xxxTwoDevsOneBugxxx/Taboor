using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Reconciliation.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Reconciliation.Commands.ResolveReconciliationDiscrepancy;

public sealed record ResolveReconciliationDiscrepancyCommand(
    Guid DiscrepancyId,
    bool Dismiss,
    string ResolutionNotes,
    Guid? CreditEntryId = null) : IRequest<ReconciliationDiscrepancyDto>;

public sealed class ResolveReconciliationDiscrepancyValidator : AbstractValidator<ResolveReconciliationDiscrepancyCommand>
{
    public ResolveReconciliationDiscrepancyValidator()
    {
        RuleFor(x => x.DiscrepancyId).NotEmpty();
        RuleFor(x => x.ResolutionNotes).NotEmpty().MinimumLength(5).MaximumLength(1000);
        RuleFor(x => x.CreditEntryId).NotEqual(Guid.Empty).When(x => x.CreditEntryId.HasValue);
    }
}

public sealed class ResolveReconciliationDiscrepancyCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<ResolveReconciliationDiscrepancyCommand, ReconciliationDiscrepancyDto>
{
    public async Task<ReconciliationDiscrepancyDto> Handle(
        ResolveReconciliationDiscrepancyCommand request,
        CancellationToken ct)
    {
        var item = await context.ReconciliationDiscrepancies
            .FirstOrDefaultAsync(d => d.Id == request.DiscrepancyId, ct)
            ?? throw AppException.NotFound("Reconciliation discrepancy was not found.");

        if (item.Summary.StartsWith("[LateOverpayment:", StringComparison.Ordinal))
        {
            if (request.Dismiss)
                throw AppException.Conflict("A late-payment excess cannot be dismissed.");
            if (!item.PaymentId.HasValue || !item.TenantId.HasValue
                || !item.ExpectedAmount.HasValue || !item.ObservedAmount.HasValue
                || string.IsNullOrWhiteSpace(item.Currency))
                throw AppException.Conflict("Late-payment excess evidence is incomplete.");

            var excess = BillingMoney.Round(item.ObservedAmount.Value - item.ExpectedAmount.Value);
            if (excess <= 0m)
                throw AppException.Conflict("Late-payment excess amount is invalid.");

            var payment = await context.BillingPayments.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == item.PaymentId.Value, ct);
            if (payment is null || payment.Status != PaymentStatus.Succeeded
                || payment.TenantId != item.TenantId.Value
                || payment.Environment != item.Environment
                || payment.Currency != item.Currency
                || !payment.InvoiceId.HasValue)
                throw AppException.Conflict("Late-payment excess is not bound to a confirmed payment.");

            var invoiceNumber = await context.BillingInvoices.AsNoTracking()
                .Where(i => i.Id == payment.InvoiceId.Value
                    && i.TenantId == payment.TenantId
                    && i.Environment == payment.Environment
                    && i.Currency == payment.Currency)
                .Select(i => i.InvoiceNumber)
                .FirstOrDefaultAsync(ct);
            if (invoiceNumber is null || item.ExternalTransactionId != invoiceNumber)
                throw AppException.Conflict("Late-payment excess invoice binding is invalid.");

            var credits = await context.TenantAccountCreditLedgerEntries.AsNoTracking()
                .Where(e => e.ReferenceType == nameof(BillingPayment)
                    && e.ReferenceId == payment.Id
                    && e.SourceType == AccountCreditSourceType.Overpayment)
                .ToListAsync(ct);
            if (credits.Count != 1
                || (request.CreditEntryId.HasValue && credits[0].Id != request.CreditEntryId.Value)
                || credits[0].TenantId != payment.TenantId
                || credits[0].Environment != payment.Environment
                || credits[0].Currency != payment.Currency
                || credits[0].AmountDelta != excess)
                throw AppException.Conflict("A matching full overpayment credit is required before resolution.");

            var balanceMatches = await context.TenantAccountCreditBalances.AsNoTracking()
                .AnyAsync(b => b.Id == credits[0].AccountCreditBalanceId
                    && b.TenantId == payment.TenantId
                    && b.Environment == payment.Environment
                    && b.Currency == payment.Currency, ct);
            if (!balanceMatches)
                throw AppException.Conflict("Overpayment credit balance binding is invalid.");
        }

        item.Resolve(request.Dismiss, request.ResolutionNotes, currentUserService.UserId);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingReconciliationDiscrepancyResolved,
                EntityType: "ReconciliationDiscrepancy",
                EntityId: item.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["Status"] = item.Status.ToString(),
                    ["ResolutionNotes"] = item.ResolutionNotes
                },
                EventKey: HistoryEventKeys.BillingReconciliationDiscrepancyResolved,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: item.DiscrepancyType.ToString(),
                Scope: HistoryScope.Platform,
                TenantId: item.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);

        return new ReconciliationDiscrepancyDto(
            item.Id, item.TenantId, item.PaymentId, item.Environment, item.ProviderKey,
            item.ExternalTransactionId, item.DiscrepancyType, item.Status, item.ExpectedAmount,
            item.ObservedAmount, item.Currency, item.Summary, item.ResolutionNotes,
            item.CreatedAtUtc, item.ResolvedAtUtc);
    }
}
