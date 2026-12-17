# Phase 11 Remediation — Batch 01: Refund Integrity & Idempotency (`C1`, `M1`)

**Status:** `READY FOR INDEPENDENT REVIEW` (NOT accepted or completed)  
**Branch:** `feature/billing-system`  
**Additive Migration:** `20261217163122_AddBillingBatch01RefundIntegrityHardeningPhase11` (and prior `AddBillingBatch01RemediationPhase11`)

## 1. Root Causes Addressed
- **`C1` (Authoritative Refund Confirmation):** Previously, `GatewayRefundResult` only returned `(Outcome, ExternalRefundId, FailureCode, FailureMessageSafe)` and `ConfirmRefundCommand` accepted a caller-supplied `ExternalRefundId` without verifying binding to the original payment, amount, currency, environment, or merchant account. An arbitrary or substituted reference could confirm a refund.
- **`M1` (Durable Refund Idempotency & External Operation Recovery):** Previously, `IdempotencyKey` was optional for online refunds, only read from the request body (not `Idempotency-Key` header), and the frontend `BillingPaymentsPage` did not generate or preserve a logical `idempotencyKey` across transient retry attempts. Furthermore, `BillingCreditNotes` lacked a standalone unique index on `RefundId`.

## 2. Corrections & Financial Invariants
- **Authoritative Binding (`BillingRefundEvidenceValidator`):** Online `Confirmed` outcomes in both `ExecuteRefundCommandHandler` and `ConfirmRefundCommandHandler` now require:
  - `Outcome == RefundStatus.Confirmed`
  - Non-empty `ExternalRefundId` matching any previously recorded `BillingRefund.ExternalRefundId` and not bound to any other refund
  - `OriginalExternalTransactionId == BillingPayment.ExternalPaymentId`
  - `VerifiedAmount == BillingRefund.Amount`
  - `VerifiedCurrency == BillingRefund.Currency`
  - `VerifiedEnvironment == BillingRefund.Environment`
  - `VerifiedMerchantId == PaymentGateway.MerchantId` (when configured)
  - Mismatch transitions the refund to `RefundStatus.Unknown`, preserves its balance reservation, writes an audit entry, and throws `409 Conflict` without issuing a credit note.
- **No Arbitrary Reference Substitution:** `ConfirmRefundCommandHandler` rejects (`409 Conflict`) any attempt to supply a different `ExternalRefundId` when one is already recorded on the refund, or one already owned by another refund.
- **Durable Idempotency & Recovery:**
  - `PlatformBillingRefundsController.ExecuteRefund` accepts `Idempotency-Key` header or body `IdempotencyKey` (rejecting mismatched header/body with `400 Validation`).
  - Online refunds require a non-empty `IdempotencyKey` (`400 Validation` if missing).
  - Tx 1 persists `BillingRefund (Requested)` + `IdempotencyKey` + `RequestFingerprint` and commits BEFORE calling `IRefundCapablePaymentGatewayProvider.ExecuteRefundAsync` outside any DB transaction.
  - On restart/retry after a Tx 2 failure, `ExecuteRefundCommand` returns the persisted refund without re-invoking `ExecuteRefundAsync`; recovery proceeds via `ConfirmRefundCommand` calling `VerifyRefundAsync(GatewayRefundVerificationRequest)` with stable `(RefundId, ExternalRefundId, OriginalExternalTransactionId, IdempotencyKey, Environment)`.
- **One Credit Note Per Refund:** Added filtered unique index `UX_BillingCreditNotes_RefundId` (`[RefundId] IS NOT NULL`) in `BillingConfigurations.cs`.
- **Frontend Retry Safety:** `BillingPaymentsPage.tsx` + `billing-api.ts` + `use-billing.ts` generate a logical `idempotencyKey` per refund submission, send it in both body and `Idempotency-Key` header, and preserve it across failed retries until success, cancel, or parameter change.

## 3. Changed Files (Batch 01)
- `apps/api/Taboor_Application/Common/Interfaces/Billing/IPaymentGatewayProvider.cs`
- `apps/api/Taboor_Application/Features/Billing/Refunds/Common/BillingRefundEvidenceValidator.cs` (new)
- `apps/api/Taboor_Application/Features/Billing/Refunds/Commands/ExecuteRefund/ExecuteRefundCommand.cs`
- `apps/api/Taboor_Application/Features/Billing/Refunds/Commands/ConfirmRefund/ConfirmRefundCommand.cs`
- `apps/api/Taboor_Domain/Entities/Billing/BillingRefund.cs`
- `apps/api/Taboor_Infrastructure/Configurations/Billing/BillingConfigurations.cs`
- `apps/api/Taboor_Infrastructure/DB/Migrations/20261217163122_AddBillingBatch01RefundIntegrityHardeningPhase11.cs` (new)
- `apps/api/Taboor_API/Controllers/Platform/PlatformBillingRefundsController.cs`
- `apps/api/Taboor.Tests/BillingRefundsAndCreditsTests.cs`
- `apps/dashboard/src/feature/billing/api/billing-api.ts`
- `apps/dashboard/src/feature/billing/hooks/use-billing.ts`
- `apps/dashboard/src/feature/billing/components/BillingPaymentsPage.tsx`
- `apps/dashboard/src/feature/billing/__tests__/billing-pages.test.tsx`

## 4. Verification Evidence
- `dotnet build Taboor.slnx --no-restore` -> 0 warnings, 0 errors.
- `dotnet ef migrations has-pending-model-changes --project Taboor_Infrastructure --startup-project Taboor_API --no-build` -> No pending changes.
- `dotnet test Taboor.slnx --no-build --filter "FullyQualifiedName~BillingRefundsAndCreditsIntegrationTests"` -> **10 passed, 0 failed, 0 skipped** (`T01`–`T19` covered with controlled `FakeRefundCapableGatewayProvider` & `FaultingAuditLogService`).
- `dotnet test Taboor.slnx --no-build --filter "FullyQualifiedName~BillingDisputesAndReconciliationIntegrationTests|FullyQualifiedName~BillingInvoicesAndReceiptsIntegrationTests"` -> **8 passed, 0 failed, 0 skipped**.
- `npx vitest run src/feature/billing/__tests__/billing-pages.test.tsx` -> **4 passed, 0 failed** (`T20` included).

## 5. Remaining Provider Limitations & Owner Decisions
- **Paymob Refund Capability:** Paymob refund API support remains unverified and disabled (`PaymobPaymentGatewayProvider.Capabilities.SupportsRefunds == false`). Do not enable `SupportsRefunds` on Paymob without verified provider contracts and sandbox credentials.
- **Pending Owner Decisions:** `PD-03`, `PD-04`, `PD-05`, `PD-06`, `PD-09`, `PD-13`, `S02-MED-002`.
