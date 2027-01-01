using System.Globalization;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Common.Interfaces.Billing;

/// <summary>Required provider evidence before a Paymob transaction can fund an invoice.</summary>
public static class PaymobPaymentEvidenceValidator
{
    public static bool IsValid(BillingPayment payment, string? configuredIntegrationId, PaymentConfirmationRequest evidence)
    {
        if (evidence.VerifiedOutcome != PaymentAttemptStatus.Succeeded
            || !IsPositiveProviderId(evidence.ExternalPaymentId)
            || !IsPositiveProviderId(evidence.ExternalOrderId)
            || string.IsNullOrWhiteSpace(evidence.VerifiedMerchantOrderId)
            || !IsPositiveProviderId(evidence.VerifiedIntegrationId)
            || !IsPositiveProviderId(configuredIntegrationId)
            || evidence.VerifiedEnvironment != payment.Environment
            || evidence.VerifiedAmount != payment.Amount
            || string.IsNullOrWhiteSpace(evidence.VerifiedCurrency)
            || !string.Equals(evidence.VerifiedCurrency, payment.Currency, StringComparison.Ordinal)
            || !string.Equals(evidence.VerifiedIntegrationId, configuredIntegrationId, StringComparison.Ordinal)
            || !(Guid.TryParseExact(evidence.VerifiedMerchantOrderId, "N", out var merchantPaymentId)
                 || Guid.TryParse(evidence.VerifiedMerchantOrderId, out merchantPaymentId))
            || merchantPaymentId != payment.Id)
            return false;

        return (string.IsNullOrWhiteSpace(payment.ExternalPaymentId)
                || string.Equals(payment.ExternalPaymentId, evidence.ExternalPaymentId, StringComparison.Ordinal))
            && (string.IsNullOrWhiteSpace(payment.ExternalOrderId)
                || string.Equals(payment.ExternalOrderId, evidence.ExternalOrderId, StringComparison.Ordinal));
    }

    private static bool IsPositiveProviderId(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
        && id > 0;
}
