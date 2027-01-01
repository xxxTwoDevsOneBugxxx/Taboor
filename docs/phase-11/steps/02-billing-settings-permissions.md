# 1. Step Title
Step 02 — Billing Settings & Permissions

# 2. Objective
Register granular `Platform.Billing.*` permissions and integrate Billing configuration (currency, tax, numbering, legal info, payment terms, grace period, retry interval, notification schedules, manual methods, and gateway toggles) into the existing Phase 10 `PlatformSettingsRegistry` infrastructure.

# 3. Implementation Status
`READY FOR REVIEW` *(Independent Audit Remediation — previously approved prior to Codex audit; awaiting independent re-review and owner re-approval)*

> **Review, Hardening & Audit Remediation Notes (2026-12-17):** `MaxPaymentRetryAttempts` set to nullable `null` (`PD-11`), generic settings updates blocked from switching to `Live` (`POST /api/platform/billing/settings/activate-live` blocked pending Step 06), `SetApplicationName("Taboor")` added for Data Protection (`S02-INFO-001` deferred pre-production gate), presence-only secret masking (`"••••••••"`), `BillingNotificationEventConfig` added (`S02-MED-002` deferred pre-Step 12 gate). **Codex Audit Remediation:** `S02-HIGH-001` (all 5 settings/gateway mutations + audit logs atomic via `saveChanges: false`), `S02-MED-001` (SQL Server-backed `SystemCacheVersions` + post-load revalidation for permissions & settings cache + fail-closed DB version checks), `S02-MED-003` (`BillingSqlExceptionClassifier` preserving connectivity/deadlock/programming errors), `S02-MED-004` (read-only `GET /api/platform/billing/gateways`; seeding moved to `BillingGatewayRegistryInitializer` in `DbInitializer`), `S02-INFO-002` (unverified Paymob capabilities conservatively `false`). Migration: `20261217122119_AddBillingFoundationAuditRemediationPhase11`.

# 4. Approved Business Requirements
- Initial currency: `EGP` (multi-currency-ready; no cross-currency summation without conversion).
- Customer-facing pricing is tax-inclusive; prepare configurable tax rates, tax breakdowns, tax snapshots, and business/invoice tax fields without assuming a specific legal rate (`PD-04`).
- Configurable settings: default currency, tax config, invoice/receipt/credit-note numbering, business legal info, billing contact info, payment terms, default grace period (3 days), retry interval (24h), notification schedules, manual payment methods, gateway configuration.
- Granular `Platform.Billing.*` permissions enforced server-side; sensitive overrides require mandatory reason + audit log; Billing excluded from `FeatureRegistry`.

# 5. Verified Existing Repository State
- `Permissions.cs` & `PermissionRegistry.cs` (`Taboor_Application/Common/Security/`) define `Platform.<Module>.<Action>` constants and metadata.
- `PlatformPermissionService.cs` caches permissions via `IMemoryCache` + SQL Server-backed `SystemCacheVersions` (`'platform-permissions'`) and grants all `PermissionRegistry.Default.AllKeys` to active `PlatformAdmin` role holders.
- `PlatformSettingsRegistry`, `IPlatformSettingsService`, `PlatformSettingsCache`, `PlatformSettingSections`, and `PlatformSettingEntries` (Phase 10) already provide section-based settings with validation, optimistic concurrency, caching, and audit logging.

# 6. Implemented Architecture (Authoritative — Synchronized Round 2)
- `Permissions.Billing` constants (`View`, `Collect`, `Refund`, `ManageInvoices`, `Override`, `ManageGateways`, `ManageSettings`, `Reconcile`, `Export`) registered in `Permissions.cs` and `PermissionRegistry.cs` with EN/AR descriptions.
- Dedicated strongly typed `BillingSettings`, `BillingNotificationEventConfig`, `PaymentGateway`, and `PaymentGatewayCredential` entities/tables (replacing the early `PlatformSettingsRegistry` proposal) with `DataProtectionBillingCredentialProtector` (`SetApplicationName("Taboor")`, purpose `"Taboor.Billing.PaymentGatewayCredentials.v1"`), presence-only masking (`"••••••••"`), and `MaxPaymentRetryAttempts = null` (`PD-11`).
- SQL Server-backed `SystemCacheVersions` (`'platform-permissions'` and `'billing-settings'`) with transactional `IncrementVersionAsync` + post-commit `InvalidateLocalCache()`, bounded 3-attempt fail-closed `503 ServiceUnavailable` contention handling, and `BillingSettingsService.GetAuthoritativeAsync` for sensitive financial operations.
- `BillingGatewayRegistryInitializer` called from `DbInitializer.InitializeAsync` with conservative `false` unverified Paymob capabilities (`R2-04`) and strictly read-only `GET /api/platform/billing/gateways`.

