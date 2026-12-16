using MediatR;
using Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Invoices.Commands.UpdateDraftInvoice;

public sealed record UpdateDraftInvoiceCommand(
    Guid InvoiceId,
    BillingWorkflowType WorkflowType,
    InvoicePurpose Purpose,
    DateTime? BillingPeriodStartUtc,
    DateTime? BillingPeriodEndUtc,
    DateTime? DueAtUtc,
    string? Notes,
    string? InternalNotes,
    IReadOnlyList<DraftInvoiceLineItemInput> LineItems,
    decimal InvoiceLevelDiscount,
    string ConcurrencyStamp) : IRequest<BillingInvoiceDetailDto>;
