using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Payments.DTOs;

namespace Taboor_Application.Features.Billing.Payments.Queries.GetBillingPaymentById;

public sealed class GetBillingPaymentByIdQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBillingPaymentByIdQuery, BillingPaymentDetailDto>
{
    public async Task<BillingPaymentDetailDto> Handle(GetBillingPaymentByIdQuery request, CancellationToken ct)
    {
        var payment = await context.BillingPayments
            .AsNoTracking()
            .Where(p => p.Id == request.Id)
            .Select(p => new
            {
                p.Id,
                p.TenantId,
                TenantName = p.Tenant.Name,
                p.InvoiceId,
                InvoiceNumber = p.Invoice != null ? p.Invoice.InvoiceNumber : null,
                p.TenantSubscriptionId,
                p.PaymentGatewayId,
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
                p.IdempotencyKey,
                p.PaidAtUtc,
                p.RecordedByUserId,
                p.Notes,
                HasProof = p.ProofStoragePath != null && p.ProofStoragePath != "",
                p.CreatedAtUtc,
                p.UpdatedAtUtc,
                p.ConcurrencyStamp,
                Attempts = p.Attempts
                    .OrderBy(a => a.AttemptNumber)
                    .Select(a => new BillingPaymentAttemptDto(
                        a.Id,
                        a.AttemptNumber,
                        a.Status,
                        a.Currency,
                        a.Amount,
                        a.ExternalAttemptId,
                        a.FailureCode,
                        a.FailureMessageSafe,
                        a.AttemptedAtUtc))
                    .ToList(),
                Allocations = p.Allocations
                    .OrderBy(a => a.AllocatedAtUtc)
                    .Select(a => new BillingPaymentAllocationDto(
                        a.Id,
                        a.InvoiceId,
                        a.Invoice.InvoiceNumber,
                        a.Currency,
                        a.AllocatedAmount,
                        a.AllocatedAtUtc,
                        a.AllocatedByUserId))
                    .ToList()
            })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Payment was not found.");

        var receipt = await context.BillingReceipts
            .AsNoTracking()
            .Where(r => r.PaymentId == payment.Id)
            .Select(r => new { r.Id, r.ReceiptNumber })
            .FirstOrDefaultAsync(ct);

        return new BillingPaymentDetailDto(
            payment.Id,
            payment.TenantId,
            payment.TenantName,
            payment.InvoiceId,
            payment.InvoiceNumber,
            payment.TenantSubscriptionId,
            payment.PaymentGatewayId,
            payment.GatewayKey,
            payment.Environment,
            payment.WorkflowType,
            payment.ManualPaymentMethod,
            payment.Status,
            payment.Currency,
            payment.Amount,
            payment.RefundedAmount,
            payment.InternalReference,
            payment.ExternalPaymentId,
            payment.ExternalOrderId,
            payment.IdempotencyKey,
            payment.PaidAtUtc,
            payment.RecordedByUserId,
            payment.Notes,
            payment.HasProof,
            payment.CreatedAtUtc,
            payment.UpdatedAtUtc,
            payment.ConcurrencyStamp,
            payment.Attempts,
            payment.Allocations,
            receipt?.Id,
            receipt?.ReceiptNumber);
    }
}
