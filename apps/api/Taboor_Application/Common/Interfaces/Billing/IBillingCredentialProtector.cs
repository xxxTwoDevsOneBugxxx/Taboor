namespace Taboor_Application.Common.Interfaces.Billing;

/// <summary>
/// Protects and unprotects payment gateway secrets at rest.
/// Plaintext secrets must never be logged, audited, or serialized into DTOs.
/// </summary>
public interface IBillingCredentialProtector
{
    string Protect(string plaintext);
    string Unprotect(string protectedPayload);
    string ExtractLastFour(string plaintext);
}
