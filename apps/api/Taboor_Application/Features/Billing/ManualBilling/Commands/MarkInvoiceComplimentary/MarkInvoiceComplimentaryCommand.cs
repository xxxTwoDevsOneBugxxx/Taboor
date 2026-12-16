using MediatR;
using Taboor_Application.Features.Billing.Invoices.DTOs;

namespace Taboor_Application.Features.Billing.ManualBilling.Commands.MarkInvoiceComplimentary;

public sealed record MarkInvoiceComplimentaryCommand(
    Guid InvoiceId,
    string Reason) : IRequest<BillingInvoiceDetailDto>;
