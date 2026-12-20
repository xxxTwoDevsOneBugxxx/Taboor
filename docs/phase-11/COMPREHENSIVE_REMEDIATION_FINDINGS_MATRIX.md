# Taboor — Phase 11 Comprehensive 18-Finding Resolution Matrix

| Finding | Severity | Summary | Status |
|---|---|---|---|
| C1 | Critical | Insufficient authoritative refund confirmation | `READY FOR INDEPENDENT RE-AUDIT` |
| C2 | Critical | Online payment link has no corresponding internal payment | `SELF-AUDIT COMPLETE / READY FOR ACCEPTANCE` |
| C3 | Critical | Historical refund cancels a later paid entitlement | `ACCEPTED FOR LOCAL IMPLEMENTATION` |
| H1 | High | Automatic payment retry is a no-op | `VERIFIED (DEFERRED PENDING PROVIDER)` — `BillingAutomationBackgroundService` enforces `sp_getapplock`, `PD-13`, `Unknown` guard, consent/method checks, and honest deferral without fabricating charges |
| H2 | High | Insufficient signed webhook identity binding | `SELF-AUDIT COMPLETE / READY FOR ACCEPTANCE` |
| H3 | High | Unknown checkout outcome treated as failure | `SELF-AUDIT COMPLETE / READY FOR ACCEPTANCE` |
| H4 | High | Historical chargeback cancels a later paid entitlement | `ACCEPTED FOR LOCAL IMPLEMENTATION` |
| H5 | High | Collections use payment creation date instead of success date | `VERIFIED & FIXED` — `PaidAtUtc ?? CreatedAtUtc` verified; fixed `PlanId`/`MethodKey` refund filtering |
| H6 | High | Missing billing filters and exports | `VERIFIED & FIXED` — `ExportDialog` wired to centralized `exports` module; added `methodKey` forwarding |
| M1 | Medium | Incomplete refund idempotency & external operation recovery | `READY FOR INDEPENDENT RE-AUDIT` |
| M2 | Medium | Missing credit idempotency and automatic application | `VERIFIED` — `AdjustAccountCreditCommand` (`IdempotencyKey` + `v2:` fingerprint) & `AutoApplyAccountCreditsToInvoiceCommand` |
| M3 | Medium | Positive-only credit adjustments | `VERIFIED` — Negative adjustments supported with non-negative balance guard |
| M4 | Medium | Partial and unbounded reconciliation | `VERIFIED` — Cursor-paginated `RunReconciliationCommand` (`PageSize` `1..500`, `AfterPaymentId`, `HasMore`) |
| M5 | Medium | In-memory financial reporting aggregation | `VERIFIED & FIXED` — SQL `GroupBy`/`Sum`/`Count` verified; fixed refund filter parity for `PlanId`/`MethodKey` |
| L1 | Low | Decision identifier drift | `READY FOR FINAL PHASE 11 REVIEW` |
| L2 | Low | Untranslated billing overview text | `FIXED & VERIFIED` — EN/AR `overview.methods.*` keys wired in `BillingOverviewPage.tsx` |
| I1 | Info | Migration test repair incorrectly classified as owner decision | `CLOSED` — Historical test seed repaired in preparation pass |
| I2 | Info | Incomplete final verification evidence | `READY FOR FINAL PHASE 11 REVIEW` |
