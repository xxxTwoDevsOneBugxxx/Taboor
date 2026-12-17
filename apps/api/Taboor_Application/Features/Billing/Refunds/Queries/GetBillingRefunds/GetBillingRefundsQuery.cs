using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Billing.Refunds.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Refunds.Queries.GetBillingRefunds;

public sealed record GetBillingRefundsQuery(
    int PageNumber = 1,
    int PageSize = 20,
    Guid? TenantId = null,
    Guid? PaymentId = null,
    RefundStatus? Status = null,
    BillingEnvironment? Environment = null) : IRequest<PagedResult<BillingRefundDto>>;

public sealed class GetBillingRefundsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBillingRefundsQuery, PagedResult<BillingRefundDto>>
{
    public async Task<PagedResult<BillingRefundDto>> Handle(GetBillingRefundsQuery request, CancellationToken ct)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = context.BillingRefunds.AsNoTracking();
        if (request.TenantId.HasValue) query = query.Where(r => r.TenantId == request.TenantId.Value);
        if (request.PaymentId.HasValue) query = query.Where(r => r.PaymentId == request.PaymentId.Value);
        if (request.Status.HasValue) query = query.Where(r => r.Status == request.Status.Value);
        if (request.Environment.HasValue) query = query.Where(r => r.Environment == request.Environment.Value);

        var total = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(r => r.RequestedAtUtc)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new
            {
                r.Id,
                r.TenantId,
                TenantName = r.Tenant.Name,
                r.PaymentId,
                r.InvoiceId,
                InvoiceNumber = r.Invoice != null ? r.Invoice.InvoiceNumber : null,
                r.GatewayKey,
                r.Environment,
                r.Status,
                r.Currency,
                r.Amount,
                r.Reason,
                r.ExternalRefundId,
                r.RequestedByUserId,
                r.ProcessedByUserId,
                r.RequestedAtUtc,
                r.ConfirmedAtUtc
            })
            .ToListAsync(ct);

        var refundIds = rows.Select(r => r.Id).ToList();
        var creditNotes = await context.BillingCreditNotes
            .AsNoTracking()
            .Where(cn => cn.RefundId.HasValue && refundIds.Contains(cn.RefundId.Value))
            .Select(cn => new { cn.Id, cn.RefundId, cn.CreditNoteNumber })
            .ToListAsync(ct);

        var items = rows.Select(r =>
        {
            var cn = creditNotes.FirstOrDefault(x => x.RefundId == r.Id);
            return new BillingRefundDto(
                r.Id, r.TenantId, r.TenantName, r.PaymentId, r.InvoiceId, r.InvoiceNumber,
                r.GatewayKey, r.Environment, r.Status, r.Currency, r.Amount, r.Reason,
                r.ExternalRefundId, r.RequestedByUserId, r.ProcessedByUserId,
                r.RequestedAtUtc, r.ConfirmedAtUtc, cn?.Id, cn?.CreditNoteNumber);
        }).ToList();

        return new PagedResult<BillingRefundDto>(items, total, pageNumber, pageSize);
    }
}
