using MediatR;
using Taboor_Application.Features.Billing.ManualBilling.DTOs;

namespace Taboor_Application.Features.Billing.ManualBilling.Commands.CreateOnlinePaymentLink;

public sealed record CreateOnlinePaymentLinkCommand(
    Guid InvoiceId,
    int ExpiresInHours = 72,
    string? GatewayKey = null,
    string? ReturnUrl = null,
    string? IdempotencyKey = null) : IRequest<OnlinePaymentLinkDto>;
