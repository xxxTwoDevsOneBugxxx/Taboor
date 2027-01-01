using MediatR;
using Taboor_Application.Features.Billing.Gateways.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Gateways.Queries.GetPaymentGateways;

public sealed record GetPaymentGatewaysQuery(BillingEnvironment? Environment = null)
    : IRequest<IReadOnlyList<PaymentGatewayDto>>;
