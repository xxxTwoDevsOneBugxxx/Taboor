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

        // Even a reported decline must belong to this payment before it may change its status.
        // Communication failures stay Unknown without requiring unavailable evidence.
        if (payment.GatewayKey == "paymob" && verification.Outcome != PaymentAttemptStatus.Unknown)
        {
            var binding = new PaymentConfirmationRequest(
                payment.Id, verification.ExternalTransactionId, verification.ExternalOrderId,
                verification.VerifiedAmount, verification.VerifiedCurrency,
                VerifiedMerchantOrderId: verification.VerifiedMerchantOrderId,
                VerifiedEnvironment: verification.VerifiedEnvironment,
                VerifiedIntegrationId: verification.VerifiedIntegrationId,
                VerifiedOutcome: PaymentAttemptStatus.Succeeded);
            if (!PaymobPaymentEvidenceValidator.IsValid(payment, gatewayConfig.IntegrationId, binding))
            {
                await confirmationProcessor.RecordNonSuccessOutcomeAsync(
                    new PaymentOutcomeRequest(payment.Id, PaymentAttemptStatus.Unknown,
                        verification.ExternalTransactionId, "INVALID_INQUIRY_BINDING",
                        "Paymob inquiry evidence does not match this payment.",
                        currentUserService.UserId), ct);
                throw AppException.Conflict("Paymob inquiry evidence does not match this payment.");
            }
        }

        if (verification.Outcome == PaymentAttemptStatus.Succeeded)
        {
            // Enforce provider identity binding whenever returned by the gateway.
            if (verification.VerifiedEnvironment.HasValue
                && verification.VerifiedEnvironment.Value != payment.Environment)
            {
                await confirmationProcessor.RecordNonSuccessOutcomeAsync(
                    new PaymentOutcomeRequest(
                        PaymentId: payment.Id,
                        AttemptOutcome: PaymentAttemptStatus.Unknown,
                        ExternalAttemptId: verification.ExternalTransactionId,
                        FailureCode: "ENV_MISMATCH",
                        FailureMessageSafe: "Verified transaction environment does not match payment environment.",
                        ActorUserId: currentUserService.UserId),
                    ct);
                throw AppException.Conflict("Verified transaction environment does not match payment environment.");
            }

            if (!string.IsNullOrWhiteSpace(verification.VerifiedIntegrationId)
                && !string.IsNullOrWhiteSpace(gatewayConfig.IntegrationId)
                && !string.Equals(verification.VerifiedIntegrationId, gatewayConfig.IntegrationId, StringComparison.Ordinal))
            {
                await confirmationProcessor.RecordNonSuccessOutcomeAsync(
                    new PaymentOutcomeRequest(
                        PaymentId: payment.Id,
                        AttemptOutcome: PaymentAttemptStatus.Unknown,
                        ExternalAttemptId: verification.ExternalTransactionId,
                        FailureCode: "INTEGRATION_MISMATCH",
                        FailureMessageSafe: "Verified transaction integration ID does not match gateway configuration.",
                        ActorUserId: currentUserService.UserId),
                    ct);
                throw AppException.Conflict("Verified transaction integration ID does not match gateway configuration.");
            }

            if (!string.IsNullOrWhiteSpace(verification.VerifiedMerchantOrderId)
                && (!Guid.TryParseExact(verification.VerifiedMerchantOrderId, "N", out var parsedPaymentId)
                    && !Guid.TryParse(verification.VerifiedMerchantOrderId, out parsedPaymentId)
                    || parsedPaymentId != payment.Id))
            {
                await confirmationProcessor.RecordNonSuccessOutcomeAsync(
                    new PaymentOutcomeRequest(
                        PaymentId: payment.Id,
                        AttemptOutcome: PaymentAttemptStatus.Unknown,
                        ExternalAttemptId: verification.ExternalTransactionId,
                        FailureCode: "MERCHANT_ORDER_MISMATCH",
                        FailureMessageSafe: "Verified transaction merchant order reference does not match payment.",
                        ActorUserId: currentUserService.UserId),
                    ct);
                throw AppException.Conflict("Verified transaction merchant order reference does not match payment.");
            }

            if (!string.IsNullOrWhiteSpace(payment.ExternalOrderId)
                && !string.IsNullOrWhiteSpace(verification.ExternalOrderId)
                && !string.Equals(payment.ExternalOrderId, verification.ExternalOrderId, StringComparison.Ordinal))
            {
                await confirmationProcessor.RecordNonSuccessOutcomeAsync(
                    new PaymentOutcomeRequest(
                        PaymentId: payment.Id,
                        AttemptOutcome: PaymentAttemptStatus.Unknown,
                        ExternalAttemptId: verification.ExternalTransactionId,
                        FailureCode: "ORDER_MISMATCH",
                        FailureMessageSafe: "Verified transaction order ID does not match payment.",
                        ActorUserId: currentUserService.UserId),
                    ct);
                throw AppException.Conflict("Verified transaction order ID does not match payment.");
            }

            var confirmation = new PaymentConfirmationRequest(
                    PaymentId: payment.Id,
                    ExternalPaymentId: payment.GatewayKey == "paymob" ? verification.ExternalTransactionId : verification.ExternalTransactionId ?? payment.ExternalPaymentId,
                    ExternalOrderId: payment.GatewayKey == "paymob" ? verification.ExternalOrderId : verification.ExternalOrderId ?? payment.ExternalOrderId,
                    VerifiedAmount: verification.VerifiedAmount,
                    VerifiedCurrency: verification.VerifiedCurrency,
                    PaidAtUtc: DateTime.UtcNow,
                    ExternalAttemptId: verification.ExternalTransactionId,
                    ActorUserId: currentUserService.UserId,
                    Source: "VerifyCommand",
                    VerifiedMerchantOrderId: verification.VerifiedMerchantOrderId,
                    VerifiedEnvironment: verification.VerifiedEnvironment,
                    VerifiedIntegrationId: verification.VerifiedIntegrationId,
                    VerifiedOutcome: verification.Outcome);

            if (payment.GatewayKey == "paymob"
                && !PaymobPaymentEvidenceValidator.IsValid(payment, gatewayConfig.IntegrationId, confirmation))
            {
                await confirmationProcessor.RecordNonSuccessOutcomeAsync(
                    new PaymentOutcomeRequest(
                        payment.Id, PaymentAttemptStatus.Unknown, verification.ExternalTransactionId,
                        "INCOMPLETE_INQUIRY_EVIDENCE",
                        "Paymob inquiry evidence is incomplete or does not match this payment.",
                        currentUserService.UserId), ct);
                throw AppException.Conflict("Paymob inquiry evidence is incomplete or does not match this payment.");
            }

            await confirmationProcessor.ConfirmPaymentAsync(confirmation, ct);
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
