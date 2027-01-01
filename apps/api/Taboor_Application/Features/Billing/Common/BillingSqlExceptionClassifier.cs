using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace Taboor_Application.Features.Billing.Common;

/// <summary>
/// Classifies recognized database uniqueness and concurrency exceptions for billing operations
/// without swallowing connectivity failures, deadlocks, or programming errors.
/// </summary>
public static class BillingSqlExceptionClassifier
{
    public static bool IsUniqueConstraintViolation(DbUpdateException ex, string? expectedConstraintOrIndexName = null)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (current is DbException dbEx
                && current.GetType().Name == "SqlException"
                && current.GetType().GetProperty("Number")?.GetValue(current) is int sqlNumber
                && (sqlNumber == 2601 || sqlNumber == 2627))
            {
                return string.IsNullOrWhiteSpace(expectedConstraintOrIndexName)
                    || dbEx.Message.Contains(expectedConstraintOrIndexName, StringComparison.OrdinalIgnoreCase);
            }

            if (current.GetType().Name == "SqliteException"
                && current.Message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase))
            {
                return string.IsNullOrWhiteSpace(expectedConstraintOrIndexName)
                    || current.Message.Contains(expectedConstraintOrIndexName, StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }
}
