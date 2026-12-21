using Taboor_Application.Common.Interfaces.Billing;

namespace Taboor_Infrastructure.Services.Billing;

public sealed class PaymentGatewayRegistry(IEnumerable<IPaymentGatewayProvider> providers) : IPaymentGatewayRegistry
{
    private readonly Dictionary<string, IPaymentGatewayProvider> _providers = providers
        .GroupBy(p => p.ProviderKey.Trim().ToLowerInvariant(), StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    public IPaymentGatewayProvider? GetProvider(string providerKey)
    {
        if (string.IsNullOrWhiteSpace(providerKey))
            return null;

        return _providers.TryGetValue(providerKey.Trim().ToLowerInvariant(), out var provider)
            ? provider
            : null;
    }

    public IReadOnlyCollection<IPaymentGatewayProvider> GetAllProviders()
        => _providers.Values.ToList().AsReadOnly();
}
