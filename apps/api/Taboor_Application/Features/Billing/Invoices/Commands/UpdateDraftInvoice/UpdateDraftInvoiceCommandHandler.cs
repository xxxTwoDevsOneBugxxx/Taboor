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

namespace Taboor_Application.Features.Billing.Invoices.Commands.UpdateDraftInvoice;

public sealed class UpdateDraftInvoiceCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService)
    : IRequestHandler<UpdateDraftInvoiceCommand, BillingInvoiceDetailDto>
{
    public async Task<BillingInvoiceDetailDto> Handle(UpdateDraftInvoiceCommand request, CancellationToken ct)
    {
        var hasDiscount = request.InvoiceLevelDiscount > 0m || request.LineItems.Any(l => l.DiscountAmount > 0m);
        if (hasDiscount)
        {
            var userId = currentUserService.UserId ?? string.Empty;
            if (!await permissionService.HasPermissionAsync(userId, Permissions.Billing.Override, ct))
            {
                throw AppException.Forbidden("Applying billing discounts requires Platform.Billing.Override permission.");
            }
        }

        var invoice = await context.BillingInvoices
            .Include(i => i.LineItems)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        if (invoice.Status != InvoiceStatus.Draft)
            throw AppException.Conflict("Issued or voided invoices are immutable and cannot be edited.");

        if (!string.Equals(invoice.ConcurrencyStamp, request.ConcurrencyStamp.Trim(), StringComparison.Ordinal))
            throw AppException.Conflict("Invoice was modified by another administrator. Please reload and try again.");

        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);

        InvoiceCalculationResult calc;
        try
        {
            calc = InvoiceFinancialCalculator.Calculate(
                request.LineItems.Select(l => new InvoiceLineCalculationInput(
                    l.DescriptionEn, l.DescriptionAr, l.Quantity, l.UnitPrice, l.DiscountAmount, l.PlanId, l.PlanPriceId)).ToList(),
                settings.TaxEnabled,
                settings.IsTaxInclusive,
                settings.TaxRatePercent,
                request.InvoiceLevelDiscount,
                isComplimentary: request.WorkflowType == BillingWorkflowType.Complimentary);
        }
        catch (ArgumentException ex)
        {
            throw AppException.Validation(ex.Message);
        }

        var previousTotal = invoice.Total;

        // Remove old line items explicitly to respect DeleteBehavior.Restrict on BillingInvoiceLineItems.
        if (invoice.LineItems.Count > 0)
        {
            context.BillingInvoiceLineItems.RemoveRange(invoice.LineItems);
        }

        invoice.ClearLineItemsForDraft();
        invoice.UpdateDraftMetadata(
            request.WorkflowType,
            request.Purpose,
            request.BillingPeriodStartUtc,
            request.BillingPeriodEndUtc,
            request.DueAtUtc,
            request.Notes,
            request.InternalNotes,
            calc.IsTaxInclusive,
            calc.TaxRateSnapshot);

        foreach (var line in calc.Lines)
        {
            var added = invoice.AddLineItem(
                line.DescriptionEn,
                line.DescriptionAr,
                line.Quantity,
                line.UnitPrice,
                line.DiscountAmount,
                line.TaxAmount,
                line.PlanId,
                line.PlanPriceId);
            context.BillingInvoiceLineItems.Add(added);
        }

        invoice.ApplyCalculatedTotals(calc.Subtotal, calc.DiscountTotal, calc.TaxableAmount, calc.TaxTotal, calc.Total);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingInvoiceDraftUpdated,
                EntityType: "BillingInvoice",
                EntityId: invoice.Id.ToString(),
                PreviousValues: new Dictionary<string, object?> { ["Total"] = previousTotal },
                NewValues: new Dictionary<string, object?> { ["Total"] = invoice.Total },
                EventKey: HistoryEventKeys.BillingInvoiceDraftUpdated,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: invoice.InvoiceNumber,
                Scope: HistoryScope.Platform,
                TenantId: invoice.TenantId),
            saveChanges: false,
            ct: ct);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict("Invoice was modified by another administrator. Please reload and try again.");
        }

        return GetBillingInvoiceByIdQueryHandler.MapDetail(invoice, [], []);
    }
}
