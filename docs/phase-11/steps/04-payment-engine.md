# 1. Step Title
Step 04 — Payment Engine

# 2. Objective
Implement a provider-independent payment processing engine supporting payment initiation, attempts, outcomes (`Pending`, `Succeeded`, `Failed`, `Unknown`), invoice allocations, partial collections, idempotency, and gateway capability abstraction.

# 3. Implementation Status
`NOT STARTED`

# 4. Approved Business Requirements
- Provider-independent architecture (Paymob is initial candidate, not permanent dependency).
- Track Payment, Payment Attempts, Pending/Succeeded/Failed/Unknown outcomes, Payment Allocations to Invoices, partial collections, internal & external references, payment method metadata, financial timestamps, gateway response metadata, and audit history.
- Explicit provider capability flags (`IPaymentProviderCapabilities`); never assume all providers support every operation.
- Prevent duplicate financial effects from repeated API requests, duplicate webhooks, network/worker retries, reconciliation, or concurrent admins.
- Never blindly retry an `Unknown` payment outcome; verify/reconcile before charging again.
- Validate tenant identity, invoice identity, expected amount, currency, provider reference, payment state, environment (Test vs Live), and duplicate transaction references.

# 5. Verified Existing Repository State
- Zero payment/transaction tables or provider interfaces exist in `apps/api`.
- `AuditLogService.WriteViewIfAbsentAsync` demonstrates unique-constraint idempotency handling (`SqlException` 2601/2627).

# 6. Proposed Implementation Architecture
- Domain entities: `Payment`, `PaymentAttempt`, `PaymentAllocation`, `WebhookEventLog`.
- Provider contracts in `Taboor_Application/Common/Interfaces/Billing/`: `IPaymentGatewayProvider`, `IPaymentGatewayRegistry`, `PaymentGatewayCapabilities` (Checkout, PaymentLink, VerifyTransaction, Webhooks, Tokenization, SavedCardCharge, Refund, Reconciliation).
- Centralized `PaymentConfirmationProcessor` that locks `Invoice` + `Payment`, validates amount/currency/environment/uniqueness, transitions payment state, creates `PaymentAllocation`, updates `Invoice.AmountPaid`/`Status`, issues `Receipt`, and triggers subscription activation/extension hooks.

# 7. Required Database Changes
- Tables: `Payments`, `PaymentAttempts`, `PaymentAllocations`, `WebhookEventLogs` with unique indexes on `(GatewayKey, Environment, ExternalTransactionId)` and `IdempotencyKey`.

# 8. Required Backend Changes
- Application services & MediatR handlers under `Taboor_Application/Features/Billing/Payments/`: `InitiatePayment`, `ConfirmPayment`, `FailPayment`, `GetPayments`, `GetPaymentById`, `VerifyPaymentStatus`.

# 9. Required API Contracts
- `GET /api/platform/billing/payments`, `GET /api/platform/billing/payments/{id}`, `POST /api/platform/billing/payments/{id}/verify`.

# 10. Required Frontend Changes
- None in Step 04 (UI in Step 13).

# 11. Permissions
- `Platform.Billing.View`, `Platform.Billing.Collect`, `Platform.Billing.Reconcile`.

# 12. Validation Rules
- Allocation sum `<= Payment.Amount` and `<= Invoice.OutstandingBalance` (excess handled as overpayment -> Account Credit in Step 10); strict currency match; reject Test-mode confirmations against Live invoices.

# 13. State Transitions
- `PaymentAttempt`: `Initiated -> Pending -> Succeeded | Failed | Unknown` (`Unknown -> Succeeded | Failed` via verification/reconciliation).
- `Payment`: `Pending -> Succeeded | Failed | Unknown | PartiallyRefunded | Refunded`.

# 14. Transaction Boundaries
- Gateway HTTP calls occur **outside** DB transactions; confirmation + allocation + invoice update + receipt creation + `AuditLog` commit inside a single atomic DB transaction.

# 15. Concurrency Requirements
- Lock `Tenant -> Invoice -> Payment` in deterministic order; `ConcurrencyStamp` on `Payment` & `Invoice`.

# 16. Idempotency Requirements
- `IdempotencyKey` on initiation; unique index on `(Provider, Environment, ExternalTransactionId)` and `WebhookEventId`; duplicate confirmations return existing confirmed outcome cleanly without double-allocating.

# 17. Security Requirements
- Redact gateway headers/secrets from `GatewayResponseMetadata` and `AuditLog`.

# 18. Localization Requirements
- Localized EN/AR payment statuses and failure classification messages.

# 19. Error Handling
- `AppException.Conflict` on duplicate or mismatched currency/amount; safe `Unknown` classification on gateway timeouts.

# 20. Edge Cases
- Gateway timeout after charge succeeded on provider side (`Unknown` state blocking blind retry until verified).
- Concurrent webhook + redirect verification racing to confirm the same payment.

# 21. Dependencies
- Steps 01–03.

# 22. Acceptance Criteria
- Provider-independent contracts compiled; duplicate confirmations & concurrent allocations prevented in SQL Server tests; Test/Live isolation enforced.

# 23. Automated Test Plan
- Unit tests with fake `IPaymentGatewayProvider` (Success, Failure, Timeout/`Unknown`, Mismatched Amount/Currency); SQL Server concurrency tests for double-webhook race.

# 24. Regression Test Plan
- Full `dotnet test Taboor.slnx`.

# 25. Expected Affected Files
- `Taboor_Domain/Entities/` (`Payment`, `PaymentAttempt`, `PaymentAllocation`, `WebhookEventLog`)
- `Taboor_Application/Common/Interfaces/Billing/`
- `Taboor_Application/Features/Billing/Payments/`

# 26. Explicitly Excluded Functionality
- Concrete Paymob HTTP client (Step 06), manual collection UI (Step 05/13), refunds (Step 10).

# 27. Unresolved Decisions
- `PD-08`: Final entity/API names.

# 28. External Blockers
- None (provider-independent layer).

# 29. Implementation Checklist
- [ ] Define `IPaymentGatewayProvider` & capability model
- [ ] Implement `Payment`, `PaymentAttempt`, `PaymentAllocation`
- [ ] Implement atomic idempotent `PaymentConfirmationProcessor`
- [ ] Write concurrency & failure-mode tests

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Next Step:** Step 05 — Manual Billing.
