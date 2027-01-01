using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;

namespace Taboor_Application.Features.Billing.Payments.Queries.GetPaymentProof;

public sealed record PaymentProofDownloadDto(Stream Stream, string ContentType, string FileName);

public sealed record GetPaymentProofQuery(Guid PaymentId) : IRequest<PaymentProofDownloadDto>;

public sealed class GetPaymentProofQueryHandler(
    IApplicationDbContext context,
    IBillingProofStorage proofStorage)
    : IRequestHandler<GetPaymentProofQuery, PaymentProofDownloadDto>
{
    public async Task<PaymentProofDownloadDto> Handle(GetPaymentProofQuery request, CancellationToken ct)
    {
        var proofPath = await context.BillingPayments
            .AsNoTracking()
            .Where(p => p.Id == request.PaymentId)
            .Select(p => p.ProofStoragePath)
            .FirstOrDefaultAsync(ct);

        if (string.IsNullOrWhiteSpace(proofPath))
            throw AppException.NotFound("Payment proof was not found.");

        var opened = await proofStorage.OpenReadAsync(proofPath, ct)
            ?? throw AppException.NotFound("Payment proof file was not found.");

        return new PaymentProofDownloadDto(opened.Stream, opened.ContentType, opened.DownloadFileName);
    }
}
