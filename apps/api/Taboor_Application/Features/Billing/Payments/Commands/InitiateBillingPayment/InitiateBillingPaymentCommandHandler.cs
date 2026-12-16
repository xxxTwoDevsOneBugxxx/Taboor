using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Payments.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Payments.Commands.InitiateBillingPayment;

public sealed class InitiateBillingPaymentCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    IPaymentGatewayRegistry gatewayRegistry,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<InitiateBillingPaymentCommand, InitiateBillingPaymentResultDto>
{
    public async Task<InitiateBillingPaymentResultDto> Handle(
        InitiateBillingPaymentCommand request,
        CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);

        var invoice = await context.BillingInvoices
            .Include(i => i.Tenant)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        if (invoice.Environment != settings.ActiveEnvironment)
        {
            throw AppException.Conflict(
                $"Invoice environment '{invoice.Environment}' does not match active billing environment '{settings.ActiveEnvironment}'.");
        }

        if (invoice.Status is not (InvoiceStatus.Unpaid or InvoiceStatus.PartiallyPaid or InvoiceStatus.Overdue))
            throw AppException.Conflict($"Cannot initiate payment for an invoice in '{invoice.Status}' status.");

        if (invoice.OutstandingBalance <= 0m || invoice.WorkflowType == BillingWorkflowType.Complimentary)
            throw AppException.Conflict("This invoice has no remaining payable balance.");

        if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            var normalizedKey = request.IdempotencyKey.Trim();
            var existing = await context.BillingPayments
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    p => p.TenantId == invoice.TenantId
                        && p.Environment == invoice.Environment
                        && p.IdempotencyKey == normalizedKey,
                    ct);
            if (existing is not null)
            {
                return new InitiateBillingPaymentResultDto(
                    existing.Id,
                    existing.InternalReference,
                    existing.Status,
                    existing.GatewayKey,
                    existing.Environment,
                    existing.Amount,
                    existing.Currency,
                    existing.ExternalOrderId,
                    RedirectUrl: null);
            }
        }

        PaymentGateway? gateway;
        if (!string.IsNullOrWhiteSpace(request.GatewayKey))
        {
            var normalizedGatewayKey = request.GatewayKey.Trim().ToLowerInvariant();
            gateway = await context.PaymentGateways
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    g => g.Key == normalizedGatewayKey && g.Environment == invoice.Environment,
                    ct);
        }
        else
        {
            gateway = await context.PaymentGateways
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    g => g.IsDefault && g.Environment == invoice.Environment,
                    ct);
        }

        if (gateway is null || !gateway.IsEnabled)
            throw AppException.Conflict("No enabled payment gateway is configured for the active environment.");

        if (!gateway.SupportsCheckout)
            throw AppException.Conflict($"Payment gateway '{gateway.Key}' does not support checkout in '{gateway.Environment}' mode.");

        var provider = gatewayRegistry.GetProvider(gateway.Key)
            ?? throw AppException.Conflict($"Payment gateway adapter '{gateway.Key}' is not registered.");

        if (!provider.Capabilities.SupportsCheckout)
            throw AppException.Conflict($"Payment gateway adapter '{gateway.Key}' does not support checkout.");

        var hasUnknownPayment = await context.BillingPayments
            .AsNoTracking()
            .AnyAsync(p => p.InvoiceId == invoice.Id
                && p.Environment == invoice.Environment
                && p.Status == PaymentStatus.Unknown, ct);
        if (hasUnknownPayment)
        {
            throw AppException.Conflict(
                "An unresolved payment with unknown gateway outcome already exists for this invoice. Reconcile it before initiating another payment.");
        }

        var payment = BillingPayment.CreatePending(
            tenantId: invoice.TenantId,
            gatewayKey: gateway.Key,
            environment: invoice.Environment,
            workflowType: BillingWorkflowType.AutomaticOnline,
            amount: invoice.OutstandingBalance,
            currency: invoice.Currency,
            invoiceId: invoice.Id,
            tenantSubscriptionId: invoice.TenantSubscriptionId,
            paymentGatewayId: gateway.Id,
            idempotencyKey: request.IdempotencyKey,
            recordedByUserId: currentUserService.UserId);

        payment.RecordAttempt(PaymentAttemptStatus.Initiated);
        context.BillingPayments.Add(payment);
        await context.SaveChangesAsync(ct);

        GatewayCheckoutResult checkout;
        try
        {
            checkout = await provider.CreateCheckoutAsync(
                new GatewayCheckoutRequest(
                    TenantId: invoice.TenantId,
                    InvoiceId: invoice.Id,
                    PaymentId: payment.Id,
                    Amount: payment.Amount,
                    Currency: payment.Currency,
                    Environment: payment.Environment,
                    CustomerEmail: invoice.TenantEmailSnapshot ?? "billing@taboor.local",
                    CustomerName: invoice.TenantNameSnapshot ?? invoice.Tenant.Name,
                    ReturnUrl: request.ReturnUrl),
                ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            checkout = new GatewayCheckoutResult(
                false, null, null, null,
                "GATEWAY_COMMUNICATION_ERROR",
                "Unable to communicate with payment gateway.",
                IsOutcomeUnknown: true);
        }

        if (checkout.Succeeded)
        {
            payment.SetExternalReferences(externalOrderId: checkout.ExternalOrderId);
            var pendingAttempt = payment.RecordAttempt(
                PaymentAttemptStatus.Pending,
                externalAttemptId: checkout.ExternalOrderId ?? checkout.ExternalSessionId);
            context.BillingPaymentAttempts.Add(pendingAttempt);
        }
        else if (checkout.IsOutcomeUnknown)
        {
            payment.SetExternalReferences(externalOrderId: checkout.ExternalOrderId);
            var unknownAttempt = payment.RecordAttempt(
                PaymentAttemptStatus.Unknown,
                externalAttemptId: checkout.ExternalOrderId,
                failureCode: checkout.FailureCode,
                failureMessageSafe: checkout.FailureMessageSafe);
            context.BillingPaymentAttempts.Add(unknownAttempt);
            payment.MarkUnknown();
        }
        else
        {
            var failedAttempt = payment.RecordAttempt(
                PaymentAttemptStatus.Failed,
                externalAttemptId: checkout.ExternalOrderId,
                failureCode: checkout.FailureCode,
                failureMessageSafe: checkout.FailureMessageSafe);
            context.BillingPaymentAttempts.Add(failedAttempt);
            payment.MarkFailed();
        }

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: checkout.Succeeded ? HistoryEventKeys.BillingPaymentInitiated : HistoryEventKeys.BillingPaymentFailed,
                EntityType: "BillingPayment",
                EntityId: payment.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["InternalReference"] = payment.InternalReference,
                    ["InvoiceNumber"] = invoice.InvoiceNumber,
                    ["GatewayKey"] = payment.GatewayKey,
                    ["Environment"] = payment.Environment.ToString(),
                    ["Amount"] = payment.Amount,
                    ["Currency"] = payment.Currency,
                    ["Status"] = payment.Status.ToString()
                },
                EventKey: checkout.Succeeded ? HistoryEventKeys.BillingPaymentInitiated : HistoryEventKeys.BillingPaymentFailed,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: payment.InternalReference,
                Scope: HistoryScope.Platform,
                TenantId: payment.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);

        return new InitiateBillingPaymentResultDto(
            payment.Id,
            payment.InternalReference,
            payment.Status,
            payment.GatewayKey,
            payment.Environment,
            payment.Amount,
            payment.Currency,
            payment.ExternalOrderId,
            checkout.RedirectUrl);
    }
}
