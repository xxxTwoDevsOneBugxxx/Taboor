using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Refunds.Common;

public static class BillingRefundEvidenceValidator
{
    public static bool ClassifyRefundPayment(BillingWorkflowType workflowType, string? gatewayKey)
    {
        var isManualGateway = string.Equals(gatewayKey, "manual", StringComparison.OrdinalIgnoreCase);

        return workflowType switch
        {
            BillingWorkflowType.Manual when isManualGateway => false,
            BillingWorkflowType.Manual => throw AppException.Conflict(
                "Inconsistent payment classification: Manual workflow cannot use an online gateway key."),
            BillingWorkflowType.AutomaticOnline or BillingWorkflowType.OnlinePaymentLink when !isManualGateway => true,
            BillingWorkflowType.AutomaticOnline or BillingWorkflowType.OnlinePaymentLink => throw AppException.Conflict(
                "Inconsistent payment classification: Online workflow cannot use the manual gateway key."),
            _ => throw AppException.Conflict(
                $"Payments in '{workflowType}' workflow cannot be refunded.")
        };
    }

    public static bool ClassifyRefundPayment(BillingPayment payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        return ClassifyRefundPayment(payment.WorkflowType, payment.GatewayKey);
    }

    public static (bool IsValid, string? MismatchReason) ValidateConfirmedEvidence(
        BillingRefund refund,
        BillingPayment payment,
        PaymentGateway? gateway,
        GatewayRefundResult result,
        string? recordedExternalRefundId)
    {
        if (result.Outcome != RefundStatus.Confirmed)
            return (false, $"Provider refund outcome is '{result.Outcome}', not Confirmed.");

        return ValidateAuthoritativeBinding(
            refund,
            payment,
            gateway,
            result,
            recordedExternalRefundId,
            requireExternalRefundId: true);
    }

    public static (bool IsValid, string? MismatchReason) ValidateFailedEvidence(
        BillingRefund refund,
        BillingPayment payment,
        PaymentGateway? gateway,
        GatewayRefundResult result,
        string? recordedExternalRefundId)
    {
        if (result.Outcome != RefundStatus.Failed)
            return (false, $"Provider refund outcome is '{result.Outcome}', not Failed.");

        return ValidateAuthoritativeBinding(
            refund,
            payment,
            gateway,
            result,
            recordedExternalRefundId,
            requireExternalRefundId: false);
    }

    private static (bool IsValid, string? MismatchReason) ValidateAuthoritativeBinding(
        BillingRefund refund,
        BillingPayment payment,
        PaymentGateway? gateway,
        GatewayRefundResult result,
        string? recordedExternalRefundId,
        bool requireExternalRefundId)
    {
        if (gateway is null)
            return (false, "Gateway configuration not found.");

        if (requireExternalRefundId && string.IsNullOrWhiteSpace(result.ExternalRefundId))
            return (false, "Provider did not return an authoritative ExternalRefundId.");

        if (!string.IsNullOrWhiteSpace(recordedExternalRefundId))
        {
            if (string.IsNullOrWhiteSpace(result.ExternalRefundId)
                || !string.Equals(result.ExternalRefundId.Trim(), recordedExternalRefundId.Trim(), StringComparison.Ordinal))
            {
                return (false, "Provider ExternalRefundId does not match the recorded refund reference.");
            }
        }

        if (string.IsNullOrWhiteSpace(payment.ExternalPaymentId)
            || string.IsNullOrWhiteSpace(result.OriginalExternalTransactionId)
            || !string.Equals(result.OriginalExternalTransactionId.Trim(), payment.ExternalPaymentId.Trim(), StringComparison.Ordinal))
        {
            return (false, "Provider OriginalExternalTransactionId does not match the original payment reference.");
        }

        if (!result.VerifiedAmount.HasValue || BillingMoney.Round(result.VerifiedAmount.Value) != refund.Amount)
        {
            return (false, "Provider verified refund amount does not match the requested refund amount.");
        }

        if (string.IsNullOrWhiteSpace(result.VerifiedCurrency)
            || !string.Equals(result.VerifiedCurrency.Trim(), refund.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return (false, "Provider verified currency does not match the refund currency.");
        }

        if (!result.VerifiedEnvironment.HasValue || result.VerifiedEnvironment.Value != refund.Environment)
        {
            return (false, "Provider verified environment does not match the refund environment.");
        }

        // HIGH-01: Mandatory authoritative merchant identity verification for online refunds.
        if (string.IsNullOrWhiteSpace(gateway.MerchantId))
        {
            return (false, "Gateway MerchantId is not configured; authoritative merchant verification is impossible.");
        }

        if (string.IsNullOrWhiteSpace(result.VerifiedMerchantId)
            || !string.Equals(result.VerifiedMerchantId.Trim(), gateway.MerchantId.Trim(), StringComparison.Ordinal))
        {
            return (false, "Provider verified merchant account does not match the configured gateway merchant.");
        }

        // HIGH-02: Authoritative internal refund operation correlation.
        var hasProvidedInternalId = !string.IsNullOrWhiteSpace(result.VerifiedInternalRefundId);
        var hasValidInternalId = false;
        if (hasProvidedInternalId)
        {
            if (!Guid.TryParse(result.VerifiedInternalRefundId!.Trim(), out var parsedInternalId)
                || parsedInternalId != refund.Id)
            {
                return (false, "Provider VerifiedInternalRefundId does not match this internal refund operation.");
            }
            hasValidInternalId = true;
        }

        var hasProvidedIdemKey = !string.IsNullOrWhiteSpace(result.VerifiedIdempotencyKey);
        var hasValidIdemKey = false;
        if (hasProvidedIdemKey)
        {
            if (string.IsNullOrWhiteSpace(refund.IdempotencyKey)
                || !string.Equals(result.VerifiedIdempotencyKey!.Trim(), refund.IdempotencyKey.Trim(), StringComparison.Ordinal))
            {
                return (false, "Provider VerifiedIdempotencyKey does not match this refund's idempotency key.");
            }
            hasValidIdemKey = true;
        }

        if (!hasValidInternalId && !hasValidIdemKey)
        {
            return (false, "Provider refund evidence lacks authoritative internal refund operation correlation.");
        }

        return (true, null);
    }
}
