# 1. Step Title
Step 15 — Final Audit & Hardening

# 2. Objective
Execute a comprehensive end-to-end security, financial integrity, concurrency, lifecycle, migration safety, frontend quality, regression, and production-readiness audit before declaring Phase 11 complete.

# 3. Implementation Status
`NOT STARTED`

# 4. Approved Business Requirements
- Verify all Security, Financial Integrity, Concurrency/Recovery, Subscription Lifecycle, Migration Safety, Frontend Quality, Regression, and Production Readiness gates listed in `MASTER_SPECIFICATION.md` / Step 15.
- **Do not test unconfirmed provider features as if confirmed; do not claim production readiness while critical external blockers remain unresolved; never mark a test as passed without execution evidence.**
- **Mandatory Deferred Gates to Verify:** `S01-MED-002` (Step 10 refund-to-invoice provenance), `S02-MED-002` (Pre-Step 12 mandatory notification channel semantics), `S02-INFO-001` (Pre-production MonsterASP Data Protection key-ring storage, permissions, app-pool recycle continuity, multi-worker decryption, and backup/recovery with synthetic credentials), plus Step 03 follow-ups (annual sequence rollover clock test, MonsterASP PDF runtime verification, and `PD-04` legal/tax compliance).

# 5. Verified Existing Repository State
- Existing quality gates (`AGENTS.md` Section 12): `dotnet build Taboor.slnx`, `dotnet test Taboor.slnx` (incl. SQL Server LocalDB), `dotnet list Taboor.slnx package --vulnerable --include-transitive`, `dotnet ef migrations has-pending-model-changes`, `tsc --noEmit`, `eslint`, `vitest run --coverage`, `vite build`, `npm audit --omit=dev`.

# 6. Proposed Implementation Architecture
- Full-stack verification pass covering backend unit/SQL Server integration tests, frontend Vitest/MSW coverage, live browser verification (EN/LTR + AR/RTL across desktop/tablet/mobile viewports), and production-readiness checklist review.

# 7. Required Database Changes
- None (or only remediation indexes/constraints discovered during audit).

# 8. Required Backend Changes
- Any hardening fixes discovered during security, concurrency, or financial integrity testing.

# 9. Required API Contracts
- Verify all `/api/platform/billing/*` and `/api/webhooks/paymob` contracts return consistent `ApiResponse<T>` / RFC 7807 error envelopes.

# 10. Required Frontend Changes
- Fix any accessibility, keyboard navigation, RTL alignment, horizontal overflow, or localization issues found in live browser checks.

# 11. Permissions
- Audit every Billing endpoint for `[Authorize(Policy = Permissions.Billing.*)]` and negative `401`/`403` tests.

# 12. Validation Rules
- Audit all FluentValidation & Zod rules for boundary values, negative amounts, currency mismatches, and XSS/CSV formula injection.

# 13. State Transitions
- Audit all state machines (`Invoice`, `Payment`, `PaymentAttempt`, `Refund`, `Dispute`, `BillingScheduledJob`, `TenantSubscription`) for illegal transitions.

# 14. Transaction Boundaries
- Audit that no external gateway HTTP call holds a SQL transaction open, and all multi-entity financial updates are atomic.

# 15. Concurrency Requirements
- Stress-test duplicate webhooks, concurrent payment/manual collections, concurrent credit consumption, concurrent refunds, and `ConcurrencyStamp` `409` handling on SQL Server LocalDB.

# 16. Idempotency Requirements
- Verify duplicate webhook delivery, retry sweeps, and reconciliation re-runs produce zero duplicate financial effects.

# 17. Security Requirements
- Audit secret management, log/audit redaction, HMAC verification, Test/Live isolation, proof-attachment path traversal protection, and override reason enforcement.

# 18. Localization Requirements
- Audit EN/AR parity across Billing UI, validation errors, PDF invoices/receipts/credit notes, emails, and exports.

# 19. Error Handling
- Verify safe failure on gateway timeouts (`Unknown` state) without leaking stack traces or secrets.

# 20. Edge Cases
- Verify migration safety on pre-Phase-11 database snapshot (existing tenants/subscriptions valid, zero fabricated financial records, zero auto-charges).

# 21. Dependencies
- Steps 01–14.

# 22. Acceptance Criteria
- Zero test failures across backend & frontend suites, vulnerability scans clean, pending-model-changes clean, live EN/AR browser verification clean, and explicit documentation of any remaining external Paymob blockers.

# 23. Automated Test Plan
- Full Phase 11 backend & frontend test suites + coverage reports with exact numerators/denominators.

# 24. Regression Test Plan
- Full Phases 1–10 regression suites (`dotnet test Taboor.slnx` + `vitest run`).

# 25. Expected Affected Files
- `docs/phase-11/IMPLEMENTATION_PROGRESS.md` (final audit report & status update)
- Any targeted hardening fixes in `apps/api` or `apps/dashboard`.

# 26. Explicitly Excluded Functionality
- Deploying to production or migrating hosted DB without owner approval; implementing Tenant Panel or Phase 12.

# 27. Unresolved Decisions
- Verify all `PD-01`–`PD-10` items are resolved or explicitly documented as deferred.

# 28. External Blockers
- Production merchant onboarding, credential rotation, live domain/callbacks, and any unconfirmed Paymob recurring capabilities.

# 29. Implementation Checklist
- [ ] Complete security & financial integrity audit
- [ ] Run concurrency & migration-safety tests on SQL Server LocalDB
- [ ] Run live EN/LTR & AR/RTL browser verification
- [ ] Run all backend/frontend builds, tests, coverage, and vulnerability audits
- [ ] Document production readiness & remaining external blockers

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Coverage / Production Blockers / Owner Sign-Off**
