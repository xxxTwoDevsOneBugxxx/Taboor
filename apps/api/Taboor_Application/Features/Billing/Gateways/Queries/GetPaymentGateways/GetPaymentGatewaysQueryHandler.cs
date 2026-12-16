using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Gateways.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Gateways.Queries.GetPaymentGateways;

public sealed class GetPaymentGatewaysQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetPaymentGatewaysQuery, IReadOnlyList<PaymentGatewayDto>>
{
    public async Task<IReadOnlyList<PaymentGatewayDto>> Handle(GetPaymentGatewaysQuery request, CancellationToken ct)
    {
        var query = context.PaymentGateways.AsNoTracking();
        if (request.Environment.HasValue)
        {
            query = query.Where(g => g.Environment == request.Environment.Value);
        }

        var gateways = await query
            .OrderBy(g => g.Environment)
            .ThenBy(g => g.Key)
            .ToListAsync(ct);

        var hasRequiredPaymob = request.Environment.HasValue
            ? gateways.Any(g => g.Key == "paymob" && g.Environment == request.Environment.Value)
            : gateways.Any(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Test)
              && gateways.Any(g => g.Key == "paymob" && g.Environment == BillingEnvironment.Live);

        if (!hasRequiredPaymob)
        {
            throw new InvalidOperationException("Payment gateway registry has not been initialized.");
        }

        var gatewayIds = gateways.Select(g => g.Id).ToArray();
        var credentials = await context.PaymentGatewayCredentials
            .AsNoTracking()
            .Where(c => gatewayIds.Contains(c.PaymentGatewayId))
            .ToDictionaryAsync(c => (c.PaymentGatewayId, c.Environment), ct);

        return gateways
            .Select(g =>
            {
                credentials.TryGetValue((g.Id, g.Environment), out var cred);
                return MapDto(g, cred);
            })
            .ToList();
    }

    internal static PaymentGatewayDto MapDto(PaymentGateway g, PaymentGatewayCredential? cred)
    {
        var methods = string.IsNullOrWhiteSpace(g.SupportedPaymentMethodsCsv)
            ? []
            : g.SupportedPaymentMethodsCsv
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return new PaymentGatewayDto(
            g.Id,
            g.Key,
            g.DisplayNameEn,
            g.DisplayNameAr,
            g.Environment,
            g.IsEnabled,
            g.IsDefault,
            g.SupportsCheckout,
            g.SupportsPaymentLinks,
            g.SupportsWebhooks,
            g.SupportsTokenization,
            g.SupportsSavedCardCharge,
            g.SupportsRefunds,
            g.SupportsReconciliation,
            g.MerchantId,
            g.IntegrationId,
            g.IframeId,
            g.PublicKey,
            methods,
            cred?.HasApiKey ?? false,
            PaymentGatewayCredential.FormatMask(cred?.HasApiKey ?? false),
            cred?.HasSecretKey ?? false,
            PaymentGatewayCredential.FormatMask(cred?.HasSecretKey ?? false),
            cred?.HasHmacSecret ?? false,
            PaymentGatewayCredential.FormatMask(cred?.HasHmacSecret ?? false),
            cred?.LastRotatedAtUtc,
            g.CreatedAtUtc,
            g.UpdatedAtUtc,
            g.ConcurrencyStamp);
    }
}
