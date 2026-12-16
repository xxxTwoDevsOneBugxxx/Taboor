using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoiceById;

public sealed class GetBillingInvoiceByIdQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBillingInvoiceByIdQuery, BillingInvoiceDetailDto>
{
    public async Task<BillingInvoiceDetailDto> Handle(GetBillingInvoiceByIdQuery request, CancellationToken ct)
    {
        var invoice = await context.BillingInvoices
            .AsNoTracking()
            .Include(i => i.LineItems)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        var receipts = await context.BillingReceipts
            .AsNoTracking()
            .Where(r => r.InvoiceId == invoice.Id)
            .OrderByDescending(r => r.IssuedAtUtc)
            .Select(r => new RelatedReceiptSummaryDto(
                r.Id,
                r.ReceiptNumber,
                r.Amount,
                r.Currency,
                r.IssuedAtUtc))
            .ToListAsync(ct);

        var creditNotes = await context.BillingCreditNotes
            .AsNoTracking()
            .Where(c => c.InvoiceId == invoice.Id)
            .OrderByDescending(c => c.IssuedAtUtc)
            .Select(c => new RelatedCreditNoteSummaryDto(
                c.Id,
                c.CreditNoteNumber,
                c.Amount,
                c.Currency,
                c.Reason,
                c.IssuedAtUtc))
            .ToListAsync(ct);

        return MapDetail(invoice, receipts, creditNotes);
    }

    internal static BillingInvoiceDetailDto MapDetail(
        BillingInvoice invoice,
        IReadOnlyList<RelatedReceiptSummaryDto> receipts,
        IReadOnlyList<RelatedCreditNoteSummaryDto> creditNotes)
    {
        var lines = invoice.LineItems
            .OrderBy(l => l.SortOrder)
            .Select(l => new BillingInvoiceLineItemDto(
                l.Id,
                l.SortOrder,
                l.DescriptionEn,
                l.DescriptionAr,
                l.Quantity,
                l.UnitPrice,
                l.DiscountAmount,
                l.TaxAmount,
                l.LineTotal,
                l.Currency,
                l.PlanId,
                l.PlanPriceId))
            .ToList();

        return new BillingInvoiceDetailDto(
            invoice.Id,
            invoice.TenantId,
            invoice.TenantSubscriptionId,
            invoice.InvoiceNumber,
            invoice.Status,
            invoice.Environment,
            invoice.WorkflowType,
            invoice.Purpose,
            invoice.Currency,
            invoice.Subtotal,
            invoice.DiscountTotal,
            invoice.TaxableAmount,
            invoice.TaxTotal,
            invoice.Total,
            invoice.AmountPaid,
            invoice.OutstandingBalance,
            invoice.IsTaxInclusive,
            invoice.TaxRateSnapshot,
            invoice.PaymentTermsDaysSnapshot,
            invoice.SettingsVersionSnapshot,
            invoice.TenantNameSnapshot,
            invoice.TenantEmailSnapshot,
            invoice.TenantPhoneSnapshot,
            invoice.TenantAddressSnapshot,
            invoice.PlanNameSnapshot,
            invoice.BillingPeriodStartUtc,
            invoice.BillingPeriodEndUtc,
            invoice.IssuerNameEnSnapshot,
            invoice.IssuerNameArSnapshot,
            invoice.IssuerAddressEnSnapshot,
            invoice.IssuerAddressArSnapshot,
            invoice.IssuerCommercialRegSnapshot,
            invoice.IssuerTaxRegSnapshot,
            invoice.IssuerEmailSnapshot,
            invoice.IssuerPhoneSnapshot,
            invoice.IssuedAtUtc,
            invoice.DueAtUtc,
            invoice.PaidAtUtc,
            invoice.VoidedAtUtc,
            invoice.VoidReason,
            invoice.Notes,
            invoice.InternalNotes,
            invoice.CreatedByUserId,
            invoice.IssuedByUserId,
            invoice.VoidedByUserId,
            invoice.CreatedAtUtc,
            invoice.UpdatedAtUtc,
            invoice.ConcurrencyStamp,
            lines,
            receipts,
            creditNotes);
    }
}
