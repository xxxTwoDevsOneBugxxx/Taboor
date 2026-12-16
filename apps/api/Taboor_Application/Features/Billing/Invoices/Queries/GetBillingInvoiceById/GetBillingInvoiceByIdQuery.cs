using MediatR;
using Taboor_Application.Features.Billing.Invoices.DTOs;

namespace Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoiceById;

public sealed record GetBillingInvoiceByIdQuery(Guid InvoiceId) : IRequest<BillingInvoiceDetailDto>;
