using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Common;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Infrastructure.Services.Billing.Paymob;

public sealed record PaymobWebhookProcessResult(
    bool Duplicate,
    string Status,
    Guid? PaymentId,
    string? Message);

public interface IPaymobWebhookProcessor
{
    Task<PaymobWebhookProcessResult> ProcessAsync(
        string rawPayload,
        string? hmacQueryOrHeader,
        CancellationToken ct = default);
}

public sealed class PaymobWebhookProcessor(
    IApplicationDbContext context,
    IBillingCredentialProtector credentialProtector,
    IPaymentConfirmationProcessor confirmationProcessor,
    IAuditLogService auditLogService,
    ILogger<PaymobWebhookProcessor> logger,
    IPaymobConfigurationResolver? configResolver = null) : IPaymobWebhookProcessor
{
    private readonly IPaymobConfigurationResolver _configResolver =
        configResolver ?? new PaymobConfigurationResolver(context, credentialProtector);
    public async Task<PaymobWebhookProcessResult> ProcessAsync(
        string rawPayload,
        string? hmacQueryOrHeader,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawPayload))
            throw AppException.Validation(new Dictionary<string, string[]> { ["payload"] = ["Webhook payload is required."] });

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawPayload);
        }
        catch (JsonException)
        {
            throw AppException.Validation(new Dictionary<string, string[]> { ["payload"] = ["Invalid JSON webhook payload."] });
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (!TryValidateNoDuplicateProperties(root))
                throw AppException.Validation(new Dictionary<string, string[]> { ["payload"] = ["Webhook JSON payload contains duplicate properties."] });

            if (!root.TryGetProperty("obj", out var obj) || obj.ValueKind != JsonValueKind.Object)
                throw AppException.Validation(new Dictionary<string, string[]> { ["obj"] = ["Missing transaction 'obj' payload."] });

            var eventType = root.TryGetProperty("type", out var typeEl) ? typeEl.GetString() ?? "TRANSACTION" : "TRANSACTION";
            var txId = ReadScalarString(obj, "id");
            var orderId = obj.TryGetProperty("order", out var orderEl) && orderEl.ValueKind == JsonValueKind.Object
                ? ReadScalarString(orderEl, "id")
                : null;
            var merchantOrderId = obj.TryGetProperty("order", out var orderEl2) && orderEl2.ValueKind == JsonValueKind.Object
                ? ReadScalarString(orderEl2, "merchant_order_id")
                : null;

            var success = obj.TryGetProperty("success", out var sEl) && sEl.ValueKind == JsonValueKind.True;
            var pending = obj.TryGetProperty("pending", out var pEl) && pEl.ValueKind == JsonValueKind.True;
            var isVoided = obj.TryGetProperty("is_voided", out var vEl) && vEl.ValueKind == JsonValueKind.True;
            var isRefunded = obj.TryGetProperty("is_refunded", out var rEl) && rEl.ValueKind == JsonValueKind.True;
            var hasIsLive = obj.TryGetProperty("is_live", out var lEl) && lEl.ValueKind is JsonValueKind.True or JsonValueKind.False;
            var isLive = hasIsLive && lEl.ValueKind == JsonValueKind.True;
            var integrationId = ReadScalarString(obj, "integration_id");

            // Resolve environment & payment first so Test/Live HMAC secrets remain strictly isolated.
            BillingPayment? payment = null;
            if (Guid.TryParseExact(merchantOrderId, "N", out var parsedPaymentId) || Guid.TryParse(merchantOrderId, out parsedPaymentId))
            {
                payment = await context.BillingPayments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == parsedPaymentId, ct);
            }

            if (payment is null && !string.IsNullOrWhiteSpace(orderId))
            {
                var orderLookupQuery = context.BillingPayments
                    .AsNoTracking()
                    .Where(p => p.ExternalOrderId == orderId && p.GatewayKey == "paymob");
                if (hasIsLive)
                {
                    var envFilter = isLive ? BillingEnvironment.Live : BillingEnvironment.Test;
                    orderLookupQuery = orderLookupQuery.Where(p => p.Environment == envFilter);
                }

                payment = await orderLookupQuery.FirstOrDefaultAsync(ct);
            }

            var environment = payment?.Environment ?? (isLive ? BillingEnvironment.Live : BillingEnvironment.Test);

            var gateway = await _configResolver.ResolveAsync(environment, ct);
            if (gateway is null)
                throw AppException.Unauthorized("Webhook verification failed.");

            var hmacSecret = gateway.HmacSecret;

            if (string.IsNullOrWhiteSpace(hmacSecret) ||
                !PaymobHmacVerifier.VerifyTransactionCallback(obj, hmacQueryOrHeader, hmacSecret))
            {
                throw AppException.Unauthorized("Invalid webhook signature.");
            }

            var externalEventId = string.IsNullOrWhiteSpace(txId)
                ? $"hash:{ComputeCanonicalJsonSha256Hex(root)[..24]}"
                : $"tx:{txId}:{eventType}:{(success ? 1 : 0)}:{(pending ? 1 : 0)}";
            var rawPayloadHash = ComputeSha256Hex(rawPayload);
            var canonicalPayloadHash = ComputeCanonicalJsonSha256Hex(root);
            WebhookEventLog? webhookLog = null;

            try
            {

                var existingEvent = await context.WebhookEventLogs
                    .FirstOrDefaultAsync(
                        w => w.ProviderKey == "paymob"
                            && w.Environment == environment
                            && w.ExternalEventId == externalEventId,
                        ct);

                if (existingEvent is not null && !MatchesStoredPayloadHash(existingEvent.PayloadHash, rawPayloadHash, canonicalPayloadHash))
                {
                    await RecordPayloadConflictAsync(existingEvent, environment, externalEventId, canonicalPayloadHash, ct);
                    throw AppException.Conflict("Webhook event identity is already associated with a different payload.");
                }

                if (existingEvent is not null && existingEvent.Status == WebhookProcessingStatus.Processed)
                {
                    return new PaymobWebhookProcessResult(
                        Duplicate: true,
                        Status: "DuplicateIgnored",
                        PaymentId: existingEvent.RelatedPaymentId ?? payment?.Id,
                        Message: "Duplicate webhook ignored idempotently.");
                }

                var summary = JsonSerializer.Serialize(new
                {
                    type = eventType,
                    txId,
                    orderId,
                    merchantOrderId,
                    success,
                    pending,
                    isVoided,
                    isRefunded,
                    environment = environment.ToString()
                });

                webhookLog = existingEvent ?? WebhookEventLog.CreateReceived(
                    providerKey: "paymob",
                    environment: environment,
                    externalEventId: externalEventId,
                    eventType: eventType,
                    payloadHash: canonicalPayloadHash,
                    sanitizedPayloadSummary: summary,
                    externalTransactionId: txId,
                    externalOrderId: orderId);

                if (existingEvent is null)
                {
                    context.WebhookEventLogs.Add(webhookLog);
                    try
                    {
                        await context.SaveChangesAsync(ct);
                    }
                    catch (DbUpdateException ex) when (BillingSqlExceptionClassifier.IsUniqueConstraintViolation(
                        ex, "UX_WebhookEventLogs_Provider_Env_ExternalEventId"))
                    {
                        return await ResolveConcurrentEventAsync(
                            environment, externalEventId, rawPayloadHash, canonicalPayloadHash, payment?.Id, ct);
                    }
                }

                if (payment is null)
                {
                    webhookLog.MarkFailed("No matching internal payment found for webhook.");
                    await context.SaveChangesAsync(ct);
                    throw AppException.Conflict("No matching payment found; retry webhook delivery.");
                }

                if (string.IsNullOrWhiteSpace(txId) || string.IsNullOrWhiteSpace(orderId) || !hasIsLive)
                {
                    webhookLog.MarkFailed("Webhook missing required transaction, order, or environment fields.", payment.Id);
                    await context.SaveChangesAsync(ct);
                    throw AppException.Validation(new Dictionary<string, string[]>
                    {
                        ["obj"] = ["Webhook payload missing required binding fields (id, order.id, is_live)."]
                    });
                }

                var webhookEnvironment = isLive ? BillingEnvironment.Live : BillingEnvironment.Test;
                if (payment.Environment != environment || payment.Environment != webhookEnvironment)
                {
                    webhookLog.MarkFailed("Environment mismatch between webhook and payment.", payment.Id);
                    await context.SaveChangesAsync(ct);
                    throw AppException.Conflict("Webhook environment mismatch.");
                }

                if (string.IsNullOrWhiteSpace(gateway.IntegrationId)
                    || string.IsNullOrWhiteSpace(integrationId)
                    || !string.Equals(integrationId, gateway.IntegrationId, StringComparison.Ordinal))
                {
                    webhookLog.MarkFailed("IntegrationId missing or mismatch between webhook and gateway.", payment.Id);
                    await context.SaveChangesAsync(ct);
                    throw AppException.Conflict("Webhook integration ID mismatch.");
                }

                if (!string.IsNullOrWhiteSpace(merchantOrderId))
                {
                    var matchesMerchantOrder =
                        (Guid.TryParseExact(merchantOrderId, "N", out var moGuid) || Guid.TryParse(merchantOrderId, out moGuid))
                        && moGuid == payment.Id;
                    if (!matchesMerchantOrder)
                    {
                        webhookLog.MarkFailed("MerchantOrderId mismatch between webhook and payment.", payment.Id);
                        await context.SaveChangesAsync(ct);
                        throw AppException.Conflict("Webhook merchant order ID mismatch.");
                    }
                }

                if (!string.IsNullOrWhiteSpace(payment.ExternalOrderId))
                {
                    if (!string.Equals(payment.ExternalOrderId, orderId, StringComparison.Ordinal))
                    {
                        webhookLog.MarkFailed("OrderId mismatch between webhook and payment.", payment.Id);
                        await context.SaveChangesAsync(ct);
                        throw AppException.Conflict("Webhook order ID mismatch.");
                    }
                }
                else if (string.IsNullOrWhiteSpace(merchantOrderId))
                {
                    webhookLog.MarkFailed("Payment has no persisted ExternalOrderId and webhook lacks merchant_order_id binding.", payment.Id);
                    await context.SaveChangesAsync(ct);
                    throw AppException.Conflict("Webhook missing order binding.");
                }
                else
                {
                    // Fail closed if the webhook's order.id is already bound to a different payment in this gateway/environment.
                    var orderOwnedByAnotherPayment = await context.BillingPayments
                        .AsNoTracking()
                        .AnyAsync(
                            p => p.GatewayKey == "paymob"
                                && p.Environment == environment
                                && p.ExternalOrderId == orderId
                                && p.Id != payment.Id,
                            ct);

                    if (orderOwnedByAnotherPayment)
                    {
                        webhookLog.MarkFailed("OrderId is already bound to a different payment.", payment.Id);
                        await context.SaveChangesAsync(ct);
                        throw AppException.Conflict("Webhook order ID is already bound to a different payment.");
                    }
                }

                decimal? amount = obj.TryGetProperty("amount_cents", out var amtEl) && amtEl.TryGetInt64(out var cents)
                    ? BillingMoney.Round(cents / 100m)
                    : null;
                var currency = obj.TryGetProperty("currency", out var curEl) ? curEl.GetString() : null;

                if (!amount.HasValue || amount.Value <= 0m || string.IsNullOrWhiteSpace(currency)
                    || amount.Value != payment.Amount
                    || !string.Equals(currency, payment.Currency, StringComparison.OrdinalIgnoreCase))
                {
                    webhookLog.MarkFailed("Amount or currency mismatch between webhook and payment.", payment.Id);
                    await context.SaveChangesAsync(ct);
                    throw AppException.Conflict("Webhook amount or currency mismatch.");
                }

                try
                {
                    if (pending)
                    {
                        await confirmationProcessor.RecordNonSuccessOutcomeAsync(
                            new PaymentOutcomeRequest(
                                PaymentId: payment.Id,
                                AttemptOutcome: PaymentAttemptStatus.Pending,
                                ExternalAttemptId: txId),
                            ct);
                    }
                    else if (success && !isVoided && !isRefunded)
                    {
                        await confirmationProcessor.ConfirmPaymentAsync(
                            new PaymentConfirmationRequest(
                                PaymentId: payment.Id,
                                ExternalPaymentId: txId,
                                ExternalOrderId: orderId,
                                VerifiedAmount: amount,
                                VerifiedCurrency: currency,
                                PaidAtUtc: DateTime.UtcNow,
                                ExternalAttemptId: txId,
                                Source: "PaymobWebhook",
                                VerifiedMerchantOrderId: merchantOrderId,
                                VerifiedEnvironment: webhookEnvironment,
                                VerifiedIntegrationId: integrationId,
                                VerifiedOutcome: PaymentAttemptStatus.Succeeded),
                            ct);
                    }
                    else
                    {
                        await confirmationProcessor.RecordNonSuccessOutcomeAsync(
                            new PaymentOutcomeRequest(
                                PaymentId: payment.Id,
                                AttemptOutcome: PaymentAttemptStatus.Failed,
                                ExternalAttemptId: txId,
                                FailureCode: isVoided ? "VOIDED" : isRefunded ? "REFUNDED" : "DECLINED",
                                FailureMessageSafe: "Paymob reported transaction as unsuccessful."),
                            ct);
                    }

                    webhookLog.MarkProcessed(payment.Id, txId, orderId);
                    await context.SaveChangesAsync(ct);

                    return new PaymobWebhookProcessResult(false, "Processed", payment.Id, "Webhook processed.");
                }
                catch (Exception ex) when (ex is AppException or InvalidOperationException)
                {
                    webhookLog.MarkFailed(ex.Message, payment.Id);
                    await context.SaveChangesAsync(ct);
                    throw;
                }
            }
            catch (DbUpdateConcurrencyException ex) when (webhookLog is not null
                && ex.Entries.Count > 0
                && ex.Entries.All(entry => entry.Entity is WebhookEventLog log && log.Id == webhookLog.Id))
            {
                return await ResolveConcurrentEventAsync(
                    environment, externalEventId, rawPayloadHash, canonicalPayloadHash, payment?.Id, ct);
            }
        }
    }

    private static readonly int[] ConcurrentPollDelaysMs = [25, 50, 100, 150];

    private async Task<PaymobWebhookProcessResult> ResolveConcurrentEventAsync(
        BillingEnvironment environment,
        string externalEventId,
        string rawPayloadHash,
        string canonicalPayloadHash,
        Guid? paymentId,
        CancellationToken ct)
    {
        // Bounded, cancellation-aware retry observation (max 5 reads / ~325ms total).
        // DuplicateIgnored is returned ONLY when persisted status is Processed with a matching hash.
        // Failed status returns retryable Conflict immediately without occupying request threads.
        for (var attempt = 0; attempt <= ConcurrentPollDelaysMs.Length; attempt++)
        {
            var persisted = await context.WebhookEventLogs.AsNoTracking()
                .FirstOrDefaultAsync(w => w.ProviderKey == "paymob"
                    && w.Environment == environment && w.ExternalEventId == externalEventId, ct);
            if (persisted is null)
                throw AppException.Conflict("Webhook event is not yet available; retry delivery.");
            if (!MatchesStoredPayloadHash(persisted.PayloadHash, rawPayloadHash, canonicalPayloadHash))
            {
                await RecordPayloadConflictAsync(persisted, environment, externalEventId, canonicalPayloadHash, ct);
                throw AppException.Conflict("Webhook event identity is already associated with a different payload.");
            }
            if (persisted.Status == WebhookProcessingStatus.Processed)
                return new PaymobWebhookProcessResult(true, "DuplicateIgnored",
                    persisted.RelatedPaymentId ?? paymentId, "Duplicate webhook ignored idempotently.");
            if (persisted.Status == WebhookProcessingStatus.Failed)
                throw AppException.Conflict("Webhook event previously failed; retry delivery.");

            if (attempt == ConcurrentPollDelaysMs.Length)
                throw AppException.Conflict("Webhook event is still unresolved; retry delivery.");

            await Task.Delay(ConcurrentPollDelaysMs[attempt], ct);
        }

        throw AppException.Conflict("Webhook event is still unresolved; retry delivery.");
    }

    private async Task RecordPayloadConflictAsync(
        WebhookEventLog originalEvent,
        BillingEnvironment environment,
        string externalEventId,
        string incomingPayloadHash,
        CancellationToken ct)
    {
        logger.LogWarning(
            "Rejected conflicting Paymob webhook payload for event {ExternalEventId} in {Environment}. OriginalHash={OriginalHash}, IncomingHash={IncomingHash}",
            externalEventId,
            environment,
            originalEvent.PayloadHash,
            incomingPayloadHash);

        // P11-04: Serialize conflict-audit deduplication on the immutable original WebhookEventLog row
        // so simultaneous identical conflicting deliveries cannot insert duplicate AuditLogs entries
        // and no broad unique constraint is required on the general AuditLogs table.
        var entityId = originalEvent.Id.ToString();
        var conflictKey = $"{entityId}:{incomingPayloadHash}";
        try
        {
            await using var tx = await context.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
            await context.WebhookEventLogs
                .Where(w => w.Id == originalEvent.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(w => w.ReceivedAtUtc, w => w.ReceivedAtUtc), ct);

            var alreadyAudited = await context.AuditLogs
                .AsNoTracking()
                .AnyAsync(a => a.Action == "billing.webhook_payload_conflict"
                    && a.EntityType == "WebhookEventLog"
                    && a.EntityId == conflictKey, ct);

            if (!alreadyAudited)
            {
                await auditLogService.WriteAsync(
                    new AuditLogEntry(
                        Action: "billing.webhook_payload_conflict",
                        EntityType: "WebhookEventLog",
                        EntityId: conflictKey,
                        NewValues: new Dictionary<string, object?>
                        {
                            ["ProviderKey"] = "paymob",
                            ["Environment"] = environment.ToString(),
                            ["ExternalEventId"] = externalEventId,
                            ["OriginalEventId"] = entityId,
                            ["OriginalPayloadHash"] = originalEvent.PayloadHash,
                            ["IncomingPayloadHash"] = incomingPayloadHash,
                            ["RejectionReason"] = "PayloadHashMismatch",
                            ["ObservedAtUtc"] = DateTime.UtcNow
                        },
                        EventKey: "billing.webhook_payload_conflict",
                        ActionKey: HistoryActionKeys.Update,
                        ModuleKey: HistoryModuleKeys.Billing,
                        ResourceNameSnapshot: externalEventId,
                        Scope: HistoryScope.Platform),
                    saveChanges: false,
                    ct: ct);

                await context.SaveChangesAsync(ct);
            }

            await tx.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Keep audit failure observable in logs without masking the HTTP 409 conflict rejection
            // or allowing a conflicting payload to appear processed.
            logger.LogError(
                ex,
                "Failed to persist webhook payload conflict audit entry for {ExternalEventId} ({ConflictKey}).",
                externalEventId,
                conflictKey);
        }
    }

    private static bool MatchesStoredPayloadHash(string storedHash, string rawHash, string canonicalHash) =>
        string.Equals(storedHash, canonicalHash, StringComparison.Ordinal)
        || string.Equals(storedHash, rawHash, StringComparison.Ordinal);

    private static bool TryValidateNoDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var prop in element.EnumerateObject())
            {
                if (!seen.Add(prop.Name))
                    return false;
                if (!TryValidateNoDuplicateProperties(prop.Value))
                    return false;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (!TryValidateNoDuplicateProperties(item))
                    return false;
            }
        }

        return true;
    }

    private static string ComputeCanonicalJsonSha256Hex(JsonElement root)
    {
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = false }))
        {
            WriteCanonicalJson(writer, root);
        }

        return Convert.ToHexStringLower(SHA256.HashData(ms.ToArray()));
    }

    private static void WriteCanonicalJson(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var prop in element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(prop.Name);
                    WriteCanonicalJson(writer, prop.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteCanonicalJson(writer, item);
                }
                writer.WriteEndArray();
                break;
            case JsonValueKind.Number:
                writer.WriteRawValue(element.GetRawText(), skipInputValidation: true);
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString());
                break;
            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;
            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;
            case JsonValueKind.Null:
                writer.WriteNullValue();
                break;
            default:
                writer.WriteRawValue(element.GetRawText(), skipInputValidation: true);
                break;
        }
    }

    private static string? ReadScalarString(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var el))
            return null;
        return el.ValueKind switch
        {
            JsonValueKind.String => el.GetString(),
            JsonValueKind.Number => el.GetRawText(),
            _ => null
        };
    }

    private static string ComputeSha256Hex(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(bytes);
    }
}
