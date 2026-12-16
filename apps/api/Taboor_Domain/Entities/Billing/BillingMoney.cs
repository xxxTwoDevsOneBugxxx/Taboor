namespace Taboor_Domain.Entities.Billing;

/// <summary>
/// Centralized monetary rounding and currency normalization helpers for Phase 11 financial entities.
/// </summary>
public static class BillingMoney
{
    public const string DefaultCurrency = "EGP";

    public static string NormalizeCurrency(string? currency)
        => PlanPrice.NormalizeCurrency(currency);

    public static decimal Round(decimal amount)
        => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

    public static decimal RequireNonNegative(decimal amount, string paramName)
    {
        if (amount < 0m)
            throw new ArgumentOutOfRangeException(paramName, "Monetary amount cannot be negative.");
        return Round(amount);
    }

    public static decimal RequirePositive(decimal amount, string paramName)
    {
        var rounded = Round(amount);
        if (rounded <= 0m)
            throw new ArgumentOutOfRangeException(paramName, "Monetary amount must be greater than zero.");
        return rounded;
    }

    public static void EnsureSameCurrency(string expectedCurrency, string actualCurrency, string paramName)
    {
        var expected = NormalizeCurrency(expectedCurrency);
        var actual = NormalizeCurrency(actualCurrency);
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
            throw new InvalidOperationException($"Currency mismatch: expected '{expected}' but received '{actual}' ({paramName}).");
    }
}
