using MediatR;
using Taboor_Application.Features.Billing.Invoices.DTOs;

namespace Taboor_Application.Features.Billing.Invoices.Commands.VoidInvoice;

public sealed record VoidInvoiceCommand(
    Guid InvoiceId,
    string Reason,
    string ConcurrencyStamp) : IRequest<BillingInvoiceDetailDto>;
