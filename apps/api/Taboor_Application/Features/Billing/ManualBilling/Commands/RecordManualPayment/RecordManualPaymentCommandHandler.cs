using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Payments.DTOs;
using Taboor_Application.Features.Billing.Payments.Queries.GetBillingPaymentById;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.ManualBilling.Commands.RecordManualPayment;

public sealed class RecordManualPaymentCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    IPaymentConfirmationProcessor confirmationProcessor,
    IBillingProofStorage proofStorage,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    ISender sender)
    : IRequestHandler<RecordManualPaymentCommand, BillingPaymentDetailDto>
{
    public async Task<BillingPaymentDetailDto> Handle(RecordManualPaymentCommand request, CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);

        if (!settings.AllowManualBilling)
            throw AppException.Conflict("Manual billing is currently disabled in billing settings.");

        var methodAllowed = request.Method switch
        {
            ManualPaymentMethod.Cash => settings.EnableCashPayments,
            ManualPaymentMethod.BankTransfer => settings.EnableBankTransferPayments,
            ManualPaymentMethod.InstaPay => settings.EnableInstaPayPayments,
            ManualPaymentMethod.MobileWallet => settings.EnableMobileWalletPayments,
            ManualPaymentMethod.Other => settings.EnableOtherManualPayments,
            _ => false
        };

        if (!methodAllowed)
            throw AppException.Conflict($"Manual payment method '{request.Method}' is disabled in billing settings.");

        var invoice = await context.BillingInvoices
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        if (invoice.Environment != settings.ActiveEnvironment)
        {
            throw AppException.Conflict(
                $"Invoice environment '{invoice.Environment}' does not match active billing environment '{settings.ActiveEnvironment}'.");
        }

        if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            var normalizedKey = request.IdempotencyKey.Trim();
            var existing = await context.BillingPayments
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    p => p.TenantId == invoice.TenantId
                        && p.Environment == invoice.Environment
                        && p.IdempotencyKey == normalizedKey,
                    ct);
            if (existing is not null)
            {
                return await sender.Send(new GetBillingPaymentByIdQuery(existing.Id), ct);
            }
        }

        if (invoice.Status is not (InvoiceStatus.Unpaid or InvoiceStatus.PartiallyPaid or InvoiceStatus.Overdue))
            throw AppException.Conflict($"Cannot record payment for an invoice in '{invoice.Status}' status.");

        if (invoice.WorkflowType == BillingWorkflowType.Complimentary || invoice.Total == 0m)
            throw AppException.Conflict("Complimentary or zero-value invoices do not accept manual payments.");

        var amount = BillingMoney.RequirePositive(request.Amount, nameof(request.Amount));
        if (amount > invoice.OutstandingBalance)
        {
            throw AppException.Validation(new Dictionary<string, string[]>
            {
                ["amount"] = [$"Manual payment amount ({amount:0.00}) cannot exceed outstanding balance ({invoice.OutstandingBalance:0.00})."]
            });
        }

        if (amount < invoice.OutstandingBalance && !settings.AllowPartialPayments)
        {
            throw AppException.Conflict("Partial payments are disabled in billing settings.");
        }

        var payment = BillingPayment.CreatePending(
            tenantId: invoice.TenantId,
            gatewayKey: "manual",
            environment: invoice.Environment,
            workflowType: BillingWorkflowType.Manual,
            amount: amount,
            currency: invoice.Currency,
            internalReference: request.ExternalReference,
            invoiceId: invoice.Id,
            tenantSubscriptionId: invoice.TenantSubscriptionId,
            manualPaymentMethod: request.Method,
            idempotencyKey: request.IdempotencyKey,
            recordedByUserId: currentUserService.UserId,
            notes: request.Notes);

        if (request.Proof is not null)
        {
            var stored = await proofStorage.SaveAsync(
                invoice.TenantId,
                payment.Id,
                request.Proof.FileName,
                request.Proof.ContentType,
                request.Proof.Content,
                ct);
            payment.SetProofStoragePath(stored.RelativePath);
        }

        context.BillingPayments.Add(payment);
        await context.SaveChangesAsync(ct);

        await confirmationProcessor.ConfirmPaymentAsync(
            new PaymentConfirmationRequest(
                PaymentId: payment.Id,
                ExternalPaymentId: request.ExternalReference,
                VerifiedAmount: amount,
                VerifiedCurrency: invoice.Currency,
                PaidAtUtc: request.PaidAtUtc ?? DateTime.UtcNow,
                ActorUserId: currentUserService.UserId,
                Source: $"Manual:{request.Method}"),
            ct);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingManualPaymentRecorded,
                EntityType: "BillingPayment",
                EntityId: payment.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["InvoiceNumber"] = invoice.InvoiceNumber,
                    ["Method"] = request.Method.ToString(),
                    ["Amount"] = amount,
                    ["Currency"] = invoice.Currency,
                    ["HasProof"] = request.Proof is not null
                },
                EventKey: HistoryEventKeys.BillingManualPaymentRecorded,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: payment.InternalReference,
                Scope: HistoryScope.Platform,
                TenantId: invoice.TenantId),
            saveChanges: true,
            ct: ct);

        return await sender.Send(new GetBillingPaymentByIdQuery(payment.Id), ct);
    }
}
