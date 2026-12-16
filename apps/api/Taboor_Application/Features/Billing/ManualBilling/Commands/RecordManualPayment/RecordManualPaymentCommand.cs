using MediatR;
using Taboor_Application.Features.Billing.ManualBilling.DTOs;
using Taboor_Application.Features.Billing.Payments.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.ManualBilling.Commands.RecordManualPayment;

public sealed record RecordManualPaymentCommand(
    Guid InvoiceId,
    decimal Amount,
    ManualPaymentMethod Method,
    DateTime? PaidAtUtc = null,
    string? ExternalReference = null,
    string? Notes = null,
    string? IdempotencyKey = null,
    ManualPaymentProofInput? Proof = null) : IRequest<BillingPaymentDetailDto>;
