using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Infrastructure.Services.Billing.Paymob;

public sealed record PaymobLocalDevelopmentOptions
{
    public const string SectionName = "Billing:Paymob";

    public string? Environment { get; init; }
    public string? MerchantId { get; init; }
    public string? IntegrationId { get; init; }
    public string? IframeId { get; init; }
    public string? PublicKey { get; init; }
    public string? ApiKey { get; init; }
    public string? SecretKey { get; init; }
    public string? HmacSecret { get; init; }
}

public enum PaymobConfigurationSource
{
    Database,
    DevelopmentFallback
}

public sealed record ResolvedPaymobConfiguration(
    BillingEnvironment Environment,
    PaymobConfigurationSource Source,
    string? MerchantId,
    string? IntegrationId,
    string? IframeId,
    string? PublicKey,
    string? ApiKey,
    string? SecretKey,
    string? HmacSecret);

public interface IPaymobConfigurationResolver
{
    Task<ResolvedPaymobConfiguration?> ResolveAsync(
        BillingEnvironment environment,
        CancellationToken ct = default);
}

/// <summary>
/// Resolves Paymob configuration from a single deterministic source with strict no-mixing and Test/Live isolation.
/// Precedence:
/// 1. Explicit database configuration (PaymentGateways + encrypted PaymentGatewayCredentials).
/// 2. Local Development configuration (Billing:Paymob in appsettings.Development.json), ONLY when
///    no explicit DB configuration exists, the requested BillingEnvironment is Test, and the host
///    environment is Development.
/// Live credentials never fall back to Development settings.
/// </summary>
public sealed class PaymobConfigurationResolver(
    IApplicationDbContext context,
    IBillingCredentialProtector credentialProtector,
    IOptions<PaymobLocalDevelopmentOptions>? localOptions = null,
    IHostEnvironment? hostEnvironment = null) : IPaymobConfigurationResolver
{
    public async Task<ResolvedPaymobConfiguration?> ResolveAsync(
        BillingEnvironment environment,
        CancellationToken ct = default)
    {
        var dbGateway = await context.PaymentGateways
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Key == "paymob" && g.Environment == environment, ct);

        PaymentGatewayCredential? dbCred = null;
        if (dbGateway is not null)
        {
            dbCred = await context.PaymentGatewayCredentials
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    c => c.PaymentGatewayId == dbGateway.Id && c.Environment == environment,
                    ct);
        }

        var hasDbSecrets = dbCred is not null && (
            !string.IsNullOrWhiteSpace(dbCred.EncryptedApiKey) ||
            !string.IsNullOrWhiteSpace(dbCred.EncryptedSecretKey) ||
            !string.IsNullOrWhiteSpace(dbCred.EncryptedHmacSecret));

        var hasExplicitDbConfig = dbGateway is not null && (
            hasDbSecrets ||
            !string.IsNullOrWhiteSpace(dbGateway.MerchantId) ||
            !string.IsNullOrWhiteSpace(dbGateway.IntegrationId));

        if (hasExplicitDbConfig && dbGateway is not null)
        {
            // Never fall back or mix individual fields from local Development config once DB config exists.
            var apiKey = dbCred is not null && !string.IsNullOrWhiteSpace(dbCred.EncryptedApiKey)
                ? credentialProtector.Unprotect(dbCred.EncryptedApiKey)
                : null;
            var secretKey = dbCred is not null && !string.IsNullOrWhiteSpace(dbCred.EncryptedSecretKey)
                ? credentialProtector.Unprotect(dbCred.EncryptedSecretKey)
                : null;
            var hmacSecret = dbCred is not null && !string.IsNullOrWhiteSpace(dbCred.EncryptedHmacSecret)
                ? credentialProtector.Unprotect(dbCred.EncryptedHmacSecret)
                : null;

            return new ResolvedPaymobConfiguration(
                Environment: environment,
                Source: PaymobConfigurationSource.Database,
                MerchantId: NormalizeOrNull(dbGateway.MerchantId),
                IntegrationId: NormalizeOrNull(dbGateway.IntegrationId),
                IframeId: NormalizeOrNull(dbGateway.IframeId),
                PublicKey: NormalizeOrNull(dbGateway.PublicKey),
                ApiKey: NormalizeOrNull(apiKey),
                SecretKey: NormalizeOrNull(secretKey),
                HmacSecret: NormalizeOrNull(hmacSecret));
        }

        // Source B: Local Development fallback — strictly Test-only and Development-host-only.
        if (environment != BillingEnvironment.Test || hostEnvironment?.IsDevelopment() != true)
            return null;

        var opts = localOptions?.Value;
        if (opts is null)
            return null;

        var declaredEnv = NormalizeOrNull(opts.Environment);
        if (declaredEnv is not null && !string.Equals(declaredEnv, "Test", StringComparison.OrdinalIgnoreCase))
            return null;

        var devMerchantId = NormalizeOrNull(opts.MerchantId);
        var devIntegrationId = NormalizeOrNull(opts.IntegrationId);
        var devIframeId = NormalizeOrNull(opts.IframeId);
        var devPublicKey = NormalizeOrNull(opts.PublicKey);
        var devApiKey = NormalizeOrNull(opts.ApiKey);
        var devSecretKey = NormalizeOrNull(opts.SecretKey);
        var devHmacSecret = NormalizeOrNull(opts.HmacSecret);

        if (devApiKey is null && devSecretKey is null && devHmacSecret is null
            && devMerchantId is null && devIntegrationId is null)
        {
            return null;
        }

        return new ResolvedPaymobConfiguration(
            Environment: BillingEnvironment.Test,
            Source: PaymobConfigurationSource.DevelopmentFallback,
            MerchantId: devMerchantId,
            IntegrationId: devIntegrationId,
            IframeId: devIframeId,
            PublicKey: devPublicKey,
            ApiKey: devApiKey,
            SecretKey: devSecretKey,
            HmacSecret: devHmacSecret);
    }

    private static string? NormalizeOrNull(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        if (trimmed.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase)
            || (trimmed.StartsWith('<') && trimmed.EndsWith('>')))
        {
            return null;
        }

        return trimmed;
    }
}
