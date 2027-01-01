# Taboor — Phase 11: Independent Audit Remediation Register (Steps 01 & 02)

> **Audit Source:** Independent read-only source code audit by Codex  
> **Scope:** Phase 11 Steps 01 & 02 (preserving Step 03 and Steps 04–15)  
> **Remediation Branch:** `feature/billing-system`  
> **Baseline Commit:** `8968ce23914117a86eb0afeb6c17a0b8634bca02`  
> **Remediation Migration:** `20261217122119_AddBillingFoundationAuditRemediationPhase11`  
> **Overall Remediation Status:** `STEPS 01 & 02 — READY FOR INDEPENDENT RE-REVIEW`

---

## 1. Finding-by-Finding Register

| Finding ID | Original Severity | Verification Result | Status | Root Cause | Correction or Deferral |
|---|---|---|---|---|---|
| `S01-MED-001` | Medium | `CONFIRMED` | `CORRECTED — AWAITING INDEPENDENT REVIEW` | `BillingMoney.RequirePositive` checked `amount <= 0m` before `Round(amount)` (`0.001m` passed and rounded to `0.00m`); `BillingPaymentAttempts` lacked a `[Amount] > 0` check constraint. | Updated `BillingMoney.RequirePositive` to round first (`MidpointRounding.AwayFromZero`) then validate `rounded > 0m`; added `CK_BillingPaymentAttempts_PositiveAmount` (`[Amount] > 0`). |
| `S01-MED-002` | Medium | `CONFIRMED` | `DEFERRED — MANDATORY ACCEPTANCE GATE` (Step 10) | `BillingRefund` foreign keys enforce tenant/environment/currency compatibility but not that the payment funded the selected invoice. (Step 03 credit notes already verify allocation evidence.) | Deferred to **Step 10 — Refunds & Account Credits**. No refund write path may be enabled until original payment-to-invoice allocation provenance and aggregate refund limits are enforced. |
| `S02-HIGH-001` | High | `CONFIRMED` | `CORRECTED — AWAITING INDEPENDENT REVIEW` | `UpdateBillingSettingsCommandHandler`, `UpdatePaymentGatewayConfigurationCommandHandler`, `TogglePaymentGatewayCommandHandler`, `UpdatePaymentGatewayCredentialsCommandHandler`, and `SetDefaultPaymentGatewayCommandHandler` committed DB changes before `auditLogService.WriteAsync(..., saveChanges: true)`. | Converted all 5 handlers to transactional `IAuditLogService.WriteAsync(..., saveChanges: false, ct)` before `SaveChangesAsync`/`tx.CommitAsync`; settings cache invalidates only after commit. |
| `S02-MED-001` | Medium | `CONFIRMED` | `CORRECTED — AWAITING INDEPENDENT REVIEW` | `PlatformPermissionService` and `BillingSettingsService` used process-local `ConditionalWeakTable<IMemoryCache, CacheVersionBox>` counters without cross-worker synchronization or post-load DB version revalidation. | Added `SystemCacheVersion` (`SystemCacheVersions` SQL Server table, `CK_SystemCacheVersions_PositiveVersion`), atomic `ExecuteUpdate` version bumps, post-load DB version revalidation preventing obsolete in-flight cache population, and fail-closed DB version reads. |
| `S02-MED-002` | Medium | `CONFIRMED` | `DEFERRED — MANDATORY ACCEPTANCE GATE` (Pre-Step 12) | `BillingNotificationEventConfig.UpdateChannels` allows a mandatory notification event to be saved with `(null, null, null)` or all-false/null channels, and mandatory/default channel policies await owner approval. | Deferred until **before Step 12 — Automation & Notifications**. Null channels must not be treated as enabled; notification delivery remains unimplemented until catalog, defaults, and mandatory-channel invariants are approved. |
| `S02-MED-003` | Medium | `CONFIRMED` | `CORRECTED — AWAITING INDEPENDENT REVIEW` | `SetDefaultPaymentGatewayCommandHandler` caught `DbUpdateException or DbException or InvalidOperationException` as `409 Conflict`; `TogglePaymentGatewayCommandHandler` caught `DbException` as `409 Conflict`. | Introduced `BillingSqlExceptionClassifier` (`SqlException` 2601/2627 + constraint name / SQLite unique check) and limited `409` translation to `DbUpdateConcurrencyException` and recognized `UX_PaymentGateways_Environment_Default` conflicts. Connectivity/deadlock/programming errors propagate cleanly. |
| `S02-MED-004` | Medium | `CONFIRMED` | `CORRECTED — AWAITING INDEPENDENT REVIEW` | `GetPaymentGatewaysQueryHandler` executed `EnsureDefaultRegistrySeededAsync` during GET and swallowed all `DbUpdateException` errors. | Moved seeding to `BillingGatewayRegistryInitializer.EnsureInitializedAsync` invoked from `DbInitializer.InitializeAsync`; `GET /api/platform/billing/gateways` is strictly read-only and throws if registry is uninitialized. |
| `S02-LOW-001` | Low | `CONFIRMED` | `CORRECTED — AWAITING INDEPENDENT REVIEW` | `docs/phase-11/README.md` step index table listed Steps 01–03 as `NOT STARTED` while header/progress tracker differed. | Synchronized `docs/phase-11/README.md`, `IMPLEMENTATION_PROGRESS.md`, and step files; Steps 01–02 set to `READY FOR REVIEW` (awaiting Codex re-review and owner approval); Step 03 remains `READY FOR REVIEW`. |
| `S02-INFO-001` | Informational | `CONFIRMED` (Operational Gate) | `DEFERRED — MANDATORY ACCEPTANCE GATE` (Pre-Production) | Data Protection key-ring storage, filesystem permissions, IIS worker sharing, app-pool recycling, and backup/recovery require hosted MonsterASP verification. | Deferred as a **Mandatory Production Release Gate** before Live billing activation. Preserved `SetApplicationName("Taboor")` and purpose `"Taboor.Billing.PaymentGatewayCredentials.v1"`. |
| `S02-INFO-002` | Informational | `CONFIRMED` | `CORRECTED — AWAITING INDEPENDENT REVIEW` | `GetPaymentGatewaysQueryHandler` seeded Paymob Test/Live with `supportsCheckout: true`, `supportsTokenization: true`, `supportsSavedCardCharge: true`, etc., despite unconfirmed Paymob recurring/tokenization support. | `BillingGatewayRegistryInitializer` seeds all unverified capability flags conservatively as `false` (meaning not yet verified/enabled in Taboor Step 06) and preserves existing merchant config/credentials. |

