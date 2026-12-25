# Taboor — Phase 12: R-01 Final Atomic Environment Isolation Report

> **Branch:** `feature/platform-dashboard`  
> **Baseline HEAD:** `728db42d28af55dee51245cc6f39932a25c42325`  
> **Status:** `R-01 — RESOLVED AND READY FOR INDEPENDENT RE-AUDIT`  
> **Database Migrations:** None (`No changes have been made to the model since the last migration.`)  
> **Phase 11 Financial Modifications:** None  
> **Phase 13 / Tenant Panel Work:** None started  
> **Git Mutations:** None (no commit, push, reset, checkout, stash, or clean)

---

## 1. Root Cause & Atomic Snapshot Strategy
- Previous implementations read `BillingSettingsService.GetAuthoritativeAsync(ct)` before validating `request.Environment`, allowing initialization-capable settings creation (default `BillingSettings` / missing `BillingNotificationEventConfigs`) on rejected requests and creating a time-of-check/time-of-use window if settings switched mid-request.
- **Current implementation (`RunReconciliationCommand.cs`):**
  1. Removed `IBillingSettingsService` dependency from `RunReconciliationCommandHandler`.
  2. Validates `request.Environment` enum definition (`Enum.IsDefined`) **before any database query** (`ErrorType.Validation`, HTTP 400).
  3. Reads `context.BillingSettings.AsNoTracking().Select(s => (BillingEnvironment?)s.ActiveEnvironment).FirstOrDefaultAsync(ct)` **exactly once**.
  4. Rejects missing settings (`ErrorType.Conflict`, HTTP 409) and invalid persisted enum values (`ErrorType.Conflict`, HTTP 409).
  5. Rejects explicit environment mismatch (`ErrorType.Conflict`, HTTP 409).
  6. Binds `var env = persistedEnv.Value;` as an immutable local value for the **entire** lifecycle:
     - `BillingPayments` query (`p.Environment == env`)
     - `ReconciliationDiscrepancies` open check (`d.Environment == env`)
     - `ReconciliationRun.Start(env, ...)`
     - `provider.VerifyTransactionAsync(p.ExternalPaymentId, env, ct)`
     - `AuditLogEntry` (`["Environment"] = run.Environment.ToString()`)
  - **Omitted `Environment` (`null`):** Follows the exact same single captured snapshot (`persistedEnv.Value`).

## 2. Deterministic Concurrency & Zero-Write Tests Added (`PlatformDashboardTests.cs`)
- `R01_AtomicSnapshot_SwitchAfterValidation_KeepsRunStrictlyInCapturedEnvironment` (`Live -> Test` and `Test -> Live` theory):
  - Uses `PostSettingsReadBarrierInterceptor` + `Barrier(2)` to pause reconciliation immediately before the `BillingPayments` query while a concurrent task updates `BillingSettings.ActiveEnvironment` in SQL.
  - Asserts run environment, every `VerifyTransactionAsync` call, every discrepancy, and the audit entry remain strictly in `initialEnv`, with zero cross-environment payments checked.
- `R01_ConcurrentReconciliationRuns_AndOmittedEnvironment_StayStrictlyInCapturedEnvironment`:
  - Two simultaneous runs (one explicit `Test`, one omitted `null`) synchronized via `Barrier(2)` both execute strictly in `Test` with distinct run IDs.
- `R01_InvalidPersistedEnvironment_RejectsWithConflictAndZeroWrites`:
  - Updates `ActiveEnvironment` to invalid `99`, asserts `ErrorType.Conflict`, `0` SQL writes, `0` provider calls, `0` audit entries, then restores `Test`.
- `R01_RunReconciliation_ColdStateMissingSettingsOrMismatch_ProducesZeroSqlWritesAndZeroProviderCalls` and `P12Final01_RunReconciliation_BlocksEnvironmentMismatchAndInvalid_WithoutWrites`:
  - Uses `WriteDetectingInterceptor` (detects `INSERT`/`UPDATE`/`DELETE`/`MERGE` across `NonQueryExecuting`, `NonQueryExecutingAsync`, `ReaderExecutingAsync` on that `DbContext`).
  - **Interceptor limitation:** Observes EF Core commands executed through the instrumented `DbContext`; it does not monitor external out-of-band SQL connections or raw TDS traffic outside that context.

## 3. Exact Verification Results
- **Backend build:** `dotnet build apps/api/Taboor.Tests/Taboor.Tests.csproj --no-restore` -> `0 Warning(s), 0 Error(s)` (`6.99s`)
- **Backend SQL Server LocalDB tests:**
  `dotnet test apps/api/Taboor.Tests/Taboor.Tests.csproj --no-build --filter "FullyQualifiedName~R01_|FullyQualifiedName~P12Final01_|FullyQualifiedName~BillingDisputesAndReconciliationTests.M4_RunReconciliation|FullyQualifiedName~BillingBatch04ReportsTests"`
  -> **`Passed: 7, Failed: 0, Skipped: 0, Total: 7`** (`1 m 36 s`)
- **EF Core model consistency:** `dotnet ef migrations has-pending-model-changes --project apps/api/Taboor_Infrastructure --startup-project apps/api/Taboor_API --no-build` -> `No changes have been made to the model since the last migration.`
- **Frontend:** `TSC=0`, `ESLINT=0`, `VITEST=0` (`platform-dashboard`, `billing`, `support-tickets`, `auth-routing`, `app-sidebar`), `VITE=0` (`built in 2.21s`).

## 4. Remaining Limitations
- Full 53+ `PlatformDashboardTests` rerun was not re-executed end-to-end in this pass (only the 7 directly relevant R-01/reconciliation/reports tests ran; the prior 53/53 run covered the rest with no production changes since).
- Live hosted browser E2E (`taboorapi.runasp.net`) and Step 02 Tenant / Restricted-Admin live browser verification remain pending deployment and dedicated test accounts.
