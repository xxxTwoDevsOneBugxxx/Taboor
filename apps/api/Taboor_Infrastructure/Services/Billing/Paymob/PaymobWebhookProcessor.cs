using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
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
    IPaymentConfirmationProcessor confirmationProcessor) : IPaymobWebhookProcessor
{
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
                payment = await context.BillingPayments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.ExternalOrderId == orderId && p.GatewayKey == "paymob", ct);
            }

            var environment = payment?.Environment ?? (isLive ? BillingEnvironment.Live : BillingEnvironment.Test);

            var gateway = await context.PaymentGateways
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.Key == "paymob" && g.Environment == environment, ct);

            if (gateway is null)
                throw AppException.Unauthorized("Webhook verification failed.");

            var cred = await context.PaymentGatewayCredentials
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    c => c.PaymentGatewayId == gateway.Id && c.Environment == environment,
                    ct);

            var hmacSecret = cred is not null && !string.IsNullOrWhiteSpace(cred.EncryptedHmacSecret)
                ? credentialProtector.Unprotect(cred.EncryptedHmacSecret)
                : null;

            if (string.IsNullOrWhiteSpace(hmacSecret) ||
                !PaymobHmacVerifier.VerifyTransactionCallback(obj, hmacQueryOrHeader, hmacSecret))
            {
                throw AppException.Unauthorized("Invalid webhook signature.");
            }

            var externalEventId = string.IsNullOrWhiteSpace(txId)
                ? $"hash:{ComputeSha256Hex(rawPayload)[..24]}"
                : $"tx:{txId}:{eventType}:{(success ? 1 : 0)}:{(pending ? 1 : 0)}";

            var existingEvent = await context.WebhookEventLogs
                .FirstOrDefaultAsync(
                    w => w.ProviderKey == "paymob"
                        && w.Environment == environment
                        && w.ExternalEventId == externalEventId,
                    ct);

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

            var webhookLog = existingEvent ?? WebhookEventLog.CreateReceived(
                providerKey: "paymob",
                environment: environment,
                externalEventId: externalEventId,
                eventType: eventType,
                payloadHash: ComputeSha256Hex(rawPayload),
                sanitizedPayloadSummary: summary,
                externalTransactionId: txId,
                externalOrderId: orderId);

            if (existingEvent is null)
            {
                context.WebhookEventLogs.Add(webhookLog);
                await context.SaveChangesAsync(ct);
            }

            if (payment is null)
            {
                webhookLog.MarkIgnored("No matching internal payment found for webhook.");
                await context.SaveChangesAsync(ct);
                return new PaymobWebhookProcessResult(false, "IgnoredNoPayment", null, "No matching payment found.");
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

            if (!string.IsNullOrWhiteSpace(gateway.IntegrationId)
                && !string.Equals(integrationId, gateway.IntegrationId, StringComparison.Ordinal))
            {
                webhookLog.MarkFailed("IntegrationId mismatch between webhook and gateway.", payment.Id);
                await context.SaveChangesAsync(ct);
                throw AppException.Conflict("Webhook integration ID mismatch.");
            }

            if (!string.IsNullOrWhiteSpace(payment.ExternalOrderId)
                && !string.Equals(payment.ExternalOrderId, orderId, StringComparison.Ordinal))
            {
                webhookLog.MarkFailed("OrderId mismatch between webhook and payment.", payment.Id);
                await context.SaveChangesAsync(ct);
                throw AppException.Conflict("Webhook order ID mismatch.");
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
                            Source: "PaymobWebhook"),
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
