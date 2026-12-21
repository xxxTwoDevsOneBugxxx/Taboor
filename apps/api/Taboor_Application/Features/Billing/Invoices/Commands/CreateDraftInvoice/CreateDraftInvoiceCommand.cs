using MediatR;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Invoices.Commands.CreateDraftInvoice;

public sealed record DraftInvoiceLineItemInput(
    string DescriptionEn,
    string DescriptionAr,
    int Quantity,
    decimal UnitPrice,
    decimal DiscountAmount = 0m,
    int? PlanId = null,
    Guid? PlanPriceId = null);

public sealed record CreateDraftInvoiceCommand(
    Guid TenantId,
    Guid? TenantSubscriptionId,
    BillingWorkflowType WorkflowType,
    InvoicePurpose Purpose,
    string? Currency,
    DateTime? BillingPeriodStartUtc,
    DateTime? BillingPeriodEndUtc,
    DateTime? DueAtUtc,
    string? Notes,
    string? InternalNotes,
    string? IdempotencyKey,
    IReadOnlyList<DraftInvoiceLineItemInput> LineItems,
    decimal InvoiceLevelDiscount = 0m) : IRequest<BillingInvoiceDetailDto>;
