using MediatR;
using Taboor_Application.Features.Billing.Gateways.DTOs;

namespace Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayCredentials;

public sealed record UpdatePaymentGatewayCredentialsCommand(
    Guid GatewayId,
    string? ApiKey,
    bool ClearApiKey,
    string? SecretKey,
    bool ClearSecretKey,
    string? HmacSecret,
    bool ClearHmacSecret,
    string ConcurrencyStamp) : IRequest<PaymentGatewayDto>;
