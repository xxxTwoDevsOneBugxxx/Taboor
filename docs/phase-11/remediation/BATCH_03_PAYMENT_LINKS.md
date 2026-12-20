# Taboor — Phase 11 / Batch 03: Payment Links & Duplicate Collection Prevention

- **Branch:** `feature/billing-system`
- **Target Findings:** `C2` (Critical), `H2` (High), `H3` (High)
- **Migration:** `20261228113629_AddPaymentLinkIdempotencyAndBindingBatch03Phase11`
- **Status:** `SELF-AUDIT COMPLETE / READY FOR ACCEPTANCE`

## Summary of Fixes

### 1. `C2` — Online Payment Links & Duplicate Collection Prevention
- **`CreateOnlinePaymentLinkCommandHandler`**:
  - Refactored into 3-phase execution:
    1. **Reservation TX** with canonical locks (`Tenant -> TenantSubscription -> BillingInvoice`): enforces active environment, payable balance, resolves explicit or default enabled payment-link gateway (no orphan gateway-less links), validates `IdempotencyKey` + canonical `v2:` request fingerprint, auto-expires stale `Active` links, blocks duplicates when any `Active` link or `Pending`/`Unknown` payment exists, and durably persists `BillingPayment` + `Initiated` attempt before calling the external gateway.
    2. **External Gateway Call** executed outside DB locks.
    3. **Outcome TX** under canonical locks: always persists `ExternalOrderId` when returned (even on partial/unknown outcomes), persists `OnlinePaymentLink` linked to `RelatedPaymentId` on success, records `Unknown` or `Failed` attempt and appropriate audit log (`billing.payment_outcome_unknown` vs `billing.payment_failed`) on failure.
- **`OnlinePaymentLink` & `BillingPayment`**:
  - Added `IdempotencyKey` and `RequestFingerprint` to `OnlinePaymentLink` with unique filtered index `UX_OnlinePaymentLinks_Tenant_Env_IdempotencyKey`, `IX_OnlinePaymentLinks_Invoice_Status`, and filtered `IX_OnlinePaymentLinks_RelatedPaymentId`.
  - Added `RequestFingerprint` to `BillingPayment`.
  - Made `OnlinePaymentLink.MarkUsed(paymentId)` idempotent for the same `paymentId` and rejected empty `paymentId`.
- **`PaymentConfirmationProcessor`**:
  - Marks the payment's active `OnlinePaymentLink` as `Used` on confirmation.
  - Expires any other `Active` links for the invoice once `invoice.Status == InvoiceStatus.Paid`.
  - Rejects conflicting `ExternalOrderId` / `ExternalPaymentId` overrides and rejects claiming an `ExternalOrderId` already owned by another payment in the same gateway/environment.

### 2. `H3` — Unknown Checkout Outcome & Duplicate Initiation Prevention
- **`InitiateBillingPaymentCommandHandler`**:
  - Refactored to the exact same 3-phase canonical-lock pattern (`Tenant -> TenantSubscription -> BillingInvoice`).
  - Validates canonical `v2:` request fingerprint on `IdempotencyKey` replay (`Conflict` on mismatch).
  - Blocks duplicate initiation when any `Active` link or `Pending`/`Unknown` payment exists for the invoice.
  - Preserves `ExternalOrderId` on partial/unknown outcomes and logs `billing.payment_outcome_unknown`.
- **`PaymobPaymentGatewayProvider`**:
  - Declared `externalOrderId` outside `try` so exceptions after order creation still return `ExternalOrderId` with `IsOutcomeUnknown = true`.
  - Treated HTTP `408`, `429`, and `>= 500` as `IsOutcomeUnknown = true`.
  - Added `VerifiedMerchantOrderId`, `VerifiedEnvironment`, and `VerifiedIntegrationId` to `GatewayTransactionVerification`.

### 3. `H2` — Signed Webhook & Verification Identity Binding
- **`PaymobWebhookProcessor`**:
  - Scoped `orderId` fallback lookup by `Environment` when `is_live` is present.
  - Handled concurrent duplicate `WebhookEventLog` inserts (`DbUpdateException`) idempotently as `DuplicateIgnored` without HTTP 500.
  - Made `gateway.IntegrationId` verification mandatory (fail closed when missing or mismatched).
  - Enforced `merchant_order_id` == `payment.Id` whenever present.
  - **Self-Audit Fix:** When `payment.ExternalOrderId` is null and `merchant_order_id` is supplied, verified no other payment in the same gateway/environment already owns `order.id` (prevents cross-payment order-ID hijacking).
- **`VerifyBillingPaymentCommandHandler`**:
  - Rejects confirmation (marks `Unknown`, throws `Conflict`) if `VerifiedEnvironment`, `VerifiedIntegrationId`, `VerifiedMerchantOrderId`, or `ExternalOrderId` mismatches the persisted payment/gateway configuration.

## Verification
- `dotnet build Taboor.slnx --no-restore`: **0 Warning(s), 0 Error(s)**
- `dotnet ef migrations has-pending-model-changes`: **No changes since last migration**
- `BillingPaymob` (unit + SQL Server LocalDB integration): **7/7 passed**