---

## 2. Permission & Settings Cache Consistency Contract
- **Permission Reads (`PlatformPermissionService`):** Every `GetEffectivePermissionsAsync` call performs 1 indexed PK read on `SystemCacheVersions` (`CacheKey = 'platform-permissions'`). On cache hit, zero role/claim graph queries run. On cache miss, `LoadFromDatabaseAsync` runs and revalidates the DB version before caching; if a concurrent revocation committed mid-read, the stale snapshot is discarded and reloaded. If DB version verification fails, the call fails closed (exception propagates).
- **Billing Settings (`BillingSettingsService`):** Sensitive financial operations (`UpdateBillingSettings`, `ActivateLiveBillingEnvironment`, `BillingDocumentNumberAllocator`, `IssueInvoice`, `CreateDraftInvoice`) call `GetAuthoritativeAsync` (direct DB read, bypassing `IMemoryCache`). Display reads (`GetCurrentAsync`) use `SystemCacheVersions` (`CacheKey = 'billing-settings'`) with post-load revalidation.
- **Boundary Note:** Multi-worker behavior is verified in integration tests via two independent `IMemoryCache` instances sharing SQL Server LocalDB; actual multi-worker IIS hosting on MonsterASP remains a deployment-time verification item.

---

## 3. Mandatory Future Acceptance Gates (Deferred Findings)
1. **`S01-MED-002` (Step 10):** Enforce refund-to-invoice allocation provenance, multi-invoice refund rules, aggregate collection limits, and cross-tenant/env/currency/unrelated-invoice tests before enabling any refund write path.
2. **`S02-MED-002` (Pre-Step 12):** Complete owner review of the 19-event notification catalog, approve mandatory vs. optional events and defaults, define nullable channel semantics, enforce >=1 active channel on mandatory events, and add domain/validator/persistence/delivery tests before enabling notification delivery.
3. **`S02-INFO-001` (Pre-Production):** Verify MonsterASP Data Protection key-ring path outside disposable deploy folders, permissions, app-pool recycle continuity, multi-worker decryption, and backup/recovery with synthetic credentials before enabling Live billing.

---

## 4. Round 2 Re-Audit Remediation (`STEPS 01 & 02 — ROUND 2 READY FOR INDEPENDENT RE-REVIEW`)

> **Round 2 Migration:** `20261217132402_AddBillingFoundationAuditRemediationRound2Phase11`  
> **Re-Audit Scope:** `RA-HIGH-001`, `RA-MED-001`, `RA-MED-002`, `RA-LOW-001`, `S02-INFO-002` (existing rows), `R2-05..R2-11`

