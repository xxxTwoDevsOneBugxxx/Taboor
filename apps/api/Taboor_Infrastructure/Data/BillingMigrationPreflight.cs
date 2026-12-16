using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Taboor_Infrastructure.DB;

/// <summary>
/// Controlled pre-migration validation gate for legacy BillingPaymentAttempts records
/// prior to applying CK_BillingPaymentAttempts_PositiveAmount.
/// Never deletes, rounds, or rewrites financial evidence.
/// </summary>
public static class BillingMigrationPreflight
{
    public static async Task EnsureSafeToMigrateAsync(ApplicationDbContext db, CancellationToken ct = default)
    {
        if (db.Database.ProviderName?.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) != true)
        {
            return;
        }

        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose)
        {
            try
            {
                await conn.OpenAsync(ct);
            }
            catch (SqlException ex) when (ex.Number == 4060)
            {
                // Error 4060 = target database does not exist yet (fresh installation before MigrateAsync).
                // Any other connectivity/authentication SqlException fails closed immediately.
                return;
            }
        }

        try
        {
            await using var checkCmd = conn.CreateCommand();
            checkCmd.CommandText = """
                SELECT CASE
                    WHEN OBJECT_ID(N'[dbo].[BillingPaymentAttempts]', N'U') IS NOT NULL
                     AND OBJECT_ID(N'[dbo].[CK_BillingPaymentAttempts_PositiveAmount]', N'C') IS NULL
                    THEN 1 ELSE 0
                END
                """;
            var needsPreflight = Convert.ToInt32(await checkCmd.ExecuteScalarAsync(ct)) == 1;
            if (!needsPreflight)
            {
                return;
            }

            await using var countCmd = conn.CreateCommand();
            countCmd.CommandText = "SELECT COUNT(*) FROM [dbo].[BillingPaymentAttempts] WHERE [Amount] <= 0";
            var invalidCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct));

            if (invalidCount > 0)
            {
                throw new InvalidOperationException(
                    $"Billing migration preflight failed: detected {invalidCount} legacy BillingPaymentAttempts record(s) " +
                    "with Amount <= 0 prior to applying constraint CK_BillingPaymentAttempts_PositiveAmount " +
                    "(migration 20261217122119_AddBillingFoundationAuditRemediationPhase11). " +
                    "All financial evidence has been preserved; obtain an explicit owner-approved data remediation decision before upgrading.");
            }
        }
        finally
        {
            if (shouldClose)
            {
                await conn.CloseAsync();
            }
        }
    }
}
