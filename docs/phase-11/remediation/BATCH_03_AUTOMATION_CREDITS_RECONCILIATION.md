# Phase 11 Remediation — Batch 03: Automation Truthfulness, Account Credits & Bounded Reconciliation

**Findings Addressed:** `H1`, `M2`, `M3`, `M4`  
**Status:** `IMPLEMENTED & VERIFIED`

## Summary of Changes
1. **Truthful Payment Retry Job Execution (`H1`):**
   - Updated `BillingAutomationBackgroundService` (`BillingJobType.PaymentRetry`) so it never marks an unexecuted no-op retry as `Completed` when `MaxPaymentRetryAttempts` is configured. It now validates saved-card gateway capability (`SupportsSavedCardCharge`), absence of `Unknown` payments, active `SubscriptionBillingConsent`, and active `TenantPaymentMethod`, marking the job `Failed` with an explicit diagnostic reason when prerequisites/adapter are absent.
2. **Account Credit Idempotency, Signed Adjustments & Auto-Apply (`M2`, `M3`):**
   - Added `IdempotencyKey` and `RequestFingerprint` to `TenantAccountCreditLedgerEntry` with filtered unique index `UX_TenantAccountCreditLedger_Balance_IdempotencyKey` (`AddBillingBatch03RemediationPhase11` migration).
   - Added `TenantAccountCreditBalance.DebitAdjustment(...)` and updated `AdjustAccountCreditCommand` to support signed positive and negative adjustments (`!= 0`) while forbidding negative balances (`409 Conflict`) and enforcing idempotency + payload fingerprint matching.
   - Added `IdempotencyKey` + fingerprint validation to `ApplyAccountCreditsToInvoiceCommand`.
   - Added `AutoApplyAccountCreditsToInvoiceCommand` foundation for settling eligible issued invoices from matching `(TenantId, Environment, Currency)` credit balances without creating external cash payments.
3. **Bounded Cursor-Paginated Reconciliation (`M4`):**
   - Updated `RunReconciliationCommand` and `ReconciliationRunDto` with bounded `PageSize` (1..500), `AfterPaymentId` cursor pagination, optional `Currency` filter, `HasMore`, `NextCursorPaymentId`, and explicit `ProviderListingSupported: false` disclosure.

## Verification
- `dotnet ef migrations add AddBillingBatch03RemediationPhase11` + `dotnet build Taboor.slnx --no-restore` -> 0 warnings, 0 errors.
- `dotnet test Taboor.slnx --filter "FullyQualifiedName~BillingAutomationJobsIntegrationTests|FullyQualifiedName~M2_M3_AccountCredits|FullyQualifiedName~M4_RunReconciliation"` -> **Passed: 4, Failed: 0, Skipped: 0**.
