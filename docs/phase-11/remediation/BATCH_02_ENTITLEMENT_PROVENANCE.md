# Phase 11 — Batch 02: Subscription Entitlement Provenance (`C3`, `H4`)

- **Status:** `ACCEPTED FOR LOCAL IMPLEMENTATION`
- **Branch:** `feature/billing-system`
- **Migrations:**
  - `20261218140418_AddSubscriptionEntitlementProvenanceBatch02Phase11`
  - `20261218145238_AddInvoiceIntendedEntitlementProvenanceBatch02Phase11`
  - `20261218152234_AddDisputeReversalAccountingBatch02Round03Phase11`
  - `20261218154823_AddDisputeAccountingEvidenceAndHistoryBatch02Round04Phase11`
  - `20261218164507_AddEvidenceSourceCheckConstraintsBatch02Round05Phase11`
  - `20261218171524_AddSubscriptionCancellationProvenanceBatch02Round06Phase11`

## 1. Root Cause Analysis
1. **C3 (Late Settlement Entitlement Misbinding):** `BillingInvoice` previously lacked an issuance-time baseline (`IntendedBaseEntitlementId`). When a subscription invoice remained unpaid across a plan change, manual renewal, or upgrade, `CurrentEntitlementId` rotated, and subsequent late settlement could bind the stale invoice to the newer entitlement or execute `CompletePaidRenewal` / `ApplyPaidUpgrade` against an unrelated subscription state.
2. **H4 (Incorrect Termination After Partial Funding Reversal):** `ResolvePaymentDisputeCommand` previously checked only payment-level full dispute (`dispute.DisputedAmount == dispute.Payment.Amount`) and invoked `EvaluateAndTerminateEntitlementAsync` directly without aggregating all payment allocations, account-credit contributions, confirmed refunds, and lost disputes at the invoice level.

## 2. Issuance-to-Settlement Provenance Invariant (`C3`)
- **`BillingInvoice.IntendedBaseEntitlementId` (`Guid?`):** Captured immutably at draft creation (`CreateDraftInvoiceCommandHandler`, `ProcessSubscriptionRenewalBillingCommand`, `InitiatePaidUpgradeCommand`) and validated/locked at issuance (`IssueInvoiceCommandHandler` under canonical lock order `Tenant -> TenantSubscription -> BillingInvoice`).
- **Immutability:** `IntendedBaseEntitlementId` is excluded from `allowedPostIssueInvoiceProperties` in `ApplicationDbContext.EnforceBillingDocumentImmutability()`, preventing post-issue modification; `FundedEntitlementId` remains write-once (`null -> Guid`).
- **Strict Settlement Validation (`BillingEntitlementTerminationHelper.BindSubscriptionEntitlementOnInvoicePaidAsync`):**
  - Verifies `invoice.IntendedBaseEntitlementId.HasValue`, active non-canceled `TenantSubscription`, `sub.CurrentEntitlementId == invoice.IntendedBaseEntitlementId.Value`, and `LastRenewalInvoiceId` consistency.
  - On stale, superseded, canceled, or legacy (`IntendedBaseEntitlementId == null`) late settlements: preserves genuine received funds (`PaymentStatus.Succeeded`, `BillingReceipt`, `InvoiceStatus.Paid`) without mutating the subscription or binding `FundedEntitlementId`, and creates an idempotent `ReconciliationRun` + `ReconciliationDiscrepancy` (`StatusMismatch`) plus audit metadata (`RequiresReconciliation = true`).

## 3. Authoritative Invoice-Level Funding Reversal Evaluation (`H4` — Round 03)
- **Durable Reversal Classification (`PaymentDispute` + `DisputeReversalAccountingMode`):**
  - `Unclassified`, `Independent`, `OverlapsExistingReversal` (validated against `OverlappingRefundId`, `OverlappingDisputeId`, and `OverlappingAmount` on `ResolvePaymentDisputeCommand` and `PaymentDispute.Resolve`).