| Finding / Work Item | Severity | Root Cause | Round 2 Correction | Status |
|---|---|---|---|---|
| `RA-HIGH-001` (`R2-01`) | High | Permission handlers committed DB/Identity changes before calling `InvalidateAll()`, allowing a committed revocation without version increment. | Replaced `InvalidateAll()` with transactional `IncrementVersionAsync` inside the active transaction + post-commit `InvalidateLocalCache()` across all 13 Role/User handlers + `DbInitializer`; deterministically seeded `SystemCacheVersions` in migration. | `CORRECTED — AWAITING INDEPENDENT REVIEW` |
| `RA-MED-001` (`R2-02`) | Medium | `PlatformPermissionService.GetEffectivePermissionsAsync` fell back to unvalidated `LoadFromDatabaseAsync` after 3 contended retries. | Removed unvalidated fallback; after 3 failed version validations, fails closed with `AppException.ServiceUnavailable` (`503`, `AUTH_STATE_CONTENTION`). | `CORRECTED — AWAITING INDEPENDENT REVIEW` |
| `RA-MED-002` (`R2-03`) | Medium | `UpdateBillingSettingsCommandHandler` committed before `InvalidateCache()`, and `GetCurrentAsync` returned obsolete snapshots on mismatch. | Made `UpdateBillingSettingsCommandHandler` increment `SystemCacheVersions` atomically inside `tx` (`IncrementVersionAsync`) + post-commit `InvalidateLocalCache()`; `GetCurrentAsync` retries up to 3 times then fails closed (`503`, `BILLING_SETTINGS_CONTENTION`). | `CORRECTED — AWAITING INDEPENDENT REVIEW` |
| `S02-INFO-002` (`R2-04`) | Informational | Round 1 fixed new Paymob rows only; pre-existing `paymob` rows could still carry `true` unverified capability flags. | Round 2 migration `20261217132402_AddBillingFoundationAuditRemediationRound2Phase11` resets all 7 unverified `paymob` capability flags to `0` while preserving merchant config, credentials, and enabled/default state. | `CORRECTED — AWAITING INDEPENDENT REVIEW` |
| `R2-05` & `R2-06` | Blocker | No automated populated Step 03 upgrade test or legacy invalid `BillingPaymentAttempts` preflight before `CK_BillingPaymentAttempts_PositiveAmount`. | Added `BillingMigrationPreflight.EnsureSafeToMigrateAsync` before `MigrateAsync()` + SQL Server LocalDB populated-upgrade & invalid-attempt preflight integration tests (`BillingAuditRound2Tests`). | `CORRECTED — AWAITING INDEPENDENT REVIEW` |
| `R2-07..R2-09` | Required | Missing SQL-interceptor audit insert failure test, real SQL error-number tests (`2601`/`547`), concurrent gateway init, and SQL write-observation GET test. | Added `AuditInsertFailureInterceptor`, real SQL `2601`/`547` tests, 2-worker gateway init race test, and `SqlWriteObserverInterceptor` read-only GET test in `BillingAuditRound2Tests`. | `CORRECTED — AWAITING INDEPENDENT REVIEW` |
| `RA-LOW-001` (`R2-11`) | Low | `steps/02-billing-settings-permissions.md` still referenced `PlatformSettingsRegistry`/`_cacheVersion`, and `MASTER_SPECIFICATION.md`/`BUSINESS_RULES.md` lacked Round 2 consistency rules. | Synchronized `steps/02`, `MASTER_SPECIFICATION.md`, `BUSINESS_RULES.md`, `README.md`, and `IMPLEMENTATION_PROGRESS.md`. | `CORRECTED — AWAITING INDEPENDENT REVIEW` |

---

## 5. Complete Data Protection Production Release Gate (`S02-INFO-001` / `R2-10`)

> **Status:** `DEFERRED — MANDATORY PRODUCTION RELEASE GATE` (MonsterASP deployment is out of scope for this remediation).  
> **Cryptographic Configuration Preserved:** `SetApplicationName("Taboor")` and purpose `"Taboor.Billing.PaymentGatewayCredentials.v1"`.

| Requirement | Verification Procedure | Expected Result | Evidence Required | Release Blocking |
|---|---|---|---|---|
| Durable key-ring path outside disposable deploy folder | Inspect IIS / MonsterASP hosting config & `PersistKeysToFileSystem` path | Keys stored outside `wwwroot`/WebDeploy wipe directory | Hosting config & directory listing | Yes |
| Filesystem ACL & key protection at rest | Inspect NTFS permissions on key directory | Least-privilege IIS app-pool identity R/W only | ACL output | Yes |
| Multi-worker shared key availability & decryption | Decrypt synthetic credential across independent IIS workers | Both workers decrypt identical synthetic payload | Multi-worker staging log | Yes |
| App-pool recycle, restart, deploy & rollback continuity | Recycle app pool, redeploy build, and roll back build | Auth cookies, antiforgery tokens, and gateway credentials remain valid | Synthetic round-trip log | Yes |
| Key rotation & retention | Rotate key in staging while keeping prior key non-revoked | Existing encrypted credentials remain decryptable | Key-ring XML metadata check | Yes |
| Backup & recovery | Back up key ring, restore to clean folder, decrypt synthetic data | Restored key ring decrypts synthetic credential cleanly | Recovery drill log | Yes |
| Failure behavior when key storage is unavailable | Simulate missing/inaccessible key directory in staging | Readiness fails safely without accepting operational Live credentials or leaking secrets | Safe diagnostic log | Yes |
