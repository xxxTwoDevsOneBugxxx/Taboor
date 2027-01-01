# 1. Step Title
Step 06 — Paymob Integration

# 2. Objective
Implement the concrete `PaymobPaymentGatewayProvider` adapter (starting with confirmed Test Mode one-time/link checkout, HMAC webhook verification, and transaction inquiry), gateway configuration management, and strict Test/Live isolation.

# 3. Implementation Status
`NOT STARTED`

# 4. Approved Business Requirements
- Paymob is the initial provider candidate; do not couple core billing domain to Paymob.
- Known Test Mode metadata: Merchant ID `1255704`, Test Card Integration ID `6052506`, Currency `EGP`, Card iFrame `1096362`, Installment iFrame `1096361`, VPC integration, automatic callbacks currently disabled.
- Proposed Taboor endpoints: Webhook `/api/webhooks/paymob`, Redirect `/billing/payment-result` (redirect never authorizes activation or records collection).
- Verify Paymob HMAC signature, amount, currency, merchant/integration context, internal order ref; handle duplicate, delayed, and out-of-order webhooks idempotently; support reconciliation of missing callbacks.
- Strictly isolate Test Mode vs. Live Mode; never store/log secrets; rotate previously shared secrets before production.
- **Do not implement unconfirmed recurring payment behavior based on assumptions.**

# 5. Verified Existing Repository State
- Zero webhook infrastructure exists in `apps/api`.
- `PlatformSettings` / `DataProtection` patterns demonstrate secure config and masking.

# 6. Proposed Implementation Architecture
- `PaymobPaymentGatewayProvider : IPaymentGatewayProvider` in `Taboor_Infrastructure/Services/Billing/Paymob/`.
- `PaymentGatewayConfig` entity storing non-secret gateway settings (Enabled, Mode: Test/Live, Default flag, Supported methods, Integration IDs, masked credential indicators) with secrets sourced from environment/User Secrets/encrypted storage.
- `PaymobWebhookController` (`[AllowAnonymous]`, `POST /api/webhooks/paymob`) verifying HMAC before dispatching `ProcessPaymobWebhookCommand`.
- `GET /api/platform/billing/gateways` + connection test endpoint.

# 7. Required Database Changes
- `PaymentGatewayConfigs` table (provider key, mode, enabled, default, capability flags, encrypted/referenced config metadata).
- `WebhookEventLogs` entries for Paymob callbacks (`ProviderTransactionId`, payload hash, status, processed timestamp).

# 8. Required Backend Changes
- Paymob HTTP client (`IHttpClientFactory` with bounded timeouts), HMAC-SHA512 verifier, transaction query/verification, refund API adapter (if enabled), and gateway management commands/queries.

# 9. Required API Contracts
- `POST /api/webhooks/paymob` (`[AllowAnonymous]`, HMAC-verified).
- `GET /api/platform/billing/gateways`, `PUT /api/platform/billing/gateways/{key}`, `POST /api/platform/billing/gateways/{key}/test`.
- `GET /api/platform/billing/payments/result` (safe read-only status lookup for `/billing/payment-result` redirect).

# 10. Required Frontend Changes
- Redirect result route `/billing/payment-result` (or Platform Admin preview) and Gateway settings UI in Step 13.

# 11. Permissions
- `Platform.Billing.ManageGateways` for enabling/disabling, switching Test/Live, updating config, testing connection.

# 12. Validation Rules
- Reject webhooks with invalid HMAC (`401`), mismatched currency/amount (`409`/flagged discrepancy), or mismatched Test/Live environment.

# 13. State Transitions
- `WebhookEventLog`: `Received -> Verified -> Processed | IgnoredDuplicate | FailedValidation | DiscrepancyFlagged`.

# 14. Transaction Boundaries
- External Paymob auth/order/key HTTP calls happen outside DB transactions; webhook DB processing runs atomically.

# 15. Concurrency Requirements
- Unique index / `sp_getapplock` on `(Provider, ExternalTransactionId)` so simultaneous webhook + redirect/poll cannot double-confirm.

# 16. Idempotency Requirements
- Duplicate Paymob webhooks for the same `transaction_id` + `state` return `200 OK` without re-applying financial effects.

# 17. Security Requirements
- Zero secrets in Git, Markdown, logs, or frontend; constant-time HMAC comparison; mask all keys; rotate previously shared secrets before live launch.

# 18. Localization Requirements
- Localized EN/AR payment result messages and gateway health/status labels.

# 19. Error Handling
- Never leak HMAC computation details or gateway secrets in `401`/`400` responses or logs.

# 20. Edge Cases
- Out-of-order webhooks (e.g., refund/void webhook arriving or duplicate `obj.id`).
- Calendar billing discrepancy: Paymob recurring frequencies (30/360 days) vs. Taboor `AddMonths(1)`/`AddYears(1)` must remain `PENDING PROVIDER CONFIRMATION`.

# 21. Dependencies
- Steps 01–04; Paymob provider confirmations for recurring/MOTO/tokenization.

# 22. Acceptance Criteria
- Test-mode one-time/payment-link flow and HMAC-verified webhook processing verified against isolated sandbox/mocked Paymob responses; Test/Live isolation enforced; zero secrets exposed.

# 23. Automated Test Plan
- Unit tests for Paymob HMAC signature verification, amount/currency/environment mismatch rejection, duplicate/out-of-order webhook handling, and secret masking.

# 24. Regression Test Plan
- Full `dotnet test Taboor.slnx`.

# 25. Expected Affected Files
- `Taboor_Infrastructure/Services/Billing/Paymob/`
- `Taboor_Application/Features/Billing/Gateways/` & `Webhooks/`
- `Taboor_API/Controllers/PaymobWebhookController.cs`

# 26. Explicitly Excluded Functionality
- Kashier implementation, unconfirmed Paymob recurring/MOTO auto-charging, Tenant self-service checkout UI.

# 27. Unresolved Decisions
- `PD-09`: Final public domain and live callback URLs.

# 28. External Blockers (`PENDING PROVIDER CONFIRMATION`)
- Paymob recurring API, MOTO Integration ID, production merchant onboarding, credential rotation, calendar billing compatibility, and webhook/retry behavior.

# 29. Implementation Checklist
- [ ] Implement `PaymobPaymentGatewayProvider` (Test Mode checkout/link + transaction verify)
- [ ] Implement HMAC-verified `/api/webhooks/paymob`
- [ ] Implement `PaymentGatewayConfig` management with secret masking
- [ ] Write HMAC, idempotency, and Test/Live isolation tests

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Next Step:** Step 07 — Payment Methods.
