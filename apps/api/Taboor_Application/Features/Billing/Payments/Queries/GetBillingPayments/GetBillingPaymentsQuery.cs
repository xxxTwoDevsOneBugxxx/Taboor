using MediatR;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Billing.Payments.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Payments.Queries.GetBillingPayments;

public sealed record GetBillingPaymentsQuery(
    int PageNumber = 1,
    int PageSize = 20,
    Guid? TenantId = null,
    Guid? InvoiceId = null,
    string? Search = null,
    PaymentStatus? Status = null,
    BillingEnvironment? Environment = null,
    BillingWorkflowType? WorkflowType = null,
    string? GatewayKey = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    bool SortDescending = true) : IRequest<PagedResult<BillingPaymentListItemDto>>;
