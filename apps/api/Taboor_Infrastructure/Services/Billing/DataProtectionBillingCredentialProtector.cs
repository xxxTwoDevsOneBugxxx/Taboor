using Microsoft.AspNetCore.DataProtection;
using Taboor_Application.Common.Interfaces.Billing;

namespace Taboor_Infrastructure.Services.Billing;

public sealed class DataProtectionBillingCredentialProtector(
    IDataProtectionProvider dataProtectionProvider) : IBillingCredentialProtector
{
    private const string Purpose = "Taboor.Billing.PaymentGatewayCredentials.v1";
    private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector(Purpose);

    public string Protect(string plaintext)
    {
        if (string.IsNullOrWhiteSpace(plaintext))
            throw new ArgumentException("Secret value cannot be empty.", nameof(plaintext));

        return _protector.Protect(plaintext.Trim());
    }

    public string Unprotect(string protectedPayload)
    {
        if (string.IsNullOrWhiteSpace(protectedPayload))
            throw new ArgumentException("Protected payload cannot be empty.", nameof(protectedPayload));

        return _protector.Unprotect(protectedPayload);
    }

    public string ExtractLastFour(string plaintext)
    {
        var trimmed = (plaintext ?? string.Empty).Trim();
        if (trimmed.Length <= 4)
            return "****";

        return trimmed[^4..];
    }
}
