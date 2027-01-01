# 1. Step Title
Step 10 — Refunds & Account Credits

# 2. Objective
Implement full and partial Refunds (with provider sync, linked Credit Notes, and entitlement termination on full refund) and a tenant-scoped, non-withdrawable Account Credit Ledger with automatic invoice application.

# 3. Implementation Status
`NOT STARTED`

# 4. Approved Business Requirements
- **Refunds:** Full and partial supported. Requested by tenants via Support; executed by authorized Platform Admins (`Platform.Billing.Refund` + mandatory reason + audit log). Cap at remaining refundable amount.
- **Refund Lifecycle:** `Requested`, `Pending`, `Confirmed`, `Failed`. Financial totals update only on `Confirmed`.
- **Entitlement Impact:** Confirmed **full refund** terminates associated subscription entitlement and stops auto-renewal (without accidentally terminating a newer independently paid subscription — edge case `PD-03`). Confirmed **partial refund** preserves subscription entitlement.
- **Mandatory Step 10 Acceptance Gate (`S01-MED-002` — Deferred Audit Finding):** No refund write path may be enabled until original payment-to-invoice allocation provenance is enforced (verifying the payment actually funded the selected invoice, rejecting unrelated same-tenant invoices, preserving tenant/environment/currency isolation, enforcing aggregate refund limits, and defining multi-invoice allocation refund policy with tests for unrelated same-tenant, cross-tenant, cross-environment, cross-currency, multi-invoice, concurrent, and aggregate refund scenarios).
- **Account Credits:** Tenant-scoped credit ledger (sources: admin compensation, genuine overpayments, financial corrections, approved adjustments). Auto-applied to next eligible invoice before charging external payment methods.
- **Credit Restrictions:** Non-withdrawable, non-transferable between tenants, not a general-purpose wallet, currency-bound, concurrency-safe (no negative balance), **never counted as new external cash collection**.

# 5. Verified Existing Repository State
- Zero refund or credit ledger entities exist. Support ticket module (`Phase 9`) already handles tenant support requests.

# 6. Proposed Implementation Architecture
- Domain entities: `Refund` (`Requested`, `Pending`, `Confirmed`, `Failed`, `Amount`, `Currency`, `Reason`, `ProviderRefundId`, `LinkedCreditNoteId`), `AccountCreditLedgerEntry` (`TenantId`, `Currency`, `AmountDelta`, `BalanceAfter`, `SourceType`, `Reason`, `ReferenceId`).
- Atomic credit balance consumption using row-level lock on `TenantCreditBalance` (or `Serializable` check) before external payment initiation.

# 7. Required Database Changes
- `Refunds`, `AccountCreditBalances` (per `TenantId + Currency` with `>= 0` check constraint), and `AccountCreditLedgerEntries` (append-only).

# 8. Required Backend Changes
- `RequestRefundCommand`, `ExecuteRefundCommand`, `ConfirmRefundWebhookOrSyncCommand`, `AdjustAccountCreditCommand`, `ApplyAccountCreditsToInvoiceCommand`, `GetTenantCreditLedgerQuery`.

# 9. Required API Contracts
- `GET /api/platform/billing/refunds`, `POST /api/platform/billing/payments/{id}/refunds`, `POST /api/platform/billing/refunds/{id}/sync`, `GET /api/platform/billing/tenants/{id}/credits`, `POST /api/platform/billing/tenants/{id}/credits/adjust`.

# 10. Required Frontend Changes
- Refunds & Account Credits views in Step 13 UI.

# 11. Permissions
- `Platform.Billing.Refund` (refund execution), `Platform.Billing.Override` (manual credit adjustments), `Platform.Billing.View`.

# 12. Validation Rules
- `RefundAmount > 0` and `<= Payment.Amount - ConfirmedAndPendingRefunds`; mandatory `Reason`; manual credit adjustment requires positive/negative non-zero amount + reason; credit consumption cannot drop balance `< 0`.

# 13. State Transitions
- `Refund`: `Requested -> Pending -> Confirmed | Failed` (or `Requested -> Confirmed` for manual cash/bank refunds).

# 14. Transaction Boundaries
- Gateway refund HTTP call occurs outside DB transaction; `ConfirmRefund` + `CreditNote` + `Payment.RefundedAmount` + entitlement termination + `AuditLog` commit atomically.

# 15. Concurrency Requirements
- Lock `Payment -> Invoice -> TenantSubscription` during refunds; lock `AccountCreditBalance` with `CHECK (Balance >= 0)` during concurrent credit applications.

# 16. Idempotency Requirements
- Unique `(ProviderKey, ProviderRefundId)`; idempotency key on `ExecuteRefundCommand` and `ApplyAccountCreditsToInvoiceCommand`.

# 17. Security Requirements
- Strict permission & mandatory reason on refunds/adjustments; immutable ledger entries.

# 18. Localization Requirements
- EN/AR refund statuses, credit source labels, and credit-note PDFs.

# 19. Error Handling
- `AppException.Conflict` on over-refund or insufficient credit balance under concurrency.

# 20. Edge Cases
- Historical full refund when tenant already has a newer paid active subscription (`PD-03`).
- Overpayment on manual/online payment creating an `AccountCreditLedgerEntry` automatically.

# 21. Dependencies
- Steps 01–06, 08; `PD-03`, `PD-06`; Paymob refund API confirmation.

# 22. Acceptance Criteria
- Over-refunds & negative credit balances impossible under concurrency; full refund terminates only the associated entitlement; internal credit application excluded from external cash collections.

# 23. Automated Test Plan
- SQL Server LocalDB concurrency tests for parallel refunds and parallel credit consumption; full vs. partial refund entitlement tests.

# 24. Regression Test Plan
- Full `dotnet test Taboor.slnx`.

# 25. Expected Affected Files
- `Taboor_Domain/Entities/` (`Refund`, `AccountCreditBalance`, `AccountCreditLedgerEntry`)
- `Taboor_Application/Features/Billing/Refunds/` & `Credits/`

# 26. Explicitly Excluded Functionality
- Self-service wallet withdrawal, tenant-to-tenant credit transfers, automatic refunds on cancellation/downgrade.

# 27. Unresolved Decisions
- **`PD-03`:** Historical full-refund entitlement edge case when a newer paid entitlement exists.
- **`PD-06`:** Accounting distinction between compensation credits vs. overpayment credits.

# 28. External Blockers
- Paymob refund API capability confirmation (`PENDING PROVIDER CONFIRMATION`).

# 29. Implementation Checklist
- [ ] Resolve `PD-03` and `PD-06`
- [ ] Implement `Refund` entity & lifecycle + `CreditNote` link
- [ ] Implement `AccountCreditLedger` + auto-apply to invoices
- [ ] Write SQL Server concurrency & entitlement tests

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Next Step:** Step 11 — Disputes & Reconciliation.
