using MediatR;
using Taboor_Application.Features.Billing.Gateways.DTOs;

namespace Taboor_Application.Features.Billing.Gateways.Commands.SetDefaultPaymentGateway;

public sealed record SetDefaultPaymentGatewayCommand(
    Guid GatewayId,
    string ConcurrencyStamp) : IRequest<PaymentGatewayDto>;
