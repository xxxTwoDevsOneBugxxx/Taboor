using MediatR;
using Taboor_Application.Features.Billing.Gateways.DTOs;

namespace Taboor_Application.Features.Billing.Gateways.Commands.TogglePaymentGateway;

public sealed record TogglePaymentGatewayCommand(
    Guid GatewayId,
    bool IsEnabled,
    string ConcurrencyStamp) : IRequest<PaymentGatewayDto>;
