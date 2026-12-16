using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingFoundationAuditRemediationRound2Phase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Deterministically initialize authoritative SystemCacheVersions rows (R2-01, R2-03).
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM [dbo].[SystemCacheVersions] WHERE [CacheKey] = N'platform-permissions')
                BEGIN
                    INSERT INTO [dbo].[SystemCacheVersions] ([CacheKey], [Version], [UpdatedAtUtc])
                    VALUES (N'platform-permissions', 1, SYSUTCDATETIME());
                END;

                IF NOT EXISTS (SELECT 1 FROM [dbo].[SystemCacheVersions] WHERE [CacheKey] = N'billing-settings')
                BEGIN
                    INSERT INTO [dbo].[SystemCacheVersions] ([CacheKey], [Version], [UpdatedAtUtc])
                    VALUES (N'billing-settings', 1, SYSUTCDATETIME());
                END;
                """);

            // 2. Provenance-aware correction of existing unverified Paymob capability flags (R2-04).
            // Step 06 provider verification is NOT STARTED; no capability verification evidence exists.
            // Preserves MerchantId, IntegrationId, IframeId, PublicKey, SupportedPaymentMethodsCsv,
            // IsEnabled, IsDefault, DisplayNameEn/Ar, CreatedAtUtc, and all PaymentGatewayCredentials.
            migrationBuilder.Sql("""
                UPDATE [dbo].[PaymentGateways]
                SET [SupportsCheckout] = CAST(0 AS bit),
                    [SupportsPaymentLinks] = CAST(0 AS bit),
                    [SupportsWebhooks] = CAST(0 AS bit),
                    [SupportsTokenization] = CAST(0 AS bit),
                    [SupportsSavedCardCharge] = CAST(0 AS bit),
                    [SupportsRefunds] = CAST(0 AS bit),
                    [SupportsReconciliation] = CAST(0 AS bit),
                    [UpdatedAtUtc] = SYSUTCDATETIME()
                WHERE [Key] = N'paymob'
                  AND (
                       [SupportsCheckout] = CAST(1 AS bit)
                    OR [SupportsPaymentLinks] = CAST(1 AS bit)
                    OR [SupportsWebhooks] = CAST(1 AS bit)
                    OR [SupportsTokenization] = CAST(1 AS bit)
                    OR [SupportsSavedCardCharge] = CAST(1 AS bit)
                    OR [SupportsRefunds] = CAST(1 AS bit)
                    OR [SupportsReconciliation] = CAST(1 AS bit)
                  );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
