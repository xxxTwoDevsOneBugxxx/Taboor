using MediatR;

namespace Taboor_Application.Features.Billing.Invoices.Commands.DeleteDraftInvoice;

public sealed record DeleteDraftInvoiceCommand(Guid InvoiceId, string ConcurrencyStamp) : IRequest;
