# Taboor — Phase 11 Comprehensive Remediation Plan

**Branch:** `feature/billing-system`  
**Baseline Commit:** `8968ce23914117a86eb0afeb6c17a0b8634bca02`  
**Current Status:** `CORRECTIONS REQUIRED` -> Remediating 18 Codex Audit Findings  

## Execution Batches
1. **Preparation & Immediate Safety Gates:**
   - Repair `BillingAuditRound2Tests.R2_04` for historical Step 03 schema compatibility.
   - Enforce immediate backend safety gates on unverified/unsafe paths (online refund capability, unapproved historical refund/chargeback cancellation, automatic payment retry, unverified saved-card/recurring charging).
2. **Batch 01 — Financial Integrity & Entitlement Protection:**
   - `C1`: Refund lifecycle (`Requested -> Pending -> Confirmed | Failed | Unknown`), provider capability gating, credit notes only on `Confirmed`.
   - `M1`: Durable refund request idempotency + fingerprint conflict detection.
   - `C3`: Billing-period entitlement provenance on `BillingInvoice` / `TenantSubscriptionTermHistory` so historical refunds never cancel newer paid periods.
   - `H4`: Chargeback entitlement protection reusing billing-period provenance.
3. **Batch 02 — Payment Engine, Paymob & Webhook Reliability:**
   - `C2`: `CreateOnlinePaymentLinkCommandHandler` creates durable internal `BillingPayment` before external checkout and links callbacks.
   - `H3`: Distinguish definitive provider failure from network timeout/malformed/unknown outcomes (`Unknown` preserved for reconciliation).
   - `H2`: Authoritative Paymob webhook identity binding (`id`, `order.id`, `merchant_order_id`, `integration_id`, `amount_cents`, `currency`, `is_live`) + durable event recovery.
4. **Batch 03 — Automation, Account Credits & Reconciliation:**
   - `H1`: Remove no-op completion in `BillingAutomationBackgroundService`; enforce `PD-13` & provider capability gates.
   - `M2`: Account credit idempotency (`IdempotencyKey` + fingerprint) + automatic credit application foundation before external charge.
   - `M3`: Signed credit adjustments (positive & negative within `Balance >= 0`).
   - `M4`: Bounded, paginated, resumable reconciliation with explicit capability boundaries.
5. **Batch 04 — Dashboard, Reports, Exports & Admin UI:**
   - `H5`: Collection attribution by authoritative `PaidAtUtc` (never `CreatedAtUtc`).
   - `M5`: Server-side SQL aggregation in `GetBillingOverviewQuery`.
   - `H6`: Billing filters (environment, currency, date range, tenant, plan snapshot, method, status) + CSV/Excel exports (`Platform.Billing.Export`).
   - `L2`: Complete EN/AR localization audit & fix.
   - Browser visual verification & screenshots under `artifacts/phase-11-remediation-ui-review/`.
6. **Batch 05 — Database Migration, Regression & Final Hardening:**
   - `L1`, `I1`, `I2`: Reconcile decision ID drift, complete upgrade verification (Fresh, Baseline, Step 03, Round 1, Round 2, Pre-remediation -> Latest), full backend & frontend regression, NuGet/npm audits, PDF regression, and power restoration.
