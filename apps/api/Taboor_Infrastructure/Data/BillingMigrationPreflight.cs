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
            if (needsPreflight)
            {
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

            await EnsureNoDuplicateCreditNoteRefundIdsAsync(conn, ct);
        }
        finally
        {
            if (shouldClose)
            {
                await conn.CloseAsync();
            }
        }
    }

    private static async Task EnsureNoDuplicateCreditNoteRefundIdsAsync(System.Data.Common.DbConnection conn, CancellationToken ct)
    {
        await using var checkCmd = conn.CreateCommand();
        checkCmd.CommandText = """
            SELECT CASE
                WHEN OBJECT_ID(N'[dbo].[BillingCreditNotes]', N'U') IS NOT NULL
                 AND NOT EXISTS (
                     SELECT 1 FROM sys.indexes
                     WHERE name = N'UX_BillingCreditNotes_RefundId'
                       AND object_id = OBJECT_ID(N'[dbo].[BillingCreditNotes]')
                 )
                THEN 1 ELSE 0
            END
            """;
        var needsPreflight = Convert.ToInt32(await checkCmd.ExecuteScalarAsync(ct)) == 1;
        if (!needsPreflight)
        {
            return;
        }

        await using var dupCmd = conn.CreateCommand();
        dupCmd.CommandText = """
            SELECT [RefundId], COUNT(*) AS DuplicateCount
            FROM [dbo].[BillingCreditNotes]
            WHERE [RefundId] IS NOT NULL
            GROUP BY [RefundId]
            HAVING COUNT(*) > 1
            """;

        var conflicts = new List<string>();
        await using var reader = await dupCmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            conflicts.Add($"{reader.GetGuid(0)} (count={reader.GetInt32(1)})");
        }

        if (conflicts.Count > 0)
        {
            throw new InvalidOperationException(
                $"Billing migration preflight failed: detected {conflicts.Count} duplicate non-null RefundId group(s) " +
                $"in BillingCreditNotes [{string.Join(", ", conflicts)}] prior to applying unique index " +
                "UX_BillingCreditNotes_RefundId (migration 20261217163122_AddBillingBatch01RefundIntegrityHardeningPhase11). " +
                "All historical financial records have been preserved; follow the audited resolution procedure before upgrading.");
        }
    }
}
