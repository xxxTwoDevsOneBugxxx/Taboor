using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Common;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Gateways;

/// <summary>
/// Idempotent startup initializer for default payment gateway records.
/// Keeps unverified provider capabilities conservatively disabled until Step 06 verification.
/// </summary>
public static class BillingGatewayRegistryInitializer
{
    public static async Task EnsureInitializedAsync(IApplicationDbContext context, CancellationToken ct = default)
    {
        var existingEnvs = await context.PaymentGateways
            .AsNoTracking()
            .Where(g => g.Key == "paymob")
            .Select(g => g.Environment)
            .ToListAsync(ct);

        var toAdd = new List<PaymentGateway>();

        if (!existingEnvs.Contains(BillingEnvironment.Test))
        {
            toAdd.Add(CreateUnverifiedPaymobGateway(
                BillingEnvironment.Test,
                "Paymob (Test Mode)",
                "باي موب (وضع الاختبار)"));
        }

        if (!existingEnvs.Contains(BillingEnvironment.Live))
        {
            toAdd.Add(CreateUnverifiedPaymobGateway(
                BillingEnvironment.Live,
                "Paymob (Live Mode)",
                "باي موب (الوضع الفعلي)"));
        }

        if (toAdd.Count == 0)
            return;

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

    private static PaymentGateway CreateUnverifiedPaymobGateway(
        BillingEnvironment environment,
        string displayNameEn,
        string displayNameAr)
    {
        // Capabilities remain conservatively disabled (false = not yet verified/enabled in Step 06).
        return PaymentGateway.Create(
            key: "paymob",
            displayNameEn: displayNameEn,
            displayNameAr: displayNameAr,
            environment: environment,
            isEnabled: false,
            isDefault: false,
            supportsCheckout: false,
            supportsPaymentLinks: false,
            supportsWebhooks: false,
            supportsTokenization: false,
            supportsSavedCardCharge: false,
            supportsRefunds: false,
            supportsReconciliation: false);
    }
}
