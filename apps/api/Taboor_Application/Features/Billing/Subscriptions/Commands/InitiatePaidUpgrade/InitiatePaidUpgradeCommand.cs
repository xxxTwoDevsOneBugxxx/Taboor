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

namespace Taboor_Application.Features.Billing.Subscriptions.Commands.InitiatePaidUpgrade;

public sealed record InitiatePaidUpgradeCommand(
    Guid SubscriptionId,
    int TargetPlanId,
    Guid TargetPlanPriceId,
    decimal CompensatingOfferAmount = 0m,
    string? OfferCode = null) : IRequest<BillingInvoiceDetailDto>;

public sealed class InitiatePaidUpgradeCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    IBillingDocumentNumberAllocator numberAllocator,
    ICurrentUserService currentUserService,
    ISender sender)
    : IRequestHandler<InitiatePaidUpgradeCommand, BillingInvoiceDetailDto>
{
    public async Task<BillingInvoiceDetailDto> Handle(InitiatePaidUpgradeCommand request, CancellationToken ct)
    {
        if (request.CompensatingOfferAmount < 0m)
            throw AppException.Validation(new Dictionary<string, string[]> { ["compensatingOfferAmount"] = ["CompensatingOfferAmount cannot be negative."] });

        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        await BillingLockHelper.LockSubscriptionAsync(context, request.SubscriptionId, ct);

        var sub = await context.TenantSubscriptions
            .Include(s => s.Tenant)
            .FirstOrDefaultAsync(s => s.Id == request.SubscriptionId, ct)
            ?? throw AppException.NotFound("Subscription was not found.");

        if (sub.Status is not (SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue))
            throw AppException.Conflict($"Cannot initiate paid upgrade for a subscription in '{sub.Status}' status.");

        var targetPlan = await context.Plans
            .FirstOrDefaultAsync(p => p.Id == request.TargetPlanId && p.IsActive, ct)
            ?? throw AppException.NotFound("Target plan was not found or is inactive.");

        var targetPrice = await context.PlanPrices
            .FirstOrDefaultAsync(pp => pp.Id == request.TargetPlanPriceId && pp.PlanId == targetPlan.Id && pp.IsActive, ct)
            ?? throw AppException.NotFound("Target plan price was not found or is inactive.");

        // Prevent double compensation: cap compensating offer to at most targetPrice.Price and disallow stacking with another unpaid upgrade invoice.
        var hasOpenUpgradeInvoice = await context.BillingInvoices
            .AsNoTracking()
            .AnyAsync(i => i.TenantSubscriptionId == sub.Id
                && i.Purpose == InvoicePurpose.SubscriptionUpgrade
                && i.Status == InvoiceStatus.Unpaid, ct);

        if (hasOpenUpgradeInvoice)
            throw AppException.Conflict("An unpaid upgrade invoice already exists for this subscription.");

        var discount = BillingMoney.Round(Math.Min(request.CompensatingOfferAmount, targetPrice.Amount));
        var nowUtc = DateTime.UtcNow;
        var allocated = await numberAllocator.AllocateNextAsync(
            BillingDocumentType.Invoice,
            settings.ActiveEnvironment,
            settings,
            nowUtc,
            ct);

        var periodEnd = TenantSubscription.AddBillingCycle(nowUtc, targetPrice.BillingCycle);
        var invoice = BillingInvoice.CreateDraft(
            tenantId: sub.TenantId,
            invoiceNumber: allocated.DocumentNumber,
            workflowType: BillingWorkflowType.AutomaticOnline,
            purpose: InvoicePurpose.SubscriptionUpgrade,
            environment: settings.ActiveEnvironment,
            currency: targetPrice.Currency,
            tenantNameSnapshot: sub.Tenant.Name,
            tenantEmailSnapshot: sub.Tenant.ContactEmail,
            tenantPhoneSnapshot: sub.Tenant.ContactPhone,
            tenantAddressSnapshot: null,
            tenantSubscriptionId: sub.Id,
            planNameSnapshot: targetPlan.Name,
            billingPeriodStartUtc: nowUtc,
            billingPeriodEndUtc: periodEnd,
            notes: string.IsNullOrWhiteSpace(request.OfferCode)
                ? $"Plan upgrade to {targetPlan.Name}"
                : $"Plan upgrade to {targetPlan.Name} (Offer: {request.OfferCode.Trim()})",
            createdByUserId: currentUserService.UserId,
            intendedBaseEntitlementId: sub.CurrentEntitlementId);

        invoice.AddLineItem(
            $"Upgrade to {targetPlan.Name} ({targetPrice.BillingCycle})",
            $"الترقية إلى {targetPlan.Name} ({targetPrice.BillingCycle})",
            quantity: 1,
            unitPrice: targetPrice.Amount,
            discountAmount: discount,
            taxAmount: 0m,
            planId: targetPlan.Id,
            planPriceId: targetPrice.Id);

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
        await context.SaveChangesAsync(ct);

        return await sender.Send(new GetBillingInvoiceByIdQuery(invoice.Id), ct);
    }
}
