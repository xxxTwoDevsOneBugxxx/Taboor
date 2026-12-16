using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoiceById;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.ManualBilling.Commands.MarkInvoiceComplimentary;

public sealed class MarkInvoiceComplimentaryCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    IBillingDocumentNumberAllocator numberAllocator,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    ISender sender)
    : IRequestHandler<MarkInvoiceComplimentaryCommand, BillingInvoiceDetailDto>
{
    public async Task<BillingInvoiceDetailDto> Handle(
        MarkInvoiceComplimentaryCommand request,
        CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        if (!settings.AllowComplimentarySubscriptions)
            throw AppException.Conflict("Complimentary invoices/subscriptions are disabled in billing settings.");

        await BillingLockHelper.LockInvoiceAsync(context, request.InvoiceId, ct);

        var invoice = await context.BillingInvoices
            .Include(i => i.LineItems)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        if (invoice.WorkflowType == BillingWorkflowType.Complimentary && invoice.Status == InvoiceStatus.Paid)
            return await sender.Send(new GetBillingInvoiceByIdQuery(invoice.Id), ct);

        if (invoice.Status is InvoiceStatus.Draft or InvoiceStatus.Void)
            throw AppException.Conflict($"Cannot mark an invoice in '{invoice.Status}' status as complimentary.");

        if (invoice.AmountPaid > 0m)
            throw AppException.Conflict("Cannot mark an invoice with recorded collections as complimentary.");

        var nowUtc = DateTime.UtcNow;
        invoice.Void($"Complimentary waiver: {request.Reason.Trim()}", currentUserService.UserId);

        var allocated = await numberAllocator.AllocateNextAsync(
            BillingDocumentType.Invoice,
            invoice.Environment,
            settings,
            nowUtc,
            ct);

        var compInvoice = BillingInvoice.CreateDraft(
            tenantId: invoice.TenantId,
            invoiceNumber: allocated.DocumentNumber,
            workflowType: BillingWorkflowType.Complimentary,
            purpose: InvoicePurpose.Complimentary,
            environment: invoice.Environment,
            currency: invoice.Currency,
            tenantNameSnapshot: invoice.TenantNameSnapshot,
            tenantEmailSnapshot: invoice.TenantEmailSnapshot,
            tenantPhoneSnapshot: invoice.TenantPhoneSnapshot,
            tenantAddressSnapshot: invoice.TenantAddressSnapshot,
            tenantSubscriptionId: invoice.TenantSubscriptionId,
            planNameSnapshot: invoice.PlanNameSnapshot,
            billingPeriodStartUtc: invoice.BillingPeriodStartUtc,
            billingPeriodEndUtc: invoice.BillingPeriodEndUtc,
            notes: $"Complimentary replacement for {invoice.InvoiceNumber}",
            internalNotes: $"[Complimentary Waiver] {request.Reason.Trim()}",
            createdByUserId: currentUserService.UserId);

        foreach (var line in invoice.LineItems)
        {
            compInvoice.AddLineItem(
                line.DescriptionEn,
                line.DescriptionAr,
                line.Quantity,
                unitPrice: 0m,
                discountAmount: 0m,
                taxAmount: 0m,
                planId: line.PlanId,
                planPriceId: line.PlanPriceId);
        }

        compInvoice.IssueOfficial(
            officialInvoiceNumber: allocated.DocumentNumber,
            issuedAtUtc: nowUtc,
            dueAtUtc: null,
            paymentTermsDaysSnapshot: null,
            settingsVersionSnapshot: settings.Version,
            issuedByUserId: currentUserService.UserId,
            issuerNameEnSnapshot: settings.LegalBusinessNameEn,
            issuerNameArSnapshot: settings.LegalBusinessNameAr,
            issuerAddressEnSnapshot: settings.BillingAddressEn,
            issuerAddressArSnapshot: settings.BillingAddressAr,
            issuerCommercialRegSnapshot: settings.CommercialRegistrationNumber,
            issuerTaxRegSnapshot: settings.TaxRegistrationNumber,
            issuerEmailSnapshot: settings.SupportBillingEmail,
            issuerPhoneSnapshot: settings.SupportBillingPhone);

        context.BillingInvoices.Add(compInvoice);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingInvoiceComplimentarySettled,
                EntityType: "BillingInvoice",
                EntityId: compInvoice.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["VoidedInvoiceNumber"] = invoice.InvoiceNumber,
                    ["ComplimentaryInvoiceNumber"] = compInvoice.InvoiceNumber,
                    ["Reason"] = request.Reason.Trim()
                },
                EventKey: HistoryEventKeys.BillingInvoiceComplimentarySettled,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: compInvoice.InvoiceNumber,
                Scope: HistoryScope.Platform,
                TenantId: compInvoice.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);

        return await sender.Send(new GetBillingInvoiceByIdQuery(compInvoice.Id), ct);
    }
}
