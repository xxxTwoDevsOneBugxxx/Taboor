using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Receipts.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Receipts.Queries.GetBillingReceipts;

public sealed record GetBillingReceiptsQuery(
    int PageNumber = 1,
    int PageSize = 20,
    Guid? TenantId = null,
    Guid? InvoiceId = null,
    BillingEnvironment? Environment = null,
    string? Currency = null,
    string? Search = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null) : IRequest<PagedResult<BillingReceiptDto>>;

public sealed class GetBillingReceiptsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBillingReceiptsQuery, PagedResult<BillingReceiptDto>>
{
    public async Task<PagedResult<BillingReceiptDto>> Handle(GetBillingReceiptsQuery request, CancellationToken ct)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = context.BillingReceipts.AsNoTracking();

        if (request.TenantId.HasValue)
            query = query.Where(r => r.TenantId == request.TenantId.Value);
        if (request.InvoiceId.HasValue)
            query = query.Where(r => r.InvoiceId == request.InvoiceId.Value);
        if (request.Environment.HasValue)
            query = query.Where(r => r.Environment == request.Environment.Value);
        if (!string.IsNullOrWhiteSpace(request.Currency))
        {
            var cur = request.Currency.Trim().ToUpperInvariant();
            query = query.Where(r => r.Currency == cur);
        }
        if (request.FromUtc.HasValue)
            query = query.Where(r => r.IssuedAtUtc >= request.FromUtc.Value);
        if (request.ToUtc.HasValue)
            query = query.Where(r => r.IssuedAtUtc <= request.ToUtc.Value);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(r =>
                r.ReceiptNumber.Contains(term)
                || r.Invoice.InvoiceNumber.Contains(term)
                || (r.TenantNameSnapshot != null && r.TenantNameSnapshot.Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(r => r.IssuedAtUtc)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new BillingReceiptDto(
                r.Id,
                r.TenantId,
                r.InvoiceId,
                r.PaymentId,
                r.ReceiptNumber,
                r.Invoice.InvoiceNumber,
                r.Environment,
                r.Currency,
                r.Amount,
                r.PaymentMethodSnapshot,
                r.PaymentReferenceSnapshot,
                r.PaymentDateUtc,
                r.IssuedAtUtc,
                r.TenantNameSnapshot,
                r.IssuerNameEnSnapshot,
                r.IssuerNameArSnapshot))
            .ToListAsync(ct);

        return new PagedResult<BillingReceiptDto>(items, totalCount, pageNumber, pageSize);
    }
}
