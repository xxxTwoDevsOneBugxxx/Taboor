using System.Data;
using System.Security.Cryptography;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.Billing.Payments.DTOs;
using Taboor_Application.Features.Billing.Payments.Queries.GetBillingPaymentById;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.ManualBilling.Commands.RecordManualPayment;

public sealed class RecordManualPaymentCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    IPaymentConfirmationProcessor confirmationProcessor,
    IBillingProofStorage proofStorage,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    ISender sender)
    : IRequestHandler<RecordManualPaymentCommand, BillingPaymentDetailDto>
{
    public async Task<BillingPaymentDetailDto> Handle(RecordManualPaymentCommand request, CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);

        if (!settings.AllowManualBilling)
            throw AppException.Conflict("Manual billing is currently disabled in billing settings.");

        var methodAllowed = request.Method switch
        {
            ManualPaymentMethod.Cash => settings.EnableCashPayments,
            ManualPaymentMethod.BankTransfer => settings.EnableBankTransferPayments,
            ManualPaymentMethod.InstaPay => settings.EnableInstaPayPayments,
            ManualPaymentMethod.MobileWallet => settings.EnableMobileWalletPayments,
            ManualPaymentMethod.Other => settings.EnableOtherManualPayments,
            _ => false
        };

        if (!methodAllowed)
            throw AppException.Conflict($"Manual payment method '{request.Method}' is disabled in billing settings.");

        var invoiceMeta = await context.BillingInvoices
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
            ?? throw AppException.NotFound("Invoice was not found.");

        if (invoiceMeta.Environment != settings.ActiveEnvironment)
        {
            throw AppException.Conflict(
                $"Invoice environment '{invoiceMeta.Environment}' does not match active billing environment '{settings.ActiveEnvironment}'.");
        }

        var amount = BillingMoney.RequirePositive(request.Amount, nameof(request.Amount));
        var normalizedKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();
        var normalizedExternalRef = string.IsNullOrWhiteSpace(request.ExternalReference) ? null : request.ExternalReference.Trim();
        var normalizedNotes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        var normalizedPaidAt = request.PaidAtUtc?.ToUniversalTime().ToString("O") ?? string.Empty;

        // Proof identity is part of the request. Historical presence-only fingerprints with uploaded proof
        // cannot establish equivalence and therefore fail closed on replay.
        var proofBytes = request.Proof is null ? null : await ReadProofBytesAsync(request.Proof.Content, ct);
        var proofIdentity = request.Proof is null ? null : BillingEntitlementTerminationHelper.ComputeRequestFingerprint(
            request.Proof.FileName,
            request.Proof.ContentType,
            Convert.ToHexString(SHA256.HashData(proofBytes!)));
        var requestFingerprint = request.Proof is null
            ? BillingEntitlementTerminationHelper.ComputeRequestFingerprint(
                "RecordManualPayment", invoiceMeta.Id, invoiceMeta.Environment, amount, invoiceMeta.Currency,
                request.Method, normalizedExternalRef ?? string.Empty, normalizedNotes ?? string.Empty,
                false, normalizedPaidAt)
            : BillingEntitlementTerminationHelper.ComputeRequestFingerprint(
                "RecordManualPayment", invoiceMeta.Id, invoiceMeta.Environment, amount, invoiceMeta.Currency,
                request.Method, normalizedExternalRef ?? string.Empty, normalizedNotes ?? string.Empty,
                true, proofIdentity, normalizedPaidAt);

        if (normalizedKey is not null)
        {
            var existing = await context.BillingPayments
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    p => p.TenantId == invoiceMeta.TenantId
                        && p.IdempotencyKey == normalizedKey,
                    ct);
            if (existing is not null)
            {
                EnsureIdempotencyMatchOrThrow(
                    existing,
                    invoiceMeta,
                    amount,
                    request.Method,
                    requestFingerprint,
                    normalizedExternalRef,
                    normalizedNotes,
                    request.PaidAtUtc,
                    request.Proof is not null);
                return await sender.Send(new GetBillingPaymentByIdQuery(existing.Id), ct);
            }
        }

        // P11-03: Persist payment, confirm allocation/receipt, and write required manual collection audit
        // inside a single atomic transaction so financial state and audit evidence cannot silently diverge.
        BillingPayment payment;
        try
        {
            await using var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            await context.Tenants
                .Where(t => t.Id == invoiceMeta.TenantId)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), ct);
            if (invoiceMeta.TenantSubscriptionId.HasValue)
            {
                await BillingLockHelper.LockSubscriptionAsync(context, invoiceMeta.TenantSubscriptionId.Value, ct);
            }
            await BillingLockHelper.LockInvoiceAsync(context, invoiceMeta.Id, ct);

            var invoice = await context.BillingInvoices
                .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
                ?? throw AppException.NotFound("Invoice was not found.");

            // Re-check idempotency after acquiring locks to handle concurrent duplicate requests safely.
            if (normalizedKey is not null)
            {
                var existingAfterLock = await context.BillingPayments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        p => p.TenantId == invoice.TenantId
                            && p.IdempotencyKey == normalizedKey,
                        ct);
                if (existingAfterLock is not null)
                {
                    EnsureIdempotencyMatchOrThrow(
                        existingAfterLock,
                        invoice,
                        amount,
                        request.Method,
                        requestFingerprint,
                        normalizedExternalRef,
                        normalizedNotes,
                        request.PaidAtUtc,
                        request.Proof is not null);
                    await tx.CommitAsync(ct);
                    return await sender.Send(new GetBillingPaymentByIdQuery(existingAfterLock.Id), ct);
                }
            }

            if (invoice.Status is not (InvoiceStatus.Unpaid or InvoiceStatus.PartiallyPaid or InvoiceStatus.Overdue))
                throw AppException.Conflict($"Cannot record payment for an invoice in '{invoice.Status}' status.");

            if (invoice.WorkflowType == BillingWorkflowType.Complimentary || invoice.Total == 0m)
                throw AppException.Conflict("Complimentary or zero-value invoices do not accept manual payments.");

            if (amount > invoice.OutstandingBalance)
            {
                throw AppException.Validation(new Dictionary<string, string[]>
                {
                    ["amount"] = [$"Manual payment amount ({amount:0.00}) cannot exceed outstanding balance ({invoice.OutstandingBalance:0.00})."]
                });
            }

            if (amount < invoice.OutstandingBalance && !settings.AllowPartialPayments)
            {
                throw AppException.Conflict("Partial payments are disabled in billing settings.");
            }

            payment = BillingPayment.CreatePending(
                tenantId: invoice.TenantId,
                gatewayKey: "manual",
                environment: invoice.Environment,
                workflowType: BillingWorkflowType.Manual,
                amount: amount,
                currency: invoice.Currency,
                internalReference: normalizedExternalRef,
                invoiceId: invoice.Id,
                tenantSubscriptionId: invoice.TenantSubscriptionId,
                manualPaymentMethod: request.Method,
                idempotencyKey: normalizedKey,
                recordedByUserId: currentUserService.UserId,
                notes: normalizedNotes,
                requestFingerprint: requestFingerprint);

            if (request.Proof is not null)
            {
                var stored = await proofStorage.SaveAsync(
                    invoice.TenantId,
                    payment.Id,
                    request.Proof.FileName,
                    request.Proof.ContentType,
                    new MemoryStream(proofBytes!, writable: false),
                    ct);
                payment.SetProofStoragePath(stored.RelativePath);
            }

            context.BillingPayments.Add(payment);
            await context.SaveChangesAsync(ct);

            await confirmationProcessor.ConfirmPaymentAsync(
                new PaymentConfirmationRequest(
                    PaymentId: payment.Id,
                    ExternalPaymentId: normalizedExternalRef,
                    VerifiedAmount: amount,
                    VerifiedCurrency: invoice.Currency,
                    PaidAtUtc: request.PaidAtUtc ?? DateTime.UtcNow,
                    ActorUserId: currentUserService.UserId,
                    Source: $"Manual:{request.Method}"),
                ct);

            await auditLogService.WriteAsync(
                new AuditLogEntry(
                    Action: HistoryEventKeys.BillingManualPaymentRecorded,
                    EntityType: "BillingPayment",
                    EntityId: payment.Id.ToString(),
                    NewValues: new Dictionary<string, object?>
                    {
                        ["InvoiceNumber"] = invoice.InvoiceNumber,
                        ["Method"] = request.Method.ToString(),
                        ["Amount"] = amount,
                        ["Currency"] = invoice.Currency,
                        ["HasProof"] = request.Proof is not null
                    },
                    EventKey: HistoryEventKeys.BillingManualPaymentRecorded,
                    ActionKey: HistoryActionKeys.Create,
                    ModuleKey: HistoryModuleKeys.Billing,
                    ResourceNameSnapshot: payment.InternalReference,
                    Scope: HistoryScope.Platform,
                    TenantId: invoice.TenantId),
                saveChanges: false,
                ct: ct);

            await context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (normalizedKey is not null &&
            BillingSqlExceptionClassifier.IsUniqueConstraintViolation(ex, "UX_BillingPayments_Tenant_IdempotencyKey"))
        {
            if (context is DbContext efContext)
                efContext.ChangeTracker.Clear();

            var winner = await context.BillingPayments
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    p => p.TenantId == invoiceMeta.TenantId
                        && p.IdempotencyKey == normalizedKey,
                    ct);
            if (winner is null)
                throw;

            EnsureIdempotencyMatchOrThrow(
                winner,
                invoiceMeta,
                amount,
                request.Method,
                requestFingerprint,
                normalizedExternalRef,
                normalizedNotes,
                request.PaidAtUtc,
                request.Proof is not null);
            return await sender.Send(new GetBillingPaymentByIdQuery(winner.Id), ct);
        }
        catch
        {
            if (context is DbContext efContext)
                efContext.ChangeTracker.Clear();
            throw;
        }

        return await sender.Send(new GetBillingPaymentByIdQuery(payment.Id), ct);
    }

    private static void EnsureIdempotencyMatchOrThrow(
        BillingPayment existing,
        BillingInvoice invoice,
        decimal amount,
        ManualPaymentMethod method,
        string requestFingerprint,
        string? externalReference,
        string? notes,
        DateTime? paidAtUtc,
        bool hasProof)
    {
        if (existing.Environment != invoice.Environment)
        {
            throw AppException.Conflict(
                "Idempotency key was already used in a different billing environment.");
        }

        var matchesCoreFields =
            existing.TenantId == invoice.TenantId
            && existing.Environment == invoice.Environment
            && existing.InvoiceId == invoice.Id
            && existing.Amount == amount
            && string.Equals(existing.Currency, invoice.Currency, StringComparison.OrdinalIgnoreCase)
            && existing.WorkflowType == BillingWorkflowType.Manual
            && existing.ManualPaymentMethod == method;

        var matchesFingerprint = string.Equals(existing.RequestFingerprint, requestFingerprint, StringComparison.Ordinal);

        if (string.IsNullOrWhiteSpace(existing.RequestFingerprint))
        {
            // Historical rows lack the original request fingerprint. A generated reference, implicit payment
            // timestamp, or uploaded proof cannot establish that a replay carries the original payload.
            var reconstructable = externalReference is not null
                && paidAtUtc.HasValue
                && existing.PaidAtUtc.HasValue
                && !hasProof
                && existing.ProofStoragePath is null;
            var matchesPersistedFields = reconstructable
                && string.Equals(existing.InternalReference, externalReference, StringComparison.Ordinal)
                && string.Equals(existing.Notes, notes, StringComparison.Ordinal)
                && existing.PaidAtUtc!.Value == paidAtUtc!.Value.ToUniversalTime();

            if (!matchesCoreFields || !matchesPersistedFields)
                throw AppException.Conflict("Legacy manual payment request cannot be verified against its idempotency key.");
            return;
        }

        if (!matchesCoreFields || !matchesFingerprint)
        {
            throw AppException.Conflict(
                "Idempotency key was already used for a different manual payment request.");
        }
    }

    private static async Task<byte[]> ReadProofBytesAsync(Stream content, CancellationToken ct)
    {
        const int maxProofBytes = 10 * 1024 * 1024;
        if (content.CanSeek)
            content.Position = 0;

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk.AsMemory(), ct)) > 0)
        {
            if (buffer.Length + read > maxProofBytes)
                throw AppException.Validation(new Dictionary<string, string[]>
                {
                    ["proof"] = ["Proof file size must not exceed 10 MB."]
                });
            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }
        return buffer.ToArray();
    }
}
