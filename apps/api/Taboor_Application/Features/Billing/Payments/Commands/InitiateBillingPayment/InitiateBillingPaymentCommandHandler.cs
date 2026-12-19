using System.Data;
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
        var normalizedKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? null
            : request.IdempotencyKey.Trim();
        var normalizedReturnUrl = string.IsNullOrWhiteSpace(request.ReturnUrl)
            ? null
            : request.ReturnUrl.Trim();

        BillingPayment payment;
        PaymentGateway gateway;
        IPaymentGatewayProvider provider;
        Guid tenantId;
        Guid? subscriptionId;
        Guid invoiceId;
        string invoiceNumber;
        string customerEmail;
        string customerName;

        // Phase 1: Acquire canonical locks (Tenant -> TenantSubscription -> BillingInvoice),
        // enforce idempotency fingerprint & duplicate-collection guards, and persist BillingPayment
        // BEFORE invoking the external payment gateway.
        await using (var reserveTx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
        {
            var meta = await context.BillingInvoices
                .AsNoTracking()
                .Where(i => i.Id == request.InvoiceId)
                .Select(i => new { i.Id, i.TenantId, i.TenantSubscriptionId })
                .FirstOrDefaultAsync(ct)
                ?? throw AppException.NotFound("Invoice was not found.");

            await context.Tenants
                .Where(t => t.Id == meta.TenantId)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);
            if (meta.TenantSubscriptionId.HasValue)
            {
                await BillingLockHelper.LockSubscriptionAsync(context, meta.TenantSubscriptionId.Value, ct);
            }
            await BillingLockHelper.LockInvoiceAsync(context, meta.Id, ct);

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

            PaymentGateway? resolvedGateway;
            if (!string.IsNullOrWhiteSpace(request.GatewayKey))
            {
                var normalizedGatewayKey = request.GatewayKey.Trim().ToLowerInvariant();
                resolvedGateway = await context.PaymentGateways
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        g => g.Key == normalizedGatewayKey && g.Environment == invoice.Environment,
                        ct);
            }
            else
            {
                resolvedGateway = await context.PaymentGateways
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        g => g.IsDefault && g.Environment == invoice.Environment,
                        ct);
            }

            if (resolvedGateway is null || !resolvedGateway.IsEnabled)
                throw AppException.Conflict("No enabled payment gateway is configured for the active environment.");

            gateway = resolvedGateway;

            if (!gateway.SupportsCheckout)
                throw AppException.Conflict($"Payment gateway '{gateway.Key}' does not support checkout in '{gateway.Environment}' mode.");

            provider = gatewayRegistry.GetProvider(gateway.Key)
                ?? throw AppException.Conflict($"Payment gateway adapter '{gateway.Key}' is not registered.");

            if (!provider.Capabilities.SupportsCheckout)
                throw AppException.Conflict($"Payment gateway adapter '{gateway.Key}' does not support checkout.");

            var requestFingerprint = BillingEntitlementTerminationHelper.ComputeRequestFingerprint(
                "InitiateBillingPayment",
                invoice.Id,
                invoice.Environment,
                gateway.Key,
                normalizedReturnUrl);

            if (normalizedKey is not null)
            {
                var existing = await context.BillingPayments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        p => p.TenantId == invoice.TenantId && p.IdempotencyKey == normalizedKey,
                        ct);

                if (existing is not null)
                {
                    if (existing.InvoiceId != invoice.Id
                        || existing.Environment != invoice.Environment
                        || !string.Equals(existing.GatewayKey, gateway.Key, StringComparison.OrdinalIgnoreCase)
                        || (existing.RequestFingerprint is not null
                            && !BillingEntitlementTerminationHelper.MatchesRequestFingerprint(
                                existing.RequestFingerprint,
                                "InitiateBillingPayment",
                                invoice.Id,
                                invoice.Environment,
                                gateway.Key,
                                normalizedReturnUrl)))
                    {
                        throw AppException.Conflict(
                            "Idempotency key was already used for a different payment initiation request.");
                    }

                    await reserveTx.CommitAsync(ct);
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

            // Auto-expire stale active payment links before blocking duplicates.
            var now = DateTime.UtcNow;
            var activeLinks = await context.OnlinePaymentLinks
                .Where(l => l.InvoiceId == invoice.Id
                    && l.Environment == invoice.Environment
                    && l.Status == OnlinePaymentLinkStatus.Active)
                .ToListAsync(ct);

            var hasLiveActiveLink = false;
            foreach (var link in activeLinks)
            {
                if (link.ExpiresAtUtc <= now)
                    link.MarkExpired();
                else
                    hasLiveActiveLink = true;
            }

            if (hasLiveActiveLink)
            {
                await context.SaveChangesAsync(ct);
                await reserveTx.CommitAsync(ct);
                throw AppException.Conflict(
                    "An active online payment link already exists for this invoice.");
            }

            var hasUnresolvedPayment = await context.BillingPayments
                .AsNoTracking()
                .AnyAsync(
                    p => p.InvoiceId == invoice.Id
                        && p.Environment == invoice.Environment
                        && (p.Status == PaymentStatus.Unknown || p.Status == PaymentStatus.Pending),
                    ct);
            if (hasUnresolvedPayment)
            {
                await context.SaveChangesAsync(ct);
                await reserveTx.CommitAsync(ct);
                throw AppException.Conflict(
                    "An unresolved or pending payment already exists for this invoice. Verify or reconcile it before initiating another payment.");
            }

            payment = BillingPayment.CreatePending(
                tenantId: invoice.TenantId,
                gatewayKey: gateway.Key,
                environment: invoice.Environment,
                workflowType: BillingWorkflowType.AutomaticOnline,
                amount: invoice.OutstandingBalance,
                currency: invoice.Currency,
                invoiceId: invoice.Id,
                tenantSubscriptionId: invoice.TenantSubscriptionId,
                paymentGatewayId: gateway.Id,
                idempotencyKey: normalizedKey,
                recordedByUserId: currentUserService.UserId,
                requestFingerprint: requestFingerprint);

            payment.RecordAttempt(PaymentAttemptStatus.Initiated);
            context.BillingPayments.Add(payment);

            tenantId = invoice.TenantId;
            subscriptionId = invoice.TenantSubscriptionId;
            invoiceId = invoice.Id;
            invoiceNumber = invoice.InvoiceNumber;
            customerEmail = invoice.TenantEmailSnapshot ?? "billing@taboor.local";
            customerName = invoice.TenantNameSnapshot ?? invoice.Tenant.Name;

            await context.SaveChangesAsync(ct);
            await reserveTx.CommitAsync(ct);
        }

        // Phase 2: Call external gateway outside DB locks.
        GatewayCheckoutResult checkout;
        try
        {
            checkout = await provider.CreateCheckoutAsync(
                new GatewayCheckoutRequest(
                    TenantId: tenantId,
                    InvoiceId: invoiceId,
                    PaymentId: payment.Id,
                    Amount: payment.Amount,
                    Currency: payment.Currency,
                    Environment: payment.Environment,
                    CustomerEmail: customerEmail,
                    CustomerName: customerName,
                    ReturnUrl: normalizedReturnUrl),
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

        // Phase 3: Persist outcome atomically under canonical locks.
        // Clear stale Phase 1 entities so Phase 3 always reads fresh DB state (e.g., if a webhook arrived during Phase 2).
        if (context is DbContext efContext)
        {
            efContext.ChangeTracker.Clear();
        }

        await using var finalizeTx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await context.Tenants
            .Where(t => t.Id == tenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);
        if (subscriptionId.HasValue)
        {
            await BillingLockHelper.LockSubscriptionAsync(context, subscriptionId.Value, ct);
        }
        await BillingLockHelper.LockInvoiceAsync(context, invoiceId, ct);
        await BillingLockHelper.LockPaymentAsync(context, payment.Id, ct);

        var trackedPayment = await context.BillingPayments
            .Include(p => p.Attempts)
            .FirstAsync(p => p.Id == payment.Id, ct);

        // If a concurrent webhook already confirmed the payment while Phase 2 was in flight,
        // never downgrade status or throw InvalidOperationException.
        if (trackedPayment.Status is PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded)
        {
            await finalizeTx.CommitAsync(ct);
            return new InitiateBillingPaymentResultDto(
                trackedPayment.Id,
                trackedPayment.InternalReference,
                trackedPayment.Status,
                trackedPayment.GatewayKey,
                trackedPayment.Environment,
                trackedPayment.Amount,
                trackedPayment.Currency,
                trackedPayment.ExternalOrderId,
                RedirectUrl: null);
        }

        // Preserve ExternalOrderId whenever returned (including partial failure / timeout).
        if (!string.IsNullOrWhiteSpace(checkout.ExternalOrderId))
        {
            trackedPayment.SetExternalReferences(externalOrderId: checkout.ExternalOrderId);
        }

        string eventKey;
        if (checkout.Succeeded)
        {
            var pendingAttempt = trackedPayment.RecordAttempt(
                PaymentAttemptStatus.Pending,
                externalAttemptId: checkout.ExternalOrderId ?? checkout.ExternalSessionId);
            context.BillingPaymentAttempts.Add(pendingAttempt);
            eventKey = HistoryEventKeys.BillingPaymentInitiated;
        }
        else if (checkout.IsOutcomeUnknown)
        {
            var unknownAttempt = trackedPayment.RecordAttempt(
                PaymentAttemptStatus.Unknown,
                externalAttemptId: checkout.ExternalOrderId,
                failureCode: checkout.FailureCode,
                failureMessageSafe: checkout.FailureMessageSafe);
            context.BillingPaymentAttempts.Add(unknownAttempt);
            trackedPayment.MarkUnknown();
            eventKey = HistoryEventKeys.BillingPaymentOutcomeUnknown;
        }
        else
        {
            var failedAttempt = trackedPayment.RecordAttempt(
                PaymentAttemptStatus.Failed,
                externalAttemptId: checkout.ExternalOrderId,
                failureCode: checkout.FailureCode,
                failureMessageSafe: checkout.FailureMessageSafe);
            context.BillingPaymentAttempts.Add(failedAttempt);
            trackedPayment.MarkFailed();
            eventKey = HistoryEventKeys.BillingPaymentFailed;
        }

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: eventKey,
                EntityType: "BillingPayment",
                EntityId: trackedPayment.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["InternalReference"] = trackedPayment.InternalReference,
                    ["InvoiceNumber"] = invoiceNumber,
                    ["GatewayKey"] = trackedPayment.GatewayKey,
                    ["Environment"] = trackedPayment.Environment.ToString(),
                    ["Amount"] = trackedPayment.Amount,
                    ["Currency"] = trackedPayment.Currency,
                    ["Status"] = trackedPayment.Status.ToString(),
                    ["ExternalOrderId"] = trackedPayment.ExternalOrderId
                },
                EventKey: eventKey,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: trackedPayment.InternalReference,
                Scope: HistoryScope.Platform,
                TenantId: trackedPayment.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        await finalizeTx.CommitAsync(ct);

        return new InitiateBillingPaymentResultDto(
            trackedPayment.Id,
            trackedPayment.InternalReference,
            trackedPayment.Status,
            trackedPayment.GatewayKey,
            trackedPayment.Environment,
            trackedPayment.Amount,
            trackedPayment.Currency,
            trackedPayment.ExternalOrderId,
            checkout.RedirectUrl);
    }
}
