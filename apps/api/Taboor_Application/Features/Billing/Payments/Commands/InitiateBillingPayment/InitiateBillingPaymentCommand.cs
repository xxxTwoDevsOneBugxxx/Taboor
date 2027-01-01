using MediatR;
using Taboor_Application.Features.Billing.Payments.DTOs;

namespace Taboor_Application.Features.Billing.Payments.Commands.InitiateBillingPayment;

public sealed record InitiateBillingPaymentCommand(
    Guid InvoiceId,
    string? GatewayKey = null,
    string? ReturnUrl = null,
    string? IdempotencyKey = null) : IRequest<InitiateBillingPaymentResultDto>;
