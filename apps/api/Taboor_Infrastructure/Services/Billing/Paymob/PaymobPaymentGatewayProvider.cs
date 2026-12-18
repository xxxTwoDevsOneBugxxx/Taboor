using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Infrastructure.Services.Billing.Paymob;

public sealed class PaymobPaymentGatewayProvider(
    IHttpClientFactory httpClientFactory,
    IApplicationDbContext context,
    IBillingCredentialProtector credentialProtector,
    IPaymobConfigurationResolver? configResolver = null)
    : IPaymentGatewayProvider, IPaymentGatewayConnectionTester
{
    private readonly IPaymobConfigurationResolver _configResolver =
        configResolver ?? new PaymobConfigurationResolver(context, credentialProtector);
    public const string HttpClientName = "PaymobAccept";
    private const string DefaultCardIframeId = "1096362";

    public string ProviderKey => "paymob";

    // Recurring, tokenization, saved-card MIT, and refunds remain disabled until Paymob confirms capability.
    public PaymentGatewayCapabilities Capabilities => new(
        SupportsCheckout: true,
        SupportsPaymentLinks: true,
        SupportsWebhooks: true,
        SupportsTokenization: false,
        SupportsSavedCardCharge: false,
        SupportsRefunds: false,
        SupportsReconciliation: true);

    public async Task<GatewayCheckoutResult> CreateCheckoutAsync(
        GatewayCheckoutRequest request,
        CancellationToken ct = default)
    {
        var resolved = await ResolveGatewayAndSecretsAsync(request.Environment, ct);
        if (resolved is null)
        {
            return new GatewayCheckoutResult(
                false, null, null, null,
                "GATEWAY_NOT_CONFIGURED",
                $"Paymob is not configured or missing API key for '{request.Environment}' mode.");
        }

        var (resolvedConfig, apiKey) = resolved.Value;
        if (!int.TryParse(resolvedConfig.IntegrationId, out var integrationId) || integrationId <= 0)
        {
            return new GatewayCheckoutResult(
                false, null, null, null,
                "INTEGRATION_ID_MISSING",
                "Paymob Integration ID is not configured.");
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        string? externalOrderId = null;
        try
        {
            // 1. Authenticate
            var authToken = await ObtainAuthTokenAsync(client, apiKey, ct);
            if (string.IsNullOrWhiteSpace(authToken))
            {
                return new GatewayCheckoutResult(
                    false, null, null, null,
                    "AUTH_FAILED",
                    "Failed to authenticate with Paymob.");
            }

            var amountCents = (long)decimal.Round(request.Amount * 100m, 0, MidpointRounding.AwayFromZero);

            // 2. Register Order
            var orderResp = await client.PostAsJsonAsync(
                "ecommerce/orders",
                new
                {
                    auth_token = authToken,
                    delivery_needed = "false",
                    amount_cents = amountCents.ToString(),
                    currency = request.Currency,
                    merchant_order_id = request.PaymentId.ToString("N"),
                    items = Array.Empty<object>()
                },
                ct);

            if (!orderResp.IsSuccessStatusCode)
            {
                var orderStatus = (int)orderResp.StatusCode;
                return new GatewayCheckoutResult(
                    false, null, null, null,
                    "ORDER_FAILED",
                    $"Paymob order registration failed with HTTP {orderStatus}.",
                    IsOutcomeUnknown: orderStatus >= 500 || orderStatus is 408 or 429);
            }

            using var orderDoc = JsonDocument.Parse(await orderResp.Content.ReadAsStringAsync(ct));
            if (!orderDoc.RootElement.TryGetProperty("id", out var orderIdEl))
            {
                return new GatewayCheckoutResult(false, null, null, null, "ORDER_INVALID", "Paymob order ID missing.", IsOutcomeUnknown: true);
            }
            externalOrderId = orderIdEl.GetRawText();

            // 3. Payment Key
            var nameParts = (request.CustomerName ?? "Taboor Tenant").Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            var firstName = nameParts.Length > 0 ? nameParts[0] : "Taboor";
            var lastName = nameParts.Length > 1 ? nameParts[1] : "Customer";

            var keyResp = await client.PostAsJsonAsync(
                "acceptance/payment_keys",
                new
                {
                    auth_token = authToken,
                    amount_cents = amountCents.ToString(),
                    expiration = 3600,
                    order_id = externalOrderId,
                    billing_data = new
                    {
                        apartment = "NA",
                        email = string.IsNullOrWhiteSpace(request.CustomerEmail) ? "billing@taboor.local" : request.CustomerEmail,
                        floor = "NA",
                        first_name = firstName,
                        street = "NA",
                        building = "NA",
                        phone_number = "+201000000000",
                        shipping_method = "NA",
                        postal_code = "NA",
                        city = "Cairo",
                        country = "EG",
                        last_name = lastName,
                        state = "Cairo"
                    },
                    currency = request.Currency,
                    integration_id = integrationId
                },
                ct);

            if (!keyResp.IsSuccessStatusCode)
            {
                var keyStatus = (int)keyResp.StatusCode;
                return new GatewayCheckoutResult(
                    false, externalOrderId, null, null,
                    "PAYMENT_KEY_FAILED",
                    $"Paymob payment key generation failed with HTTP {keyStatus}.",
                    IsOutcomeUnknown: keyStatus >= 500 || keyStatus is 408 or 429);
            }

            using var keyDoc = JsonDocument.Parse(await keyResp.Content.ReadAsStringAsync(ct));
            var paymentToken = keyDoc.RootElement.TryGetProperty("token", out var tokenEl)
                ? tokenEl.GetString()
                : null;

            if (string.IsNullOrWhiteSpace(paymentToken))
            {
                return new GatewayCheckoutResult(false, externalOrderId, null, null, "PAYMENT_KEY_MISSING", "Paymob payment token missing.", IsOutcomeUnknown: true);
            }

            var iframeId = string.IsNullOrWhiteSpace(resolvedConfig.IframeId) ? DefaultCardIframeId : resolvedConfig.IframeId.Trim();
            var redirectUrl = $"https://accept.paymob.com/api/acceptance/iframes/{iframeId}?payment_token={Uri.EscapeDataString(paymentToken)}";

            return new GatewayCheckoutResult(
                Succeeded: true,
                ExternalOrderId: externalOrderId,
                ExternalSessionId: paymentToken,
                RedirectUrl: redirectUrl);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new GatewayCheckoutResult(
                false, externalOrderId, null, null,
                "PAYMOB_COMMUNICATION_ERROR",
                "Unable to communicate with Paymob checkout service.",
                IsOutcomeUnknown: true);
        }
    }

    public async Task<GatewayTransactionVerification> VerifyTransactionAsync(
        string externalTransactionId,
        BillingEnvironment environment,
        CancellationToken ct = default)
    {
        var resolved = await ResolveGatewayAndSecretsAsync(environment, ct);
        if (resolved is null)
        {
            return new GatewayTransactionVerification(
                PaymentAttemptStatus.Unknown, null, null, externalTransactionId, null,
                "GATEWAY_NOT_CONFIGURED", "Paymob credentials are not configured.");
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            var authToken = await ObtainAuthTokenAsync(client, resolved.Value.ApiKey, ct);
            if (string.IsNullOrWhiteSpace(authToken))
            {
                return new GatewayTransactionVerification(
                    PaymentAttemptStatus.Unknown, null, null, externalTransactionId, null,
                    "AUTH_FAILED", "Failed to authenticate with Paymob.");
            }

            using var req = new HttpRequestMessage(HttpMethod.Get, $"acceptance/transactions/{Uri.EscapeDataString(externalTransactionId)}");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authToken);

            var resp = await client.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new GatewayTransactionVerification(
                    PaymentAttemptStatus.Unknown, null, null, externalTransactionId, null,
                    "INQUIRY_HTTP_ERROR", $"Paymob inquiry returned HTTP {(int)resp.StatusCode}.");
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;

            var success = root.TryGetProperty("success", out var sEl) && sEl.ValueKind == JsonValueKind.True;
            var pending = root.TryGetProperty("pending", out var pEl) && pEl.ValueKind == JsonValueKind.True;
            var isVoided = root.TryGetProperty("is_voided", out var vEl) && vEl.ValueKind == JsonValueKind.True;
            var isRefunded = root.TryGetProperty("is_refunded", out var rEl) && rEl.ValueKind == JsonValueKind.True;

            decimal? amount = root.TryGetProperty("amount_cents", out var amtEl) && amtEl.TryGetInt64(out var cents)
                ? BillingMoney.Round(cents / 100m)
                : null;
            var currency = ReadInquiryScalar(root, "currency");
            var txId = ReadInquiryScalar(root, "id");
            string? orderId = root.TryGetProperty("order", out var ordEl) && ordEl.ValueKind == JsonValueKind.Object && ordEl.TryGetProperty("id", out var ordIdEl)
                ? ReadInquiryScalar(ordEl, "id")
                : null;
            string? merchantOrderId = root.TryGetProperty("order", out var ordEl2) && ordEl2.ValueKind == JsonValueKind.Object && ordEl2.TryGetProperty("merchant_order_id", out var moEl)
                ? ReadInquiryScalar(ordEl2, "merchant_order_id")
                : null;
            BillingEnvironment? verifiedEnv = root.TryGetProperty("is_live", out var liveEl) && liveEl.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? (liveEl.ValueKind == JsonValueKind.True ? BillingEnvironment.Live : BillingEnvironment.Test)
                : null;
            string? integrationId = ReadInquiryScalar(root, "integration_id");

            // A successful HTTP status is not financial evidence. Missing status or identity fields
            // leave the external outcome uncertain, including when Paymob reports success=true.
            var hasStatus = root.TryGetProperty("success", out sEl) && sEl.ValueKind is JsonValueKind.True or JsonValueKind.False
                && root.TryGetProperty("pending", out pEl) && pEl.ValueKind is JsonValueKind.True or JsonValueKind.False
                && root.TryGetProperty("is_voided", out vEl) && vEl.ValueKind is JsonValueKind.True or JsonValueKind.False
                && root.TryGetProperty("is_refunded", out rEl) && rEl.ValueKind is JsonValueKind.True or JsonValueKind.False;
            if (!hasStatus || !IsPositiveInquiryId(txId) || !IsPositiveInquiryId(orderId)
                || string.IsNullOrWhiteSpace(merchantOrderId) || !IsPositiveInquiryId(integrationId)
                || !verifiedEnv.HasValue || !amount.HasValue || amount <= 0m || string.IsNullOrWhiteSpace(currency))
            {
                return new GatewayTransactionVerification(
                    PaymentAttemptStatus.Unknown, amount, currency, txId, orderId,
                    "INCOMPLETE_INQUIRY_EVIDENCE", "Paymob inquiry did not provide complete transaction evidence.",
                    merchantOrderId, verifiedEnv, integrationId);
            }

            var outcome = isVoided || isRefunded
                ? PaymentAttemptStatus.Unknown
                : pending
                    ? PaymentAttemptStatus.Pending
                    : success
                    ? PaymentAttemptStatus.Succeeded
                    : PaymentAttemptStatus.Failed;

            return new GatewayTransactionVerification(
                outcome,
                amount,
                currency,
                txId,
                orderId,
                outcome == PaymentAttemptStatus.Failed ? "TRANSACTION_NOT_SUCCESSFUL" : null,
                outcome == PaymentAttemptStatus.Failed ? "Paymob reported transaction as unsuccessful, voided, or refunded." : null,
                VerifiedMerchantOrderId: merchantOrderId,
                VerifiedEnvironment: verifiedEnv,
                VerifiedIntegrationId: integrationId);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new GatewayTransactionVerification(
                PaymentAttemptStatus.Unknown, null, null, externalTransactionId, null,
                "PAYMOB_COMMUNICATION_ERROR", "Unable to verify transaction with Paymob.");
        }
    }

    private static string? ReadInquiryScalar(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var element)) return null;
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetRawText(),
            _ => null
        };
    }

    private static bool IsPositiveInquiryId(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
        && id > 0;

    public async Task<(bool Succeeded, string MessageSafe)> TestConnectionAsync(
        BillingEnvironment environment,
        CancellationToken ct = default)
    {
        var resolved = await ResolveGatewayAndSecretsAsync(environment, ct);
        if (resolved is null)
            return (false, $"Paymob API key is not configured for '{environment}' mode.");

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            var token = await ObtainAuthTokenAsync(client, resolved.Value.ApiKey, ct);
            return string.IsNullOrWhiteSpace(token)
                ? (false, "Paymob authentication failed. Verify your API key.")
                : (true, $"Paymob '{environment}' authentication succeeded.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return (false, "Unable to reach Paymob Accept API.");
        }
    }

    private async Task<(ResolvedPaymobConfiguration Config, string ApiKey)?> ResolveGatewayAndSecretsAsync(
        BillingEnvironment environment,
        CancellationToken ct)
    {
        var resolved = await _configResolver.ResolveAsync(environment, ct);
        if (resolved is null || string.IsNullOrWhiteSpace(resolved.ApiKey))
            return null;

        return (resolved, resolved.ApiKey);
    }

    private static async Task<string?> ObtainAuthTokenAsync(HttpClient client, string apiKey, CancellationToken ct)
    {
        var resp = await client.PostAsJsonAsync("auth/tokens", new { api_key = apiKey }, ct);
        if (!resp.IsSuccessStatusCode)
            return null;

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.TryGetProperty("token", out var tokenEl)
            ? tokenEl.GetString()
            : null;
    }
}
