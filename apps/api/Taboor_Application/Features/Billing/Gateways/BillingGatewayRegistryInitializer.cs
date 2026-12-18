using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Common;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Gateways;

/// <summary>
/// Idempotent startup initializer for default payment gateway records.
/// Creates missing Paymob Test/Live rows and synchronizes persisted capability flags
/// with the Paymob adapter's verified capabilities without altering credentials,
/// configuration metadata, or enablement state.
/// </summary>
public static class BillingGatewayRegistryInitializer
{
    internal const bool PaymobSupportsCheckout = true;
    internal const bool PaymobSupportsPaymentLinks = true;
    internal const bool PaymobSupportsWebhooks = true;
    internal const bool PaymobSupportsTokenization = false;
    internal const bool PaymobSupportsSavedCardCharge = false;
    internal const bool PaymobSupportsRefunds = false;
    internal const bool PaymobSupportsReconciliation = true;

    public static async Task EnsureInitializedAsync(IApplicationDbContext context, CancellationToken ct = default)
    {
        var existingGateways = await context.PaymentGateways
            .Where(g => g.Key == "paymob")
            .ToListAsync(ct);

        var existingEnvs = existingGateways.Select(g => g.Environment).ToHashSet();
        var toAdd = new List<PaymentGateway>();

        if (!existingEnvs.Contains(BillingEnvironment.Test))
        {
            toAdd.Add(CreatePaymobGateway(
                BillingEnvironment.Test,
                "Paymob (Test Mode)",
                "باي موب (وضع الاختبار)"));
        }

        if (!existingEnvs.Contains(BillingEnvironment.Live))
        {
            toAdd.Add(CreatePaymobGateway(
                BillingEnvironment.Live,
                "Paymob (Live Mode)",
                "باي موب (الوضع الفعلي)"));
        }

        var updatedAny = false;
        foreach (var gateway in existingGateways)
        {
            if (gateway.Environment is not (BillingEnvironment.Test or BillingEnvironment.Live))
                continue;

            if (CapabilitiesMatch(gateway))
                continue;

            gateway.UpdateCapabilities(
                supportsCheckout: PaymobSupportsCheckout,
                supportsPaymentLinks: PaymobSupportsPaymentLinks,
                supportsWebhooks: PaymobSupportsWebhooks,
                supportsTokenization: PaymobSupportsTokenization,
                supportsSavedCardCharge: PaymobSupportsSavedCardCharge,
                supportsRefunds: PaymobSupportsRefunds,
                supportsReconciliation: PaymobSupportsReconciliation);
            updatedAny = true;
        }

        if (toAdd.Count == 0 && !updatedAny)
            return;

        if (toAdd.Count > 0)
            context.PaymentGateways.AddRange(toAdd);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (BillingSqlExceptionClassifier.IsUniqueConstraintViolation(ex))
        {
            if (context is DbContext db)
            {
                foreach (var item in toAdd)
                {
                    db.Entry(item).State = EntityState.Detached;
                }
            }

            // Re-query authoritative persisted state to confirm required gateway records actually exist.
            var persistedEnvs = await context.PaymentGateways
                .AsNoTracking()
                .Where(g => g.Key == "paymob")
                .Select(g => g.Environment)
                .ToListAsync(ct);

            if (!persistedEnvs.Contains(BillingEnvironment.Test) || !persistedEnvs.Contains(BillingEnvironment.Live))
            {
                throw new InvalidOperationException("Payment gateway registry initialization could not verify required Test and Live Paymob records.");
            }
        }
    }

    private static bool CapabilitiesMatch(PaymentGateway gateway) =>
        gateway.SupportsCheckout == PaymobSupportsCheckout &&
        gateway.SupportsPaymentLinks == PaymobSupportsPaymentLinks &&
        gateway.SupportsWebhooks == PaymobSupportsWebhooks &&
        gateway.SupportsTokenization == PaymobSupportsTokenization &&
        gateway.SupportsSavedCardCharge == PaymobSupportsSavedCardCharge &&
        gateway.SupportsRefunds == PaymobSupportsRefunds &&
        gateway.SupportsReconciliation == PaymobSupportsReconciliation;

    private static PaymentGateway CreatePaymobGateway(
        BillingEnvironment environment,
        string displayNameEn,
        string displayNameAr)
    {
        return PaymentGateway.Create(
            key: "paymob",
            displayNameEn: displayNameEn,
            displayNameAr: displayNameAr,
            environment: environment,
            isEnabled: false,
            isDefault: false,
            supportsCheckout: PaymobSupportsCheckout,
            supportsPaymentLinks: PaymobSupportsPaymentLinks,
            supportsWebhooks: PaymobSupportsWebhooks,
            supportsTokenization: PaymobSupportsTokenization,
            supportsSavedCardCharge: PaymobSupportsSavedCardCharge,
            supportsRefunds: PaymobSupportsRefunds,
            supportsReconciliation: PaymobSupportsReconciliation);
    }
}
