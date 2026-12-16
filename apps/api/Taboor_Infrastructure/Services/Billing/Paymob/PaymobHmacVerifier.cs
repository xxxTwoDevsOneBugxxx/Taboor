using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Taboor_Infrastructure.Services.Billing.Paymob;

/// <summary>
/// Constant-time HMAC-SHA512 verifier following Paymob Accept's canonical 20-field specification.
/// </summary>
public static class PaymobHmacVerifier
{
    public static bool VerifyTransactionCallback(JsonElement obj, string? providedHmac, string hmacSecret)
    {
        if (string.IsNullOrWhiteSpace(providedHmac) || string.IsNullOrWhiteSpace(hmacSecret))
            return false;

        var concatenated = BuildTransactionConcatenatedString(obj);
        var secretBytes = Encoding.UTF8.GetBytes(hmacSecret.Trim());
        var payloadBytes = Encoding.UTF8.GetBytes(concatenated);

        using var hmac = new HMACSHA512(secretBytes);
        var computedHash = hmac.ComputeHash(payloadBytes);
        var computedHex = Convert.ToHexStringLower(computedHash);

        var normalizedProvided = providedHmac.Trim().ToLowerInvariant();
        if (normalizedProvided.Length != computedHex.Length)
            return false;

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(computedHex),
            Encoding.ASCII.GetBytes(normalizedProvided));
    }

    public static string BuildTransactionConcatenatedString(JsonElement obj)
    {
        // Canonical 20-field Paymob Accept order (note: error_occured with single 'r'):
        // 1. amount_cents
        // 2. created_at
        // 3. currency
        // 4. error_occured
        // 5. has_parent_transaction
        // 6. id
        // 7. integration_id
        // 8. is_3d_secure
        // 9. is_auth
        // 10. is_capture
        // 11. is_refunded
        // 12. is_standalone_payment
        // 13. is_voided
        // 14. order.id
        // 15. owner
        // 16. pending
        // 17. source_data.pan
        // 18. source_data.sub_type
        // 19. source_data.type
        // 20. success
        var sb = new StringBuilder(256);
        sb.Append(ReadField(obj, "amount_cents"));
        sb.Append(ReadField(obj, "created_at"));
        sb.Append(ReadField(obj, "currency"));
        sb.Append(ReadField(obj, "error_occured"));
        sb.Append(ReadField(obj, "has_parent_transaction"));
        sb.Append(ReadField(obj, "id"));
        sb.Append(ReadField(obj, "integration_id"));
        sb.Append(ReadField(obj, "is_3d_secure"));
        sb.Append(ReadField(obj, "is_auth"));
        sb.Append(ReadField(obj, "is_capture"));
        sb.Append(ReadField(obj, "is_refunded"));
        sb.Append(ReadField(obj, "is_standalone_payment"));
        sb.Append(ReadField(obj, "is_voided"));
        sb.Append(ReadNestedField(obj, "order", "id"));
        sb.Append(ReadField(obj, "owner"));
        sb.Append(ReadField(obj, "pending"));
        sb.Append(ReadNestedField(obj, "source_data", "pan"));
        sb.Append(ReadNestedField(obj, "source_data", "sub_type"));
        sb.Append(ReadNestedField(obj, "source_data", "type"));
        sb.Append(ReadField(obj, "success"));
        return sb.ToString();
    }

    private static string ReadNestedField(JsonElement parent, string childName, string fieldName)
    {
        if (parent.ValueKind != JsonValueKind.Object)
            return string.Empty;

        if (!parent.TryGetProperty(childName, out var child) || child.ValueKind != JsonValueKind.Object)
            return string.Empty;

        return ReadField(child, fieldName);
    }

    private static string ReadField(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(propertyName, out var prop))
            return string.Empty;

        return prop.ValueKind switch
        {
            JsonValueKind.String => prop.GetString() ?? string.Empty,
            JsonValueKind.Number => prop.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
            _ => prop.GetRawText()
        };
    }
}
