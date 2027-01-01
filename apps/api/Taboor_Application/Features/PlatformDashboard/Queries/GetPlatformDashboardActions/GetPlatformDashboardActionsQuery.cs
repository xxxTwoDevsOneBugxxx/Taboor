using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.PlatformDashboard.Common;
using Taboor_Application.Features.PlatformDashboard.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities.Billing;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.PlatformDashboard.Queries.GetPlatformDashboardActions;

public sealed record GetPlatformDashboardActionsQuery(
    string? Environment = null,
    string? Currency = null,
    int Limit = 10,
    string? InteractionId = null,
    string? PreviousEnvironment = null) : IRequest<PlatformDashboardActionsDto>;

public sealed class GetPlatformDashboardActionsValidator : AbstractValidator<GetPlatformDashboardActionsQuery>
{
    public GetPlatformDashboardActionsValidator()
    {
        RuleFor(x => x.Limit)
            .InclusiveBetween(1, 20)
            .WithMessage("Limit must be between 1 and 20.");

        RuleFor(x => x.Environment)
            .Must(e => string.IsNullOrWhiteSpace(e) ||
                (Enum.TryParse<BillingEnvironment>(e.Trim(), true, out var env) && Enum.IsDefined(env)))
            .WithMessage("Environment must be either Live or Test.");

        RuleFor(x => x.Currency)
            .Must(c => string.IsNullOrWhiteSpace(c) || (c.Trim().Length == 3 && c.Trim().All(char.IsLetter)))
            .WithMessage("Currency must be a valid 3-letter ISO-4217 code.");

        RuleFor(x => x.InteractionId)
            .MaximumLength(128);

        RuleFor(x => x.InteractionId)
            .Must(id => !string.IsNullOrWhiteSpace(id))
            .When(x => PlatformDashboardHelpers.IsTestEnvironment(x.Environment))
            .WithMessage("InteractionId is required when Environment is Test.");
    }
}

public sealed class GetPlatformDashboardActionsQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUser,
    IPlatformPermissionService permissionService,
    IBillingSettingsService billingSettingsService,
    IAuditLogService auditLogService)
    : IRequestHandler<GetPlatformDashboardActionsQuery, PlatformDashboardActionsDto>
{
    public async Task<PlatformDashboardActionsDto> Handle(GetPlatformDashboardActionsQuery request, CancellationToken ct)
    {
        if (!PlatformDashboardHelpers.TryComputeEffectiveUserId(currentUser, out var userId))
            throw AppException.Unauthorized("Authentication is required.");

        var permissions = await permissionService.GetEffectivePermissionsAsync(userId, ct);
        if (!permissions.Contains(Permissions.Dashboard.View))
            throw AppException.Forbidden("You do not have permission to view the platform dashboard.");

        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var env = PlatformDashboardHelpers.ParseEnvironment(request.Environment, settings.ActiveEnvironment);
        var (currency, currencySupported) = PlatformDashboardHelpers.ResolveCurrency(request.Currency, settings);
        var limit = Math.Clamp(request.Limit, 1, 20);
        var utcNow = DateTime.UtcNow;
        var isTestPreview = env == BillingEnvironment.Test;

        // 1. Assigned to me (Support) — requires Platform.Support.ViewAssigned
        DashboardWidgetEnvelope<IReadOnlyList<DashboardActionItemDto>>? assignedToMe = null;
        if (permissions.Contains(Permissions.Support.ViewAssigned))
        {
            try
            {
                var items = new List<DashboardActionItemDto>();
                var urgentAssigned = await context.SupportTickets
                    .AsNoTracking()
                    .CountAsync(t => !t.IsArchived
                        && t.AssignedAgentId == userId
                        && t.Priority == TicketPriority.Urgent
                        && t.Status != TicketStatus.Resolved
                        && t.Status != TicketStatus.Closed, ct);

                if (urgentAssigned > 0)
                {
                    items.Add(new DashboardActionItemDto(
                        Id: "support-assigned-urgent",
                        Priority: "High",
                        Category: "Support",
                        Count: urgentAssigned,
                        LabelKey: "dashboard.actions.urgentAssignedTickets",
                        TargetRoute: "/support-tickets",
                        FilterParams: new Dictionary<string, string> { ["assignee"] = "me", ["priority"] = "Urgent" }));
                }

                var openAssigned = await context.SupportTickets
                    .AsNoTracking()
                    .CountAsync(t => !t.IsArchived
                        && t.AssignedAgentId == userId
                        && t.Status != TicketStatus.Resolved
                        && t.Status != TicketStatus.Closed, ct);

                if (openAssigned > 0)
                {
                    items.Add(new DashboardActionItemDto(
                        Id: "support-assigned-open",
                        Priority: "Medium",
                        Category: "Support",
                        Count: openAssigned,
                        LabelKey: "dashboard.actions.openAssignedTickets",
                        TargetRoute: "/support-tickets",
                        FilterParams: new Dictionary<string, string> { ["assignee"] = "me" }));
                }

                var capped = items.Take(limit).ToList();
                assignedToMe = new DashboardWidgetEnvelope<IReadOnlyList<DashboardActionItemDto>>(
                    capped.Count == 0 ? DashboardWidgetStates.Empty : DashboardWidgetStates.Available,
                    capped,
                    DataAsOfUtc: utcNow);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                assignedToMe = new DashboardWidgetEnvelope<IReadOnlyList<DashboardActionItemDto>>(
                    DashboardWidgetStates.Error, null, DashboardReasonCodes.SourceError, utcNow);
            }
        }

        // 2. Platform-wide actions — independently checks Support & Billing permissions
        var canViewAllSupport = permissions.Contains(Permissions.Support.ViewAll);
        var canViewUnassignedSupport = permissions.Contains(Permissions.Support.ViewUnassigned);
        var canViewBilling = permissions.Contains(Permissions.Billing.View);

        DashboardWidgetEnvelope<IReadOnlyList<DashboardActionItemDto>>? platformWide = null;
        if (canViewAllSupport || canViewUnassignedSupport || canViewBilling)
        {
            var actions = new List<DashboardActionItemDto>();
            string? partialErrorCode = null;

            if (canViewAllSupport || canViewUnassignedSupport)
            {
                try
                {
                    var unassignedCount = await context.SupportTickets
                        .AsNoTracking()
                        .CountAsync(t => !t.IsArchived
                            && t.AssignedAgentId == null
                            && t.Status != TicketStatus.Resolved
                            && t.Status != TicketStatus.Closed, ct);

                    if (unassignedCount > 0)
                    {
                        actions.Add(new DashboardActionItemDto(
                            Id: "support-unassigned-tickets",
                            Priority: "High",
                            Category: "Support",
                            Count: unassignedCount,
                            LabelKey: "dashboard.actions.unassignedTickets",
                            TargetRoute: "/support-tickets",
                            FilterParams: new Dictionary<string, string> { ["assigned"] = "unassigned" }));
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                    partialErrorCode ??= DashboardReasonCodes.SourceError;
                }
            }

            if (canViewBilling)
            {
                var (liveAvailable, gatewayCheckFailed) = env == BillingEnvironment.Live
                    ? await PlatformDashboardHelpers.TryCheckLiveGatewayAvailabilityAsync(context, ct)
                    : (true, false);

                if (gatewayCheckFailed)
                {
                    partialErrorCode ??= DashboardReasonCodes.SourceError;
                }
                else if (!liveAvailable)
                {
                    partialErrorCode ??= DashboardReasonCodes.LiveModeDisabled;
                }
                else if (!currencySupported)
                {
                    partialErrorCode ??= DashboardReasonCodes.UnsupportedCurrency;
                }
                else
                {
                    var auditOk = true;
                    if (isTestPreview)
                    {
                        var prevEnv = string.IsNullOrWhiteSpace(request.PreviousEnvironment)
                            ? "None"
                            : request.PreviousEnvironment.Trim();
                        auditOk = await PlatformDashboardHelpers.TryRecordTestPreviewAuditAsync(
                            auditLogService, userId, "actions", request.InteractionId, prevEnv, ct, context);
                    }

                    if (!auditOk)
                    {
                        partialErrorCode = DashboardReasonCodes.AuditPersistenceFailed;
                    }
                    else
                    {
                        try
                        {
                            var failedPayments = await context.BillingPayments
                                .AsNoTracking()
                                .CountAsync(p => p.Environment == env
                                    && p.Currency == currency
                                    && p.Status == PaymentStatus.Failed, ct);
                            if (failedPayments > 0)
                            {
                                actions.Add(new DashboardActionItemDto(
                                    "billing-failed-payments", "High", "Billing", failedPayments,
                                    "dashboard.actions.failedPayments", "/billing/payments",
                                    new Dictionary<string, string> { ["status"] = "Failed", ["environment"] = env.ToString(), ["currency"] = currency }));
                            }

                            var overdueInvoices = await context.BillingInvoices
                                .AsNoTracking()
                                .CountAsync(i => i.Environment == env
                                    && i.Currency == currency
                                    && (i.Status == InvoiceStatus.Overdue ||
                                        ((i.Status == InvoiceStatus.Unpaid || i.Status == InvoiceStatus.PartiallyPaid) &&
                                         i.DueAtUtc.HasValue && i.DueAtUtc.Value < utcNow)), ct);
                            if (overdueInvoices > 0)
                            {
                                actions.Add(new DashboardActionItemDto(
                                    "billing-overdue-invoices", "High", "Billing", overdueInvoices,
                                    "dashboard.actions.overdueInvoices", "/billing/invoices",
                                    new Dictionary<string, string> { ["status"] = "Overdue", ["environment"] = env.ToString(), ["currency"] = currency }));
                            }

                            var pendingRefunds = await context.BillingRefunds
                                .AsNoTracking()
                                .CountAsync(r => r.Environment == env
                                    && r.Currency == currency
                                    && (r.Status == RefundStatus.Requested || r.Status == RefundStatus.Pending || r.Status == RefundStatus.Unknown), ct);
                            if (pendingRefunds > 0)
                            {
                                actions.Add(new DashboardActionItemDto(
                                    "billing-pending-refunds", "Medium", "Billing", pendingRefunds,
                                    "dashboard.actions.pendingRefunds", "/billing/refunds",
                                    new Dictionary<string, string> { ["environment"] = env.ToString(), ["currency"] = currency }));
                            }

                            var openDisputes = await context.PaymentDisputes
                                .AsNoTracking()
                                .CountAsync(d => d.Environment == env
                                    && d.Currency == currency
                                    && (d.Status == DisputeStatus.Opened || d.Status == DisputeStatus.UnderReview), ct);
                            if (openDisputes > 0)
                            {
                                actions.Add(new DashboardActionItemDto(
                                    "billing-open-disputes", "High", "Billing", openDisputes,
                                    "dashboard.actions.openDisputes", "/billing/disputes",
                                    new Dictionary<string, string> { ["environment"] = env.ToString(), ["currency"] = currency }));
                            }

                            var openDiscrepancies = await context.ReconciliationDiscrepancies
                                .AsNoTracking()
                                .CountAsync(d => d.Environment == env
                                    && d.Status == ReconciliationDiscrepancyStatus.Open, ct);
                            if (openDiscrepancies > 0)
                            {
                                actions.Add(new DashboardActionItemDto(
                                    "billing-open-discrepancies", "Medium", "Billing", openDiscrepancies,
                                    "dashboard.actions.openDiscrepancies", "/billing/reconciliation",
                                    new Dictionary<string, string> { ["environment"] = env.ToString() }));
                            }

                            var failedJobs = await context.BillingScheduledJobs
                                .AsNoTracking()
                                .CountAsync(j => j.Environment == env
                                    && j.Status == BillingJobStatus.Failed, ct);
                            if (failedJobs > 0)
                            {
                                actions.Add(new DashboardActionItemDto(
                                    "billing-failed-jobs", "Medium", "Billing", failedJobs,
                                    "dashboard.actions.failedJobs", "/billing/jobs",
                                    new Dictionary<string, string> { ["status"] = "Failed", ["environment"] = env.ToString() }));
                            }
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch
                        {
                            partialErrorCode ??= DashboardReasonCodes.SourceError;
                        }
                    }
                }
            }

            var deduped = actions
                .GroupBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .Take(limit)
                .ToList();

            var state = partialErrorCode is not null
                ? deduped.Count > 0
                    ? DashboardWidgetStates.Stale
                    : partialErrorCode is DashboardReasonCodes.LiveModeDisabled or DashboardReasonCodes.UnsupportedCurrency
                        ? DashboardWidgetStates.Unavailable
                        : DashboardWidgetStates.Error
                : deduped.Count > 0
                    ? DashboardWidgetStates.Available
                    : DashboardWidgetStates.Empty;

            platformWide = new DashboardWidgetEnvelope<IReadOnlyList<DashboardActionItemDto>>(
                state,
                deduped.Count == 0 && state is DashboardWidgetStates.Error or DashboardWidgetStates.Unavailable
                    ? null
                    : deduped,
                partialErrorCode,
                utcNow);
        }

        return new PlatformDashboardActionsDto(
            GeneratedAtUtc: utcNow,
            Environment: env.ToString(),
            Currency: currency,
            IsTestPreview: isTestPreview,
            AssignedToMe: assignedToMe,
            PlatformWide: platformWide);
    }
}
