using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Invoices.DTOs;

namespace Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoices;

public sealed class GetBillingInvoicesQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBillingInvoicesQuery, PagedResult<BillingInvoiceListItemDto>>
{
    public async Task<PagedResult<BillingInvoiceListItemDto>> Handle(GetBillingInvoicesQuery request, CancellationToken ct)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = context.BillingInvoices.AsNoTracking();

        if (request.TenantId.HasValue)
            query = query.Where(i => i.TenantId == request.TenantId.Value);

        if (request.TenantSubscriptionId.HasValue)
            query = query.Where(i => i.TenantSubscriptionId == request.TenantSubscriptionId.Value);

        if (request.Status.HasValue)
            query = query.Where(i => i.Status == request.Status.Value);

        if (request.Environment.HasValue)
            query = query.Where(i => i.Environment == request.Environment.Value);

        if (request.WorkflowType.HasValue)
            query = query.Where(i => i.WorkflowType == request.WorkflowType.Value);

        if (!string.IsNullOrWhiteSpace(request.Currency))
        {
            var cur = request.Currency.Trim().ToUpperInvariant();
            query = query.Where(i => i.Currency == cur);
        }

        if (request.FromUtc.HasValue)
            query = query.Where(i => i.CreatedAtUtc >= request.FromUtc.Value);

        if (request.ToUtc.HasValue)
            query = query.Where(i => i.CreatedAtUtc <= request.ToUtc.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(i =>
                i.InvoiceNumber.Contains(term)
                || i.TenantNameSnapshot.Contains(term));
        }

        var totalCount = await query.CountAsync(ct);

        query = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("invoicenumber", false) => query.OrderBy(i => i.InvoiceNumber),
            ("invoicenumber", true) => query.OrderByDescending(i => i.InvoiceNumber),
            ("issuedat", false) => query.OrderBy(i => i.IssuedAtUtc).ThenBy(i => i.CreatedAtUtc),
            ("issuedat", true) => query.OrderByDescending(i => i.IssuedAtUtc).ThenByDescending(i => i.CreatedAtUtc),
            ("dueat", false) => query.OrderBy(i => i.DueAtUtc).ThenBy(i => i.CreatedAtUtc),
            ("dueat", true) => query.OrderByDescending(i => i.DueAtUtc).ThenByDescending(i => i.CreatedAtUtc),
            ("total", false) => query.OrderBy(i => i.Total),
            ("total", true) => query.OrderByDescending(i => i.Total),
            ("status", false) => query.OrderBy(i => i.Status),
            ("status", true) => query.OrderByDescending(i => i.Status),
            (_, false) => query.OrderBy(i => i.CreatedAtUtc),
            _ => query.OrderByDescending(i => i.CreatedAtUtc)
        };

        var items = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(i => new BillingInvoiceListItemDto(
                i.Id,
                i.TenantId,
                i.TenantSubscriptionId,
                i.InvoiceNumber,
                i.Status,
                i.Environment,
                i.WorkflowType,
                i.Purpose,
                i.Currency,
                i.Subtotal,
                i.DiscountTotal,
                i.TaxableAmount,
                i.TaxTotal,
                i.Total,
                i.AmountPaid,
                i.OutstandingBalance,
                i.TenantNameSnapshot,
                i.PlanNameSnapshot,
                i.CreatedAtUtc,
                i.IssuedAtUtc,
                i.DueAtUtc,
                i.PaidAtUtc,
                i.ConcurrencyStamp))
            .ToListAsync(ct);

        return new PagedResult<BillingInvoiceListItemDto>(items, totalCount, pageNumber, pageSize);
    }
}
