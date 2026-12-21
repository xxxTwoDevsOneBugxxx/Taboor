using MediatR;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Invoices.Queries.GetBillingInvoices;

public sealed record GetBillingInvoicesQuery(
    int PageNumber = 1,
    int PageSize = 20,
    Guid? TenantId = null,
    Guid? TenantSubscriptionId = null,
    string? Search = null,
    InvoiceStatus? Status = null,
    BillingEnvironment? Environment = null,
    BillingWorkflowType? WorkflowType = null,
    string? Currency = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    string? SortBy = "createdAt",
    bool SortDescending = true) : IRequest<PagedResult<BillingInvoiceListItemDto>>;
