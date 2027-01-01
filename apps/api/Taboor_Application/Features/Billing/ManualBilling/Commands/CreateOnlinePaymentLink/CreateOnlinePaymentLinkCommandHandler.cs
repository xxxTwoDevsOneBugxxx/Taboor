using System.Data;
using System.Security.Cryptography;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Common;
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
        var normalizedIdempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? null
            : request.IdempotencyKey.Trim();
        var normalizedReturnUrl = string.IsNullOrWhiteSpace(request.ReturnUrl)
            ? null
            : request.ReturnUrl.Trim();

        // Phase 1: Acquire canonical locks (Tenant -> TenantSubscription -> BillingInvoice),
        // enforce idempotency and duplicate-collection guards, and durably persist the internal payment
        // BEFORE invoking the external payment gateway.
        BillingPayment payment;
        PaymentGateway gateway;
        IPaymentGatewayProvider provider;
        Guid tenantId;
        Guid? subscriptionId;
        Guid invoiceId;
        string invoiceNumber;
        BillingEnvironment environment;
        string currency;
        decimal amount;
        string customerEmail;
        string customerName;
        string requestFingerprint;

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
                throw AppException.Conflict("Invoice environment does not match active billing environment.");

            if (invoice.Status is not (InvoiceStatus.Unpaid or InvoiceStatus.PartiallyPaid or InvoiceStatus.Overdue))
                throw AppException.Conflict($"Cannot create a payment link for an invoice in '{invoice.Status}' status.");

            if (invoice.OutstandingBalance <= 0m || invoice.WorkflowType == BillingWorkflowType.Complimentary)
                throw AppException.Conflict("This invoice has no remaining payable balance.");

            // Resolve explicit gateway or default enabled payment-link gateway for this environment.
            PaymentGateway? resolvedGateway;
            if (!string.IsNullOrWhiteSpace(request.GatewayKey))
            {
                var normalizedKey = request.GatewayKey.Trim().ToLowerInvariant();
                resolvedGateway = await context.PaymentGateways
                    .AsNoTracking()
                    .FirstOrDefaultAsync(g => g.Key == normalizedKey && g.Environment == invoice.Environment, ct);
            }
            else
            {
                resolvedGateway = await context.PaymentGateways
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        g => g.IsDefault && g.IsEnabled && g.SupportsPaymentLinks && g.Environment == invoice.Environment,
                        ct)
                    ?? await context.PaymentGateways
                        .AsNoTracking()
                        .FirstOrDefaultAsync(
                            g => g.IsEnabled && g.SupportsPaymentLinks && g.Environment == invoice.Environment,
                            ct);
            }

            if (resolvedGateway is null || !resolvedGateway.IsEnabled || !resolvedGateway.SupportsPaymentLinks)
            {
                throw AppException.Conflict(
                    $"No enabled gateway supporting payment links is configured in '{invoice.Environment}' mode.");
            }

            gateway = resolvedGateway;
            provider = gatewayRegistry.GetProvider(gateway.Key)
                ?? throw AppException.Conflict($"Gateway adapter '{gateway.Key}' is not registered.");

            if (!provider.Capabilities.SupportsPaymentLinks)
                throw AppException.Conflict($"Gateway adapter '{gateway.Key}' does not support payment links.");

            requestFingerprint = BillingEntitlementTerminationHelper.ComputeRequestFingerprint(
                "CreateOnlinePaymentLink",
                invoice.Id,
                invoice.Environment,
                gateway.Key,
                request.ExpiresInHours,
                normalizedReturnUrl);

            // Idempotent replay check on OnlinePaymentLink.
            if (normalizedIdempotencyKey is not null)
            {
                var existingLink = await context.OnlinePaymentLinks
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        l => l.TenantId == invoice.TenantId
                            && l.Environment == invoice.Environment
                            && l.IdempotencyKey == normalizedIdempotencyKey,
                        ct);

                if (existingLink is not null)
                {
                    if (!BillingEntitlementTerminationHelper.MatchesRequestFingerprint(
                            existingLink.RequestFingerprint,
                            "CreateOnlinePaymentLink",
                            invoice.Id,
                            invoice.Environment,
                            gateway.Key,
                            request.ExpiresInHours,
                            normalizedReturnUrl))
                    {
                        throw AppException.Conflict(
                            "Idempotency key was already used for a different payment link request.");
                    }

                    await reserveTx.CommitAsync(ct);
                    return MapDto(existingLink);
                }

                // Prevent re-initiating a gateway call if a payment already reserved this idempotency key.
                var existingPayment = await context.BillingPayments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        p => p.TenantId == invoice.TenantId && p.IdempotencyKey == normalizedIdempotencyKey,
                        ct);

                if (existingPayment is not null)
                {
                    if (existingPayment.Environment != invoice.Environment || existingPayment.InvoiceId != invoice.Id)
                    {
                        throw AppException.Conflict(
                            "Idempotency key was already used for a different payment request.");
                    }

                    throw AppException.Conflict(
                        $"Idempotency key is already associated with payment '{existingPayment.InternalReference}' in '{existingPayment.Status}' status.");
                }
            }

            // Expire any stale active links for this invoice before checking active links.
            var now = DateTime.UtcNow;
            var activeLinks = await context.OnlinePaymentLinks
                .Where(l => l.InvoiceId == invoice.Id
                    && l.Environment == invoice.Environment
                    && l.Status == OnlinePaymentLinkStatus.Active)
                .ToListAsync(ct);

            var hasLiveActiveLink = false;
            foreach (var activeLink in activeLinks)
            {
                if (activeLink.ExpiresAtUtc <= now)
                {
                    activeLink.MarkExpired();
                }
                else
                {
                    hasLiveActiveLink = true;
                }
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
                    "An unresolved or pending payment already exists for this invoice. Verify or reconcile it before creating a new payment link.");
            }

            // C2: Always persist internal BillingPayment + Initiated attempt BEFORE calling external gateway.
            payment = BillingPayment.CreatePending(
                tenantId: invoice.TenantId,
                gatewayKey: gateway.Key,
                environment: invoice.Environment,
                workflowType: BillingWorkflowType.OnlinePaymentLink,
                amount: invoice.OutstandingBalance,
                currency: invoice.Currency,
                invoiceId: invoice.Id,
                tenantSubscriptionId: invoice.TenantSubscriptionId,
                paymentGatewayId: gateway.Id,
                idempotencyKey: normalizedIdempotencyKey,
                recordedByUserId: currentUserService.UserId,
                requestFingerprint: requestFingerprint);

            payment.RecordAttempt(PaymentAttemptStatus.Initiated);
            context.BillingPayments.Add(payment);

            tenantId = invoice.TenantId;
            subscriptionId = invoice.TenantSubscriptionId;
            invoiceId = invoice.Id;
            invoiceNumber = invoice.InvoiceNumber;
            environment = invoice.Environment;
            currency = invoice.Currency;
            amount = invoice.OutstandingBalance;
            customerEmail = invoice.TenantEmailSnapshot ?? "billing@taboor.local";
            customerName = invoice.TenantNameSnapshot ?? invoice.Tenant.Name;

            await context.SaveChangesAsync(ct);
            await reserveTx.CommitAsync(ct);
        }

        // Phase 2: Invoke external payment gateway outside database locks.
        GatewayCheckoutResult checkout;
        try
        {
            checkout = await provider.CreateCheckoutAsync(
                new GatewayCheckoutRequest(
                    tenantId,
                    invoiceId,
                    payment.Id,
                    payment.Amount,
                    payment.Currency,
                    payment.Environment,
                    customerEmail,
                    customerName,
                    normalizedReturnUrl),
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
            throw AppException.Conflict(
                "Payment was already confirmed while creating the payment link. No duplicate link was issued.");
        }

        // Preserve ExternalOrderId whenever returned (including partial failure / unknown timeout).
        if (!string.IsNullOrWhiteSpace(checkout.ExternalOrderId))
        {
            trackedPayment.SetExternalReferences(externalOrderId: checkout.ExternalOrderId);
        }

        if (!checkout.Succeeded)
        {
            var outcome = checkout.IsOutcomeUnknown ? PaymentAttemptStatus.Unknown : PaymentAttemptStatus.Failed;
            var outcomeAttempt = trackedPayment.RecordAttempt(
                outcome,
                externalAttemptId: checkout.ExternalOrderId,
                failureCode: checkout.FailureCode,
                failureMessageSafe: checkout.FailureMessageSafe);
            context.BillingPaymentAttempts.Add(outcomeAttempt);

            if (checkout.IsOutcomeUnknown)
                trackedPayment.MarkUnknown();
            else
                trackedPayment.MarkFailed();

            var eventKey = checkout.IsOutcomeUnknown
                ? HistoryEventKeys.BillingPaymentOutcomeUnknown
                : HistoryEventKeys.BillingPaymentFailed;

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
                        ["Status"] = trackedPayment.Status.ToString(),
                        ["ExternalOrderId"] = trackedPayment.ExternalOrderId,
                        ["FailureCode"] = checkout.FailureCode
                    },
                    EventKey: eventKey,
                    ActionKey: HistoryActionKeys.Update,
                    ModuleKey: HistoryModuleKeys.Billing,
                    ResourceNameSnapshot: trackedPayment.InternalReference,
                    Scope: HistoryScope.Platform,
                    TenantId: tenantId),
                saveChanges: false,
                ct: ct);

            await context.SaveChangesAsync(ct);
            await finalizeTx.CommitAsync(ct);

            throw AppException.Conflict(
                checkout.FailureMessageSafe ?? "Payment gateway failed to create payment link.");
        }

        var pendingAttempt = trackedPayment.RecordAttempt(
            PaymentAttemptStatus.Pending,
            externalAttemptId: checkout.ExternalOrderId ?? checkout.ExternalSessionId);
        context.BillingPaymentAttempts.Add(pendingAttempt);

        var tokenBytes = RandomNumberGenerator.GetBytes(24);
        var token = Convert.ToBase64String(tokenBytes).Replace("+", "-").Replace("/", "_").TrimEnd('=');

        var link = OnlinePaymentLink.Create(
            tenantId: tenantId,
            invoiceId: invoiceId,
            environment: environment,
            currency: currency,
            amount: amount,
            token: token,
            expiresAtUtc: DateTime.UtcNow.AddHours(request.ExpiresInHours),
            gatewayKey: gateway.Key,
            externalCheckoutUrl: checkout.RedirectUrl,
            externalOrderId: checkout.ExternalOrderId,
            createdByUserId: currentUserService.UserId,
            relatedPaymentId: trackedPayment.Id,
            idempotencyKey: normalizedIdempotencyKey,
            requestFingerprint: requestFingerprint);

        context.OnlinePaymentLinks.Add(link);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingPaymentLinkCreated,
                EntityType: "OnlinePaymentLink",
                EntityId: link.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["InvoiceNumber"] = invoiceNumber,
                    ["PaymentId"] = trackedPayment.Id,
                    ["Amount"] = link.Amount,
                    ["Currency"] = link.Currency,
                    ["ExpiresAtUtc"] = link.ExpiresAtUtc,
                    ["ExternalOrderId"] = link.ExternalOrderId
                },
                EventKey: HistoryEventKeys.BillingPaymentLinkCreated,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: invoiceNumber,
                Scope: HistoryScope.Platform,
                TenantId: tenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        await finalizeTx.CommitAsync(ct);

        return MapDto(link);
    }

    private static OnlinePaymentLinkDto MapDto(OnlinePaymentLink link) =>
        new(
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
            link.CreatedAtUtc,
            link.RelatedPaymentId);
}
