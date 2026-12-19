using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoiceById;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;

public sealed class IssueInvoiceCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    IBillingDocumentNumberAllocator numberAllocator,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService)
    : IRequestHandler<IssueInvoiceCommand, BillingInvoiceDetailDto>
{
    public async Task<BillingInvoiceDetailDto> Handle(IssueInvoiceCommand request, CancellationToken ct)
    {
        if (request.OverridePaymentTermsDays.HasValue)
        {
            var userId = currentUserService.UserId ?? string.Empty;
            if (!await permissionService.HasPermissionAsync(userId, Permissions.Billing.Override, ct))
            {
                throw AppException.Forbidden("Payment terms override requires Platform.Billing.Override permission.");
            }
        }

        var invoiceMeta = await context.BillingInvoices
            .AsNoTracking()
            .Where(i => i.Id == request.InvoiceId)
            .Select(i => new { i.TenantId, i.TenantSubscriptionId, i.Purpose })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        await using var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // Canonical lock order: Tenant -> TenantSubscription -> BillingInvoice.
        await context.Tenants
            .Where(t => t.Id == invoiceMeta.TenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);
        if (invoiceMeta.TenantSubscriptionId.HasValue)
        {
            await BillingLockHelper.LockSubscriptionAsync(context, invoiceMeta.TenantSubscriptionId.Value, ct);
        }
        await BillingLockHelper.LockInvoiceAsync(context, request.InvoiceId, ct);

        var invoice = await context.BillingInvoices
            .Include(i => i.LineItems)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        if (invoice.Environment == BillingEnvironment.Live)
        {
            throw AppException.Conflict("Live invoice issuance is blocked until Step 06 Paymob readiness is verified.");
        }

        if (invoice.Status == InvoiceStatus.Void)
        {
            throw AppException.Conflict("Cannot issue a voided invoice.");
        }

        // Idempotent repeated issuance: if already issued, verify override consistency and return existing snapshot.
        if (invoice.Status != InvoiceStatus.Draft)
        {
            if (request.OverridePaymentTermsDays.HasValue
                && invoice.PaymentTermsDaysSnapshot != request.OverridePaymentTermsDays.Value)
            {
                throw AppException.Conflict("Invoice was already issued with different payment terms.");
            }

            await tx.CommitAsync(ct);
            return await LoadDetailAsync(invoice, ct);
        }

        if (request.OverridePaymentTermsDays.HasValue && invoice.WorkflowType != BillingWorkflowType.Manual)
        {
            throw AppException.Validation("Payment terms override is only applicable to Manual billing workflow invoices.");
        }

        if (!string.Equals(invoice.ConcurrencyStamp, request.ConcurrencyStamp.Trim(), StringComparison.Ordinal))
        {
            throw AppException.Conflict("Invoice was modified by another administrator. Please reload and try again.");
        }

        if (invoice.LineItems.Count == 0)
        {
            throw AppException.Validation("Cannot issue an invoice without line items.");
        }

        if (invoice.TenantSubscriptionId.HasValue
            && invoice.Purpose is InvoicePurpose.InitialSubscription
                or InvoicePurpose.SubscriptionRenewal
                or InvoicePurpose.SubscriptionUpgrade)
        {
            var sub = await context.TenantSubscriptions
                .FirstOrDefaultAsync(s => s.Id == invoice.TenantSubscriptionId.Value, ct);

            if (sub is null || sub.TenantId != invoice.TenantId)
            {
                throw AppException.Conflict("Associated subscription was not found for this tenant.");
            }

            if (sub.Status == SubscriptionStatus.Canceled)
            {
                throw AppException.Conflict("Cannot issue a subscription invoice for a canceled subscription.");
            }

            if (!invoice.IntendedBaseEntitlementId.HasValue)
            {
                invoice.SetIntendedBaseEntitlementForDraft(sub.CurrentEntitlementId);
            }
            else if (invoice.IntendedBaseEntitlementId.Value != sub.CurrentEntitlementId)
            {
                throw AppException.Conflict(
                    "The subscription entitlement changed after this draft invoice was created. Create a new invoice for the current subscription.");
            }
        }

        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);

        var calc = InvoiceFinancialCalculator.Calculate(
            invoice.LineItems.OrderBy(l => l.SortOrder).Select(l => new InvoiceLineCalculationInput(
                l.DescriptionEn, l.DescriptionAr, l.Quantity, l.UnitPrice, l.DiscountAmount, l.PlanId, l.PlanPriceId)).ToList(),
            settings.TaxEnabled,
            settings.IsTaxInclusive,
            settings.TaxRatePercent,
            invoiceLevelDiscount: 0m,
            isComplimentary: invoice.WorkflowType == BillingWorkflowType.Complimentary);

        invoice.ApplyCalculatedTotals(calc.Subtotal, calc.DiscountTotal, calc.TaxableAmount, calc.TaxTotal, calc.Total);

        var issuedAtUtc = DateTime.UtcNow;
        var (dueAtUtc, termsDaysSnapshot) = InvoiceDueDatePolicy.ResolveDueDate(
            invoice.WorkflowType,
            issuedAtUtc,
            settings,
            request.OverridePaymentTermsDays);

        var allocated = await numberAllocator.AllocateNextAsync(
            BillingDocumentType.Invoice,
            invoice.Environment,
            settings,
            issuedAtUtc,
            ct);

        invoice.IssueOfficial(
            allocated.DocumentNumber,
            issuedAtUtc,
            dueAtUtc,
            termsDaysSnapshot,
            settings.Version,
            currentUserService.UserId,
            settings.LegalBusinessNameEn,
            settings.LegalBusinessNameAr,
            settings.BillingAddressEn,
            settings.BillingAddressAr,
            settings.CommercialRegistrationNumber,
            settings.TaxRegistrationNumber,
            settings.SupportBillingEmail,
            settings.SupportBillingPhone);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingInvoiceIssued,
                EntityType: "BillingInvoice",
                EntityId: invoice.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["InvoiceNumber"] = invoice.InvoiceNumber,
                    ["Status"] = invoice.Status.ToString(),
                    ["Total"] = invoice.Total,
                    ["Currency"] = invoice.Currency,
                    ["DueAtUtc"] = invoice.DueAtUtc,
                    ["Environment"] = invoice.Environment.ToString(),
                    ["SettingsVersion"] = invoice.SettingsVersionSnapshot
                },
                EventKey: HistoryEventKeys.BillingInvoiceIssued,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: invoice.InvoiceNumber,
                Scope: HistoryScope.Platform,
                TenantId: invoice.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await LoadDetailAsync(invoice, ct);
    }

    private async Task<BillingInvoiceDetailDto> LoadDetailAsync(BillingInvoice invoice, CancellationToken ct)
    {
        var receipts = await context.BillingReceipts
            .AsNoTracking()
            .Where(r => r.InvoiceId == invoice.Id)
            .OrderByDescending(r => r.IssuedAtUtc)
            .Select(r => new RelatedReceiptSummaryDto(r.Id, r.ReceiptNumber, r.Amount, r.Currency, r.IssuedAtUtc))
            .ToListAsync(ct);

        var creditNotes = await context.BillingCreditNotes
            .AsNoTracking()
            .Where(c => c.InvoiceId == invoice.Id)
            .OrderByDescending(c => c.IssuedAtUtc)
            .Select(c => new RelatedCreditNoteSummaryDto(c.Id, c.CreditNoteNumber, c.Amount, c.Currency, c.Reason, c.IssuedAtUtc))
            .ToListAsync(ct);

        return GetBillingInvoiceByIdQueryHandler.MapDetail(invoice, receipts, creditNotes);
    }
}
