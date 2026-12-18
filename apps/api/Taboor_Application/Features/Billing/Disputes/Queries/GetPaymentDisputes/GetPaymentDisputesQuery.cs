using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Billing.Disputes.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Disputes.Queries.GetPaymentDisputes;

public sealed record GetPaymentDisputesQuery(
    int PageNumber = 1,
    int PageSize = 20,
    Guid? TenantId = null,
    DisputeStatus? Status = null,
    BillingEnvironment? Environment = null) : IRequest<PagedResult<PaymentDisputeDto>>;

public sealed class GetPaymentDisputesQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetPaymentDisputesQuery, PagedResult<PaymentDisputeDto>>
{
    public async Task<PagedResult<PaymentDisputeDto>> Handle(GetPaymentDisputesQuery request, CancellationToken ct)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = context.PaymentDisputes.AsNoTracking();
        if (request.TenantId.HasValue) query = query.Where(d => d.TenantId == request.TenantId.Value);
        if (request.Status.HasValue) query = query.Where(d => d.Status == request.Status.Value);
        if (request.Environment.HasValue) query = query.Where(d => d.Environment == request.Environment.Value);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(d => d.OpenedAtUtc)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(d => new PaymentDisputeDto(
                d.Id, d.TenantId, d.Tenant.Name, d.PaymentId, d.Environment,
                d.ProviderKey, d.ProviderDisputeId, d.Currency, d.DisputedAmount,
                d.ChargebackFeeAmount, d.Status, d.Reason, d.AdminNotes,
                d.OpenedAtUtc, d.ResolvedAtUtc, d.ConcurrencyStamp,
                d.ReversalAccountingMode, d.OverlappingRefundId, d.OverlappingDisputeId,
                d.OverlappingAmount, d.AccountingEvidenceSource, d.AccountingEvidenceReference,
                d.AccountingJustification, d.AccountingClassifiedAtUtc))
            .ToListAsync(ct);

        return new PagedResult<PaymentDisputeDto>(items, total, pageNumber, pageSize);
    }
}
