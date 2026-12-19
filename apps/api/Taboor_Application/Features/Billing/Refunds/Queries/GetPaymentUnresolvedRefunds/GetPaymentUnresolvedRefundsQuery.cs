using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Refunds.Queries.GetPaymentUnresolvedRefunds;

public sealed record UnresolvedRefundItemDto(
    Guid Id,
    Guid PaymentId,
    Guid? InvoiceId,
    RefundStatus Status,
    string Currency,
    decimal Amount,
    string Reason,
    string? ExternalRefundId,
    string? IdempotencyKey,
    DateTime RequestedAtUtc);

public sealed record PaymentUnresolvedRefundsSummaryDto(
    Guid PaymentId,
    Guid TenantId,
    BillingEnvironment Environment,
    bool HasUnresolvedRefunds,
    int UnresolvedCount,
    IReadOnlyList<UnresolvedRefundItemDto> UnresolvedRefunds,
    string? CheckedIdempotencyKey,
    RefundStatus? CheckedIdempotencyKeyStatus,
    Guid? CheckedIdempotencyKeyRefundId);

public sealed record GetPaymentUnresolvedRefundsQuery(
    Guid PaymentId,
    string? IdempotencyKey = null) : IRequest<PaymentUnresolvedRefundsSummaryDto>;

public sealed class GetPaymentUnresolvedRefundsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetPaymentUnresolvedRefundsQuery, PaymentUnresolvedRefundsSummaryDto>
{
    public async Task<PaymentUnresolvedRefundsSummaryDto> Handle(
        GetPaymentUnresolvedRefundsQuery request,
        CancellationToken ct)
    {
        await using var tx = await context.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var payment = await context.BillingPayments
            .AsNoTracking()
            .Where(p => p.Id == request.PaymentId)
            .Select(p => new { p.Id, p.TenantId, p.Environment })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Payment was not found.");

        var unresolvedBase = context.BillingRefunds
            .AsNoTracking()
            .Where(r => r.PaymentId == payment.Id
                && r.TenantId == payment.TenantId
                && r.Environment == payment.Environment
                && (r.Status == RefundStatus.Requested
                    || r.Status == RefundStatus.Pending
                    || r.Status == RefundStatus.Unknown));

        var unresolvedCount = await unresolvedBase.CountAsync(ct);

        var unresolvedItems = await unresolvedBase
            .OrderByDescending(r => r.RequestedAtUtc)
            .Take(50)
            .Select(r => new UnresolvedRefundItemDto(
                r.Id,
                r.PaymentId,
                r.InvoiceId,
                r.Status,
                r.Currency,
                r.Amount,
                r.Reason,
                r.ExternalRefundId,
                r.IdempotencyKey,
                r.RequestedAtUtc))
            .ToListAsync(ct);

        var trimmedKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? null
            : request.IdempotencyKey.Trim();

        RefundStatus? checkedStatus = null;
        Guid? checkedRefundId = null;

        if (trimmedKey is not null)
        {
            var matchedByKey = await context.BillingRefunds
                .AsNoTracking()
                .Where(r => r.PaymentId == payment.Id
                    && r.TenantId == payment.TenantId
                    && r.Environment == payment.Environment
                    && r.IdempotencyKey == trimmedKey)
                .Select(r => new { r.Id, r.Status })
                .FirstOrDefaultAsync(ct);

            if (matchedByKey is not null)
            {
                checkedStatus = matchedByKey.Status;
                checkedRefundId = matchedByKey.Id;
            }
        }

        await tx.CommitAsync(ct);

        var effectiveCount = Math.Max(unresolvedCount, unresolvedItems.Count);

        return new PaymentUnresolvedRefundsSummaryDto(
            payment.Id,
            payment.TenantId,
            payment.Environment,
            HasUnresolvedRefunds: effectiveCount > 0,
            UnresolvedCount: effectiveCount,
            UnresolvedRefunds: unresolvedItems,
            CheckedIdempotencyKey: trimmedKey,
            CheckedIdempotencyKeyStatus: checkedStatus,
            CheckedIdempotencyKeyRefundId: checkedRefundId);
    }
}
