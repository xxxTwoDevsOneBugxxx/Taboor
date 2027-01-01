# 1. Step Title
Step 11 — Disputes & Reconciliation

# 2. Objective
Implement Dispute / Chargeback tracking (preserving access during pending disputes and separating chargeback fees from principal) and idempotent Scheduled + Manual Reconciliation comparing internal records against provider transactions.

# 3. Implementation Status
`NOT STARTED`

# 4. Approved Business Requirements
- **Disputes & Chargebacks:** Track dispute/chargeback notifications, references, associated payment, disputed amount, currency, status, resolution, gateway fees (recorded separately from principal), admin notes, and audit history. Notify Platform Admin & Support users.
  - Pending disputes **must not** automatically terminate subscription access.
  - Confirmed lost full chargeback terminates the associated subscription entitlement per approved policy.
- **Reconciliation:** Support scheduled and manual idempotent reconciliation comparing internal vs. provider transactions: missing transactions, duplicate transactions, amount/currency/status discrepancies, missing webhooks, refund discrepancies, admin discrepancy review, and resolution history.
  - Never silently overwrite internal financial records; require `Platform.Billing.Reconcile` + reason for manual corrections.
  - Unknown payment outcomes must be reconciled before another charge is attempted.

# 5. Verified Existing Repository State
- Zero dispute or reconciliation entities exist. `NotificationService` & `Support` (`Phase 9`) exist for alerting admins/support agents.

# 6. Proposed Implementation Architecture
- Domain entities: `PaymentDispute` (`Opened`, `UnderReview`, `Won`, `Lost`, `Closed`), `ReconciliationRun`, `ReconciliationDiscrepancy` (`Open`, `Resolved`, `Ignored`, discrepancy classification).
- `ReconciliationEngine` querying `IPaymentGatewayProvider.FetchTransactionsAsync(from, to)` and `PaymentAttempt` (`Unknown`), generating discrepancy items without mutating ledger records automatically.

# 7. Required Database Changes
- Tables: `PaymentDisputes`, `ReconciliationRuns`, `ReconciliationDiscrepancies` with unique `(ProviderKey, ProviderDisputeId)` and `(ReconciliationRunId, PaymentId/ExternalTxId)`.

# 8. Required Backend Changes
- `ProcessDisputeWebhookCommand`, `ResolveDisputeCommand`, `RunReconciliationCommand`, `ResolveReconciliationDiscrepancyCommand`, `GetDisputesQuery`, `GetReconciliationRunsQuery`.

# 9. Required API Contracts
- `GET /api/platform/billing/disputes`, `PATCH /api/platform/billing/disputes/{id}/notes`
- `POST /api/platform/billing/reconciliation/run`, `GET /api/platform/billing/reconciliation/runs`, `POST /api/platform/billing/reconciliation/discrepancies/{id}/resolve`.

# 10. Required Frontend Changes
- Disputes & Reconciliation pages in Step 13 UI.

# 11. Permissions
- `Platform.Billing.View`, `Platform.Billing.Reconcile`, `Platform.Billing.Override`.

# 12. Validation Rules
- Mandatory resolution notes on manual discrepancy resolution; chargeback fee `>= 0` recorded separately from disputed principal.

# 13. State Transitions
- `PaymentDispute`: `Opened -> UnderReview -> Won | Lost`.
- `ReconciliationDiscrepancy`: `Open -> Resolved | Dismissed`.

# 14. Transaction Boundaries
- Provider fetch happens outside DB transactions; discrepancy persistence and manual resolutions commit atomically with `AuditLog`.

# 15. Concurrency Requirements
- `sp_getapplock` (`Taboor_BillingReconciliation`) preventing overlapping reconciliation runs; `ConcurrencyStamp` on discrepancies/disputes.

# 16. Idempotency Requirements
- Re-running reconciliation over the same date window must not create duplicate open discrepancies for the same unresolved issue.

# 17. Security Requirements
- Mask/omit sensitive gateway payloads; restrict discrepancy resolution to `Platform.Billing.Reconcile`.

# 18. Localization Requirements
- EN/AR dispute statuses, discrepancy types, and admin notifications.

# 19. Error Handling
- Record provider API failures on `ReconciliationRun` safely without throwing away partial diagnostics.

# 20. Edge Cases
- Missing webhook where gateway succeeded: reconciliation surfaces discrepancy and can invoke `PaymentConfirmationProcessor` idempotently once verified.
- Unknown payment outcome resolved as `Succeeded` vs `Failed`.

# 21. Dependencies
- Steps 01, 04, 06, 08, 10; Paymob dispute/reconciliation capabilities.

# 22. Acceptance Criteria
- Pending disputes keep subscription access intact; lost full chargebacks terminate entitlement; reconciliation detects missing/mismatched/duplicate records idempotently without silent overwrites.

# 23. Automated Test Plan
- Integration tests with simulated provider feeds (missing webhook, amount mismatch, duplicate tx, lost chargeback entitlement termination).

# 24. Regression Test Plan
- Full `dotnet test Taboor.slnx`.

# 25. Expected Affected Files
- `Taboor_Domain/Entities/` (`PaymentDispute`, `ReconciliationRun`, `ReconciliationDiscrepancy`)
- `Taboor_Application/Features/Billing/Disputes/` & `Reconciliation/`

# 26. Explicitly Excluded Functionality
- Automated silent overwriting of ledger records; Tenant Panel dispute UI.

# 27. Unresolved Decisions
- `PD-05`: Chargeback & fee treatment in Net Collections.

# 28. External Blockers (`PENDING PROVIDER CONFIRMATION`)
- Paymob dispute/chargeback webhook format & transaction-list query limits.

# 29. Implementation Checklist
- [ ] Implement `PaymentDispute` entity & lost-chargeback handler
- [ ] Implement `ReconciliationRun` & `ReconciliationDiscrepancy`
- [ ] Implement idempotent reconciliation engine & `sp_getapplock`
- [ ] Write discrepancy & dispute tests

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Next Step:** Step 12 — Automation & Notifications.
