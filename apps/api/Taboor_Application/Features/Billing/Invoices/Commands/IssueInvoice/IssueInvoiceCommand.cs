using MediatR;
using Taboor_Application.Features.Billing.Invoices.DTOs;

namespace Taboor_Application.Features.Billing.Invoices.Commands.IssueInvoice;

public sealed record IssueInvoiceCommand(
    Guid InvoiceId,
    string ConcurrencyStamp,
    int? OverridePaymentTermsDays = null) : IRequest<BillingInvoiceDetailDto>;