- **`BillingEntitlementTerminationHelper.EvaluateAndTerminateOnInvoiceFundingReversalAsync`:**
  - Aggregates all settled `BillingPaymentAllocations` (`Succeeded`, `PartiallyRefunded`, `Refunded`) plus `TenantAccountCreditLedgerEntries` (`InvoiceApplication`, `AmountDelta < 0`) for the invoice.
  - Accumulates `Independent` reversals (`RefundStatus.Confirmed` + `Independent` lost disputes + sole `Unclassified` lost dispute with no other reversals) up to payment/allocation bounds.
  - Deduplicates `OverlapsExistingReversal` disputes using explicit `OverlappingAmount` or referenced `OverlappingRefundId` / `OverlappingDisputeId` amounts.
  - Contains `Unclassified` multi-reversal ambiguity fail-safely (`WithheldAmbiguousReversalOverlap` + idempotent `Open` `ReconciliationDiscrepancy` `StatusMismatch`) and flags over-reversals exceeding payment amount (`AmountMismatch`) while capping attribution at payment/allocation bounds.
  - Used consistently by `ExecuteRefundCommand`, `ConfirmRefundCommand`, and `ResolvePaymentDisputeCommand`.

## 4. Cancellation Provenance & Shared Restoration Eligibility (`H4` — Round 06)
- **Durable Cancellation Provenance (`SubscriptionCancellationSource` + `TenantSubscription`):**
  - Tracks `CancellationSource` (`Unknown`, `ManualAdmin`, `ScheduledPeriodEnd`, `FinancialRefundReversal`, `FinancialDisputeReversal`), `CanceledEntitlementId`, `CancellationInvoiceId`, `CancellationTriggerPaymentId`, `CancellationTriggerDisputeId`, `CancellationTriggerRefundId`, and `LastFinancialTerminationAtUtc`.
  - Financial reversal terminations (`TerminateByFinancialReversal`) record full provenance and append `FinancialReversalTermination` term history; manual (`Cancel`) and scheduled (`ExecuteScheduledCancellation`) cancellations record their own source and clear all financial provenance fields; restoration and reactivation transitions clear stale provenance via `ClearCancellationProvenance()`.
- **Shared Authoritative Eligibility (`BillingEntitlementTerminationHelper.EvaluateManualRestorationEligibilityAsync`):**
  - Used identically by both `GetPaymentDisputeAccountingContextQuery` and `RestoreDisputeEntitlementCommand` to enforce lost dispute status, active non-suspended tenant, tenant/environment/currency match, canceled status, authoritative financial cancellation source + matching entitlement/invoice/trigger IDs, subsequent `PaymentDisputeAccountingHistory` correction after `LastFinancialTerminationAtUtc`, unexpired period, no active/trialing/newer subscription, no unresolved financial ambiguity, and positive remaining net funding.

## 5. Verification Evidence (After Final Edit)
- `dotnet build Taboor.slnx --no-restore`: **0 Warning(s), 0 Error(s)**
- `dotnet ef migrations has-pending-model-changes --project Taboor_Infrastructure --startup-project Taboor_API --no-build`: **No changes have been made to the model since the last migration.**
- `BillingEntitlementProvenanceIntegrationTests` (complete final run): **41/41 passed** (0 failed, 0 skipped, 10m53s) — includes `FinancialRefundReversal` + subsequent dispute accounting correction restoration (`H4_Round06_RefundTriggeredTermination_FollowedByDisputeAccountingCorrection_PermitsManualRestoration`)
- `BillingDisputesAndReconciliationIntegrationTests` (Round 06): **4/4 passed** (0 failed, 0 skipped, 1m13s)
- `BillingRefundsAndCreditsIntegrationTests` (Round 05, unchanged): **23/23 passed** (0 failed, 0 skipped)
- Frontend `vitest` (`billing-pages.test.tsx`, Round 05, unchanged): **12/12 passed**; `tsc --noEmit` & scoped `eslint`: **0 errors**