# 7. Required Database Changes
- Seed/register `Billing` setting section metadata or dedicated `BillingNumberSequence` / `PaymentGatewayConfig` tables if structured beyond key-value settings; EF migration only for actual new tables/columns.

# 8. Required Backend Changes
- Update `Permissions.cs` & `PermissionRegistry.cs`.
- Add `BillingPlatformSettings` + registry entries + FluentValidation rules.
- Add Queries/Commands for Billing settings & gateway metadata (masking all secret fields).

# 9. Required API Contracts
- `GET/PUT /api/platform/settings/sections/billing` (or dedicated `/api/platform/billing/settings` aligned with Step 13 UI).
- `GET /api/platform/permissions` automatically exposes new `Platform.Billing.*` permissions.

# 10. Required Frontend Changes
- Translation keys for `Permissions.Billing.*` and Billing settings labels (UI built in Step 13).

# 11. Permissions
- Proposed: `Platform.Billing.View`, `Platform.Billing.Collect`, `Platform.Billing.Refund`, `Platform.Billing.ManageInvoices`, `Platform.Billing.Override`, `Platform.Billing.ManageGateways`, `Platform.Billing.ManageSettings`, `Platform.Billing.Reconcile`, `Platform.Billing.Export`.

# 12. Validation Rules
- Grace period `>= 0`, retry interval `>= 1` hour, tax rate `0..100`, valid ISO 4217 currency, valid numbering prefixes/padding, non-empty reason on overrides.

# 13. State Transitions
- Settings updates increment section `Version` and `ConcurrencyStamp`, invalidating `PlatformSettingsCache` after DB commit.

# 14. Transaction Boundaries
- Atomic settings update + `AuditLog` write within single DB transaction; cache invalidation post-commit.

# 15. Concurrency Requirements
- Optimistic `ExpectedConcurrencyStamp` returning HTTP `409 Conflict` on stale updates.

# 16. Idempotency Requirements
- Settings PUT is idempotent per `ConcurrencyStamp`; sequence number generation (Step 03) uses transactional/atomic increments.

# 17. Security Requirements
- Never expose gateway API keys, HMAC secrets, or private credentials via settings GET responses, logs, or audit snapshots (`AuditLogService` redaction).

# 18. Localization Requirements
- EN/AR labels and descriptions in `PermissionResources(.ar).resx` and `PlatformSettingsResources(.ar).resx`.

# 19. Error Handling
- `AppException.Validation`, `AppException.Forbidden`, `AppException.Conflict`.

# 20. Edge Cases
- Tax rate changes must not retroactively mutate previously issued invoices.
- Disabling a manual payment method must not corrupt historical payment records.

# 21. Dependencies
- Step 01 (Architecture & Foundation).

# 22. Acceptance Criteria
- All `Platform.Billing.*` permissions enforced on backend; `BillingPlatformSettings` validated, cached, audited, and masked for secrets.

# 23. Automated Test Plan
- Unit tests for `BillingPlatformSettings` validation and `PermissionRegistry` uniqueness; integration tests for `403`/`409`/audit redaction.

# 24. Regression Test Plan
- `PlatformSettings` and `PlatformRoles` test suites.

# 25. Expected Affected Files
- `Taboor_Application/Common/Security/Permissions.cs` & `PermissionRegistry.cs`
- `Taboor_Application/Features/Settings/` (or `Features/Billing/Settings/`)
- `Taboor_Application/Resources/`

# 26. Explicitly Excluded Functionality
- Feature flags for Billing in `FeatureRegistry`; Tenant Panel billing permissions (`PD-07`).

# 27. Unresolved Decisions
- `PD-04`: Tax activation, legal rate, and statutory e-invoice requirements.
- `PD-08`: Final permission naming confirmation.

# 28. External Blockers
- Business/accounting confirmation on Egyptian VAT/tax configuration.

# 29. Implementation Checklist
- [ ] Add `Platform.Billing.*` permissions
- [ ] Implement `BillingPlatformSettings` in registry
- [ ] Add secret masking & audit redaction
- [ ] Write unit & integration tests

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Next Step:** Step 03 — Invoices & Receipts.
