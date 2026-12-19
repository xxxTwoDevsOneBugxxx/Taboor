using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoiceById;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Subscriptions.Commands.ProcessSubscriptionRenewalBilling;

public sealed record ProcessSubscriptionRenewalBillingCommand(
    Guid SubscriptionId,
    bool EnterGraceIfDue = true) : IRequest<BillingInvoiceDetailDto>;

public sealed class ProcessSubscriptionRenewalBillingCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    IBillingDocumentNumberAllocator numberAllocator,
    ICurrentUserService currentUserService,
    ISender sender)
    : IRequestHandler<ProcessSubscriptionRenewalBillingCommand, BillingInvoiceDetailDto>
{
    public async Task<BillingInvoiceDetailDto> Handle(
        ProcessSubscriptionRenewalBillingCommand request,
        CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);

        await BillingLockHelper.LockSubscriptionAsync(context, request.SubscriptionId, ct);

        var sub = await context.TenantSubscriptions
            .Include(s => s.Tenant)
            .FirstOrDefaultAsync(s => s.Id == request.SubscriptionId, ct)
            ?? throw AppException.NotFound("Subscription was not found.");

        if (sub.Status is SubscriptionStatus.Canceled or SubscriptionStatus.Expired)
            throw AppException.Conflict($"Cannot bill renewal for a subscription in '{sub.Status}' status.");

        if (sub.CancelAtPeriodEnd)
            throw AppException.Conflict("Subscription is scheduled for end-of-period cancellation.");

        // Idempotency guard: if an invoice was already issued for this exact period end, return it.
        if (sub.LastRenewalInvoiceId.HasValue && sub.LastRenewalBilledPeriodEndUtc == sub.EndDate)
        {
            return await sender.Send(new GetBillingInvoiceByIdQuery(sub.LastRenewalInvoiceId.Value), ct);
        }

        var nowUtc = DateTime.UtcNow;
        var allocated = await numberAllocator.AllocateNextAsync(
            BillingDocumentType.Invoice,
            settings.ActiveEnvironment,
            settings,
            nowUtc,
            ct);

        var periodStart = sub.EndDate;
        var periodEnd = TenantSubscription.AddBillingCycle(periodStart, sub.BillingCycle);

        var invoice = BillingInvoice.CreateDraft(
            tenantId: sub.TenantId,
            invoiceNumber: allocated.DocumentNumber,
            workflowType: sub.AgreedPrice == 0m ? BillingWorkflowType.FreePlan : BillingWorkflowType.AutomaticOnline,
            purpose: InvoicePurpose.SubscriptionRenewal,
            environment: settings.ActiveEnvironment,
            currency: sub.Currency,
            tenantNameSnapshot: sub.Tenant.Name,
            tenantEmailSnapshot: sub.Tenant.ContactEmail,
            tenantPhoneSnapshot: sub.Tenant.ContactPhone,
            tenantAddressSnapshot: null,
            tenantSubscriptionId: sub.Id,
            planNameSnapshot: sub.PlanNameSnapshot,
            billingPeriodStartUtc: periodStart,
            billingPeriodEndUtc: periodEnd,
            notes: $"Subscription renewal for {sub.PlanNameSnapshot}",
            createdByUserId: currentUserService.UserId,
            intendedBaseEntitlementId: sub.CurrentEntitlementId);

        invoice.AddLineItem(
            $"{sub.PlanNameSnapshot} ({sub.BillingCycle})",
            $"{sub.PlanNameSnapshot} ({sub.BillingCycle})",
            quantity: 1,
            unitPrice: sub.AgreedPrice,
            discountAmount: 0m,
            taxAmount: 0m,
            planId: sub.PlanId,
            planPriceId: sub.PlanPriceId);

        var (dueAtUtc, termsDays) = InvoiceDueDatePolicy.ResolveDueDate(invoice.WorkflowType, nowUtc, settings);

        invoice.IssueOfficial(
            officialInvoiceNumber: allocated.DocumentNumber,
            issuedAtUtc: nowUtc,
            dueAtUtc: dueAtUtc,
            paymentTermsDaysSnapshot: termsDays,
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

        context.BillingInvoices.Add(invoice);
        sub.MarkRenewalInvoiceIssued(invoice.Id, sub.EndDate);

        if (request.EnterGraceIfDue && sub.EndDate <= nowUtc && sub.Status == SubscriptionStatus.Active && sub.AgreedPrice > 0m)
        {
            sub.EnterPastDueGracePeriod(sub.EndDate.AddDays(settings.GracePeriodDays));
        }

        await context.SaveChangesAsync(ct);

        return await sender.Send(new GetBillingInvoiceByIdQuery(invoice.Id), ct);
    }
}
