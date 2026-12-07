namespace Taboor_Application.Common.Constants;

public static class SD
{
    public const string PlatformAdmin = "platformAdmin";
    public const string Business = "Business";
    public const string Customer = "Customer";

    // Legacy aliases recognized in existing authorization attributes and clients
    public const string LegacyAdmin = "Admin";
    public const string LegacyPlatformAdmin = "PlatformAdmin";

    public static readonly IReadOnlyList<string> BuiltInSystemRoles =
    [
        PlatformAdmin,
        Business,
        Customer
    ];

    public static bool IsBuiltInSystemRoleName(string? roleName)
    {
        if (string.IsNullOrWhiteSpace(roleName))
        {
            return false;
        }

        var normalized = roleName.Trim();
        return string.Equals(normalized, PlatformAdmin, StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, Business, StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, Customer, StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, LegacyAdmin, StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, LegacyPlatformAdmin, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsPlatformAdminRoleName(string? roleName)
    {
        if (string.IsNullOrWhiteSpace(roleName))
        {
            return false;
        }

        var normalized = roleName.Trim();
        return string.Equals(normalized, PlatformAdmin, StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, LegacyAdmin, StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, LegacyPlatformAdmin, StringComparison.OrdinalIgnoreCase);
    }
}
