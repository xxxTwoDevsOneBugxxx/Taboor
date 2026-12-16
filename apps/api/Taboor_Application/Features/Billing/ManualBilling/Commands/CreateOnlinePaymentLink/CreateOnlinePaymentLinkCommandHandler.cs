using System.Security.Cryptography;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.ManualBilling.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.ManualBilling.Commands.CreateOnlinePaymentLink;

public sealed class CreateOnlinePaymentLinkCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    IPaymentGatewayRegistry gatewayRegistry,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<CreateOnlinePaymentLinkCommand, OnlinePaymentLinkDto>
{
    public async Task<OnlinePaymentLinkDto> Handle(CreateOnlinePaymentLinkCommand request, CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);

        var invoice = await context.BillingInvoices
            .Include(i => i.Tenant)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        if (invoice.Environment != settings.ActiveEnvironment)
            throw AppException.Conflict("Invoice environment does not match active billing environment.");

        if (invoice.Status is not (InvoiceStatus.Unpaid or InvoiceStatus.PartiallyPaid or InvoiceStatus.Overdue))
            throw AppException.Conflict($"Cannot create a payment link for an invoice in '{invoice.Status}' status.");

        if (invoice.OutstandingBalance <= 0m || invoice.WorkflowType == BillingWorkflowType.Complimentary)
            throw AppException.Conflict("This invoice has no remaining payable balance.");

        string? gatewayKey = null;
        string? externalCheckoutUrl = null;
        string? externalOrderId = null;
        Guid? relatedPaymentId = null;

        if (!string.IsNullOrWhiteSpace(request.GatewayKey))
        {
            var normalizedKey = request.GatewayKey.Trim().ToLowerInvariant();
            var gateway = await context.PaymentGateways
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.Key == normalizedKey && g.Environment == invoice.Environment, ct);

            if (gateway is null || !gateway.IsEnabled || !gateway.SupportsPaymentLinks)
                throw AppException.Conflict($"Gateway '{normalizedKey}' does not support payment links in '{invoice.Environment}' mode.");

            var provider = gatewayRegistry.GetProvider(gateway.Key)
                ?? throw AppException.Conflict($"Gateway adapter '{gateway.Key}' is not registered.");

            if (!provider.Capabilities.SupportsPaymentLinks)
                throw AppException.Conflict($"Gateway adapter '{gateway.Key}' does not support payment links.");

            var hasUnknownPayment = await context.BillingPayments
                .AsNoTracking()
                .AnyAsync(p => p.InvoiceId == invoice.Id
                    && p.Environment == invoice.Environment
                    && p.Status == PaymentStatus.Unknown, ct);
            if (hasUnknownPayment)
                throw AppException.Conflict("An unresolved payment with unknown gateway outcome already exists for this invoice.");

            // C2: Persist internal BillingPayment + Initiated attempt BEFORE calling external gateway.
            var payment = BillingPayment.CreatePending(
                tenantId: invoice.TenantId,
                gatewayKey: gateway.Key,
                environment: invoice.Environment,
                workflowType: BillingWorkflowType.OnlinePaymentLink,
                amount: invoice.OutstandingBalance,
                currency: invoice.Currency,
                invoiceId: invoice.Id,
                tenantSubscriptionId: invoice.TenantSubscriptionId,
                paymentGatewayId: gateway.Id,
                recordedByUserId: currentUserService.UserId);

            payment.RecordAttempt(PaymentAttemptStatus.Initiated);
            context.BillingPayments.Add(payment);
            await context.SaveChangesAsync(ct);

            GatewayCheckoutResult checkout;
            try
            {
                checkout = await provider.CreateCheckoutAsync(
                    new GatewayCheckoutRequest(
                        invoice.TenantId,
                        invoice.Id,
                        payment.Id,
                        payment.Amount,
                        payment.Currency,
                        payment.Environment,
                        invoice.TenantEmailSnapshot ?? "billing@taboor.local",
                        invoice.TenantNameSnapshot ?? invoice.Tenant.Name,
                        request.ReturnUrl),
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

                gatewayKey = gateway.Key;
                externalCheckoutUrl = checkout.RedirectUrl;
                externalOrderId = checkout.ExternalOrderId;
                relatedPaymentId = payment.Id;
            }
            else
            {
                var outcome = checkout.IsOutcomeUnknown ? PaymentAttemptStatus.Unknown : PaymentAttemptStatus.Failed;
                var failedAttempt = payment.RecordAttempt(
                    outcome,
                    externalAttemptId: checkout.ExternalOrderId,
                    failureCode: checkout.FailureCode,
                    failureMessageSafe: checkout.FailureMessageSafe);
                context.BillingPaymentAttempts.Add(failedAttempt);
                if (checkout.IsOutcomeUnknown)
                    payment.MarkUnknown();
                else
                    payment.MarkFailed();

                await context.SaveChangesAsync(ct);
                throw AppException.Conflict(checkout.FailureMessageSafe ?? "Payment gateway failed to create payment link.");
            }
        }

        var tokenBytes = RandomNumberGenerator.GetBytes(24);
        var token = Convert.ToBase64String(tokenBytes).Replace("+", "-").Replace("/", "_").TrimEnd('=');

        var link = OnlinePaymentLink.Create(
            tenantId: invoice.TenantId,
            invoiceId: invoice.Id,
            environment: invoice.Environment,
            currency: invoice.Currency,
            amount: invoice.OutstandingBalance,
            token: token,
            expiresAtUtc: DateTime.UtcNow.AddHours(request.ExpiresInHours),
            gatewayKey: gatewayKey,
            externalCheckoutUrl: externalCheckoutUrl,
            externalOrderId: externalOrderId,
            createdByUserId: currentUserService.UserId,
            relatedPaymentId: relatedPaymentId);

        context.OnlinePaymentLinks.Add(link);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingPaymentLinkCreated,
                EntityType: "OnlinePaymentLink",
                EntityId: link.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["InvoiceNumber"] = invoice.InvoiceNumber,
                    ["Amount"] = link.Amount,
                    ["Currency"] = link.Currency,
                    ["ExpiresAtUtc"] = link.ExpiresAtUtc
                },
                EventKey: HistoryEventKeys.BillingPaymentLinkCreated,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: invoice.InvoiceNumber,
                Scope: HistoryScope.Platform,
                TenantId: invoice.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);

        return new OnlinePaymentLinkDto(
            link.Id,
            link.TenantId,
            link.InvoiceId,
            link.Environment,
            link.Currency,
            link.Amount,
            link.Token,
            link.Status,
            link.GatewayKey,
            link.ExternalCheckoutUrl,
            link.ExternalOrderId,
            link.ExpiresAtUtc,
            link.CreatedAtUtc);
    }
}
