using MediatR;
using Taboor_Application.Features.Billing.Payments.DTOs;

namespace Taboor_Application.Features.Billing.Payments.Commands.VerifyBillingPayment;

public sealed record VerifyBillingPaymentCommand(Guid PaymentId) : IRequest<BillingPaymentDetailDto>;
