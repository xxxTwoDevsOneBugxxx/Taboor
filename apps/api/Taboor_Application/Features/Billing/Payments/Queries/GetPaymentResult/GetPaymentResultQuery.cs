using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Payments.Queries.GetPaymentResult;

public sealed record PaymentRedirectResultDto(
    Guid PaymentId,
    string InternalReference,
    PaymentStatus Status,
    decimal Amount,
    string Currency,
    DateTime? PaidAtUtc,
    Guid? InvoiceId,
    string? InvoiceNumber);

public sealed record GetPaymentResultQuery(Guid? PaymentId, string? Reference) : IRequest<PaymentRedirectResultDto>;

public sealed class GetPaymentResultQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetPaymentResultQuery, PaymentRedirectResultDto>
{
    public async Task<PaymentRedirectResultDto> Handle(GetPaymentResultQuery request, CancellationToken ct)
    {
        if (!request.PaymentId.HasValue && string.IsNullOrWhiteSpace(request.Reference))
            throw AppException.Validation(new Dictionary<string, string[]> { ["paymentId"] = ["PaymentId or Reference is required."] });

        var query = context.BillingPayments.AsNoTracking();
        if (request.PaymentId.HasValue)
            query = query.Where(p => p.Id == request.PaymentId.Value);
        else
        {
            var normalized = request.Reference!.Trim();
            query = query.Where(p => p.InternalReference == normalized || p.ExternalOrderId == normalized || p.ExternalPaymentId == normalized);
        }

        var result = await query
            .Select(p => new PaymentRedirectResultDto(
                p.Id,
                p.InternalReference,
                p.Status,
                p.Amount,
                p.Currency,
                p.PaidAtUtc,
                p.InvoiceId,
                p.Invoice != null ? p.Invoice.InvoiceNumber : null))
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Payment was not found.");

        return result;
    }
}
