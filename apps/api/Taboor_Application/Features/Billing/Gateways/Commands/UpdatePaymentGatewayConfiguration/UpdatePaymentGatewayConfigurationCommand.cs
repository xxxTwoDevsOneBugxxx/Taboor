using MediatR;
using Taboor_Application.Features.Billing.Gateways.DTOs;

namespace Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayConfiguration;

public sealed record UpdatePaymentGatewayConfigurationCommand(
    Guid GatewayId,
    string DisplayNameEn,
    string DisplayNameAr,
    string? MerchantId,
    string? IntegrationId,
    string? IframeId,
    string? PublicKey,
    IReadOnlyList<string>? SupportedPaymentMethods,
    string ConcurrencyStamp) : IRequest<PaymentGatewayDto>;
