# Phase 11 Remediation — Batch 02: Payment Provider Reliability, Payment Links & Webhooks

**Findings Addressed:** `C2`, `H3`, `H2`  
**Status:** `IMPLEMENTED & VERIFIED`

## Summary of Changes
1. **Payment Link Internal Payment Persistence (`C2`):**
   - Updated `OnlinePaymentLink.Create(...)` to accept `relatedPaymentId`.
   - Updated `CreateOnlinePaymentLinkCommandHandler` to persist an internal `BillingPayment` (`BillingWorkflowType.OnlinePaymentLink`) and `PaymentAttemptStatus.Initiated` attempt *before* calling `provider.CreateCheckoutAsync(...)`, passing `payment.Id` (not `Guid.NewGuid()`) so Paymob `merchant_order_id` binds directly to the persisted payment.
   - Blocked duplicate payment link creation when an unresolved `PaymentStatus.Unknown` payment already exists for the invoice.
2. **Unknown Gateway Outcome & Duplicate Charge Guard (`H3`):**
   - Added `IsOutcomeUnknown` to `GatewayCheckoutResult`.
   - Updated `PaymobPaymentGatewayProvider` to mark 5xx HTTP responses, missing order/token fields, and `HttpRequestException`/`TaskCanceledException`/`JsonException` as `IsOutcomeUnknown: true`.
   - Updated `InitiateBillingPaymentCommandHandler` and `CreateOnlinePaymentLinkCommandHandler` to record `PaymentAttemptStatus.Unknown` + `PaymentStatus.Unknown` on ambiguous outcomes and reject new payment initiations for invoices with an unresolved `Unknown` payment (`409 Conflict`).
3. **Paymob Webhook Strict Binding (`H2`):**
   - Updated `PaymobWebhookProcessor` to require `obj.id`, `obj.order.id`, and `obj.is_live` (`400 Validation` if missing), and strictly verify `is_live`, `gateway.IntegrationId` (when configured), `payment.ExternalOrderId` (when set), `amount_cents`, and `currency` against the bound `BillingPayment` (`409 Conflict` + `WebhookEventLog.MarkFailed` on mismatch).

## Verification
- `dotnet test Taboor.slnx --filter "FullyQualifiedName~BillingPaymobIntegrationTests"` -> **Passed: 3, Failed: 0, Skipped: 0**.
