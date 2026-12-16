using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Payments.DTOs;
using Taboor_Application.Features.Billing.Payments.Queries.GetBillingPaymentById;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Payments.Commands.VerifyBillingPayment;

public sealed class VerifyBillingPaymentCommandHandler(
    IApplicationDbContext context,
    IPaymentGatewayRegistry gatewayRegistry,
    IPaymentConfirmationProcessor confirmationProcessor,
    ICurrentUserService currentUserService,
    ISender sender)
    : IRequestHandler<VerifyBillingPaymentCommand, BillingPaymentDetailDto>
{
    public async Task<BillingPaymentDetailDto> Handle(VerifyBillingPaymentCommand request, CancellationToken ct)
    {
        var payment = await context.BillingPayments
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PaymentId, ct)
            ?? throw AppException.NotFound("Payment was not found.");

        if (payment.WorkflowType == BillingWorkflowType.Manual)
            throw AppException.Conflict("Manual payments cannot be verified against an online gateway.");

        if (payment.Status is PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded)
            return await sender.Send(new GetBillingPaymentByIdQuery(payment.Id), ct);

        var externalRef = payment.ExternalPaymentId ?? payment.ExternalOrderId;
        if (string.IsNullOrWhiteSpace(externalRef))
            throw AppException.Conflict("Payment does not have an external gateway transaction or order reference to verify.");

        var gatewayConfig = await context.PaymentGateways
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Key == payment.GatewayKey && g.Environment == payment.Environment, ct);

        if (gatewayConfig is null || !gatewayConfig.IsEnabled)
            throw AppException.Conflict($"Payment gateway '{payment.GatewayKey}' is not enabled for '{payment.Environment}'.");

        var provider = gatewayRegistry.GetProvider(payment.GatewayKey)
            ?? throw AppException.Conflict($"No payment gateway provider adapter is registered for '{payment.GatewayKey}'.");

        var verification = await provider.VerifyTransactionAsync(externalRef, payment.Environment, ct);

        if (verification.Outcome == PaymentAttemptStatus.Succeeded)
        {
            await confirmationProcessor.ConfirmPaymentAsync(
                new PaymentConfirmationRequest(
                    PaymentId: payment.Id,
                    ExternalPaymentId: verification.ExternalTransactionId ?? payment.ExternalPaymentId,
                    ExternalOrderId: verification.ExternalOrderId ?? payment.ExternalOrderId,
                    VerifiedAmount: verification.VerifiedAmount,
                    VerifiedCurrency: verification.VerifiedCurrency,
                    PaidAtUtc: DateTime.UtcNow,
                    ExternalAttemptId: verification.ExternalTransactionId,
                    ActorUserId: currentUserService.UserId,
                    Source: "VerifyCommand"),
                ct);
        }
        else
        {
            await confirmationProcessor.RecordNonSuccessOutcomeAsync(
                new PaymentOutcomeRequest(
                    PaymentId: payment.Id,
                    AttemptOutcome: verification.Outcome,
                    ExternalAttemptId: verification.ExternalTransactionId,
                    FailureCode: verification.FailureCode,
                    FailureMessageSafe: verification.FailureMessageSafe,
                    ActorUserId: currentUserService.UserId),
                ct);
        }

        return await sender.Send(new GetBillingPaymentByIdQuery(payment.Id), ct);
    }
}
