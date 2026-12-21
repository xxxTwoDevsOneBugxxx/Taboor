using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Billing.Payments.DTOs;

namespace Taboor_Application.Features.Billing.Payments.Queries.GetBillingPayments;

public sealed class GetBillingPaymentsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBillingPaymentsQuery, PagedResult<BillingPaymentListItemDto>>
{
    public async Task<PagedResult<BillingPaymentListItemDto>> Handle(
        GetBillingPaymentsQuery request,
        CancellationToken ct)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = context.BillingPayments.AsNoTracking();

        if (request.TenantId.HasValue)
            query = query.Where(p => p.TenantId == request.TenantId.Value);
        if (request.InvoiceId.HasValue)
            query = query.Where(p => p.InvoiceId == request.InvoiceId.Value);
        if (request.Status.HasValue)
            query = query.Where(p => p.Status == request.Status.Value);
        if (request.Environment.HasValue)
            query = query.Where(p => p.Environment == request.Environment.Value);
        if (request.WorkflowType.HasValue)
            query = query.Where(p => p.WorkflowType == request.WorkflowType.Value);
        if (!string.IsNullOrWhiteSpace(request.GatewayKey))
        {
            var gateway = request.GatewayKey.Trim().ToLowerInvariant();
            query = query.Where(p => p.GatewayKey == gateway);
        }
        if (request.FromUtc.HasValue)
            query = query.Where(p => p.CreatedAtUtc >= request.FromUtc.Value);
        if (request.ToUtc.HasValue)
            query = query.Where(p => p.CreatedAtUtc <= request.ToUtc.Value);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(p =>
                p.InternalReference.Contains(term) ||
                (p.ExternalPaymentId != null && p.ExternalPaymentId.Contains(term)) ||
                (p.ExternalOrderId != null && p.ExternalOrderId.Contains(term)) ||
                p.Tenant.Name.Contains(term) ||
                (p.Invoice != null && p.Invoice.InvoiceNumber.Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        query = request.SortDescending
            ? query.OrderByDescending(p => p.CreatedAtUtc)
            : query.OrderBy(p => p.CreatedAtUtc);

        var items = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new BillingPaymentListItemDto(
                p.Id,
                p.TenantId,
                p.Tenant.Name,
                p.InvoiceId,
                p.Invoice != null ? p.Invoice.InvoiceNumber : null,
                p.TenantSubscriptionId,
                p.GatewayKey,
                p.Environment,
                p.WorkflowType,
                p.ManualPaymentMethod,
                p.Status,
                p.Currency,
                p.Amount,
                p.RefundedAmount,
                p.InternalReference,
                p.ExternalPaymentId,
                p.ExternalOrderId,
                p.PaidAtUtc,
                p.CreatedAtUtc,
                p.ConcurrencyStamp))
            .ToListAsync(ct);

        return new PagedResult<BillingPaymentListItemDto>(items, totalCount, pageNumber, pageSize);
    }
}
