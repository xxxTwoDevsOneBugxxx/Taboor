using MediatR;
using Taboor_Application.Features.Billing.Payments.DTOs;

namespace Taboor_Application.Features.Billing.Payments.Queries.GetBillingPaymentById;

public sealed record GetBillingPaymentByIdQuery(Guid Id) : IRequest<BillingPaymentDetailDto>;
