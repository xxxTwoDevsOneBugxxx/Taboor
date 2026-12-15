namespace Taboor_Application.Features.Settings.Security;

/// <summary>
/// Curated, zero-dependency local list of commonly breached/weak passwords
/// (sourced from public OWASP/SecLists common password lists, MIT/public domain).
/// </summary>
public static class CommonPasswordsCatalog
{
    private static readonly HashSet<string> CommonPasswords = new(StringComparer.OrdinalIgnoreCase)
    {
        "123456", "12345678", "123456789", "1234567890", "1234567", "123123",
        "password", "password1", "password123", "password!", "p@ssw0rd", "passw0rd",
        "qwerty", "qwerty123", "qwertyuiop", "abc123", "letmein", "welcome",
        "welcome1", "welcome123", "admin", "admin123", "administrator", "root",
        "111111", "000000", "654321", "987654321", "iloveyou", "monkey",
        "dragon", "baseball", "football", "soccer", "master", "sunshine",
        "princess", "ashley", "bailey", "shadow", "superman", "michael",
        "jennifer", "jordan", "hunter", "buster", "ranger", "charlie",
        "andrew", "thomas", "robert", "daniel", "matthew", "joshua",
        "trustno1", "starwars", "freedom", "whatever", "chelsea", "liverpool",
        "arsenal", "barcelona", "madrid", "taboor", "taboor123", "taboor2026",
        "cairo123", "egypt123", "test1234", "testing1", "changeme", "default",
        "secret", "secret123", "pass1234", "user1234", "guest123", "login123",
        "P@ssword1", "Password1", "Password123", "Password123!", "Admin123!",
        "Admin@123", "Qwerty123", "Qwerty123!", "Welcome123!", "Summer2024",
        "Summer2025", "Summer2026", "Winter2026", "Spring2026", "Aa123456",
        "Aa12345678", "Abc12345", "Abc123456", "Zxcvbnm1", "Qazwsx123",
        "1q2w3e4r", "1qaz2wsx", "zaq12wsx", "123qweasd", "a12345678"
    };

    public static bool IsCommonPassword(string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            return false;
        }

        return CommonPasswords.Contains(password.Trim());
    }
}
