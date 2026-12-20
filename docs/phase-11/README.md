# Taboor (طابور) — Phase 11: Billing & Payments Documentation

> **Status:** `POST-ACCEPTANCE HARDENING COMPLETE` *(local verification complete; external production release dependencies pending)*  
> **Target Branch:** `feature/billing-system` (branched from `development`)  
> **Latest Verified EF Core Migration:** `20261230165831_AddDataProtectionKeysTable`  
> **Scope:** Platform Admin Billing UI + Supporting Backend Financial Infrastructure (Tenant Panel billing UI, public checkout, and Phase 12 Platform Dashboard are explicitly excluded).

---

## 1. Purpose of This Directory

This directory (`docs/phase-11/`) is the authoritative, durable specification for **Phase 11 — Billing & Payments** of the **Taboor** multi-tenant SaaS platform. It preserves all approved product decisions, architectural constraints, verified repository facts, unresolved questions (`PENDING DECISION`), and provider blockers (`PENDING PROVIDER CONFIRMATION`) so that future implementation sessions can execute incrementally without losing context or silently altering approved rules.

**Phase 11 concerns payments made by tenant businesses to Taboor for SaaS platform access.** It does **not** cover payments between customers and tenant businesses.

---

## 2. Document Map

| File | Purpose |
|---|---|
| [`MASTER_SPECIFICATION.md`](./MASTER_SPECIFICATION.md) | Complete product context, verified baseline, tech stack, Phase 11 included/excluded scope, future customer journeys, and end-to-end architectural blueprint. |
| [`BUSINESS_RULES.md`](./BUSINESS_RULES.md) | Authoritative catalog of billing, currency, tax, invoicing, payment, manual collection, trial, renewal, upgrade/downgrade, refund, credit, dispute, and access rules. |
| [`DECISIONS_REGISTER.md`](./DECISIONS_REGISTER.md) | Complete register of all approved product/architectural decisions plus all `PENDING DECISION` and `PENDING PROVIDER CONFIRMATION` items. |
| [`IMPLEMENTATION_PROGRESS.md`](./IMPLEMENTATION_PROGRESS.md) | Live 15-step status tracker (`NOT STARTED` / `IN PROGRESS` / `BLOCKED` / `READY FOR REVIEW` / `COMPLETED`) and session handover log. |
| [`PAYMOB_INTEGRATION_NOTES.md`](./PAYMOB_INTEGRATION_NOTES.md) | Verified Paymob test configuration metadata, callback URLs, secret-management rules, calendar-billing discrepancy, and pending provider confirmations. |
| [`INDEPENDENT_AUDIT_REMEDIATION.md`](./INDEPENDENT_AUDIT_REMEDIATION.md) | Independent Codex audit findings register (`S01-*`, `S02-*`), verification evidence, and mandatory deferred acceptance gates. |
| [`steps/01`–`15-*.md`](./steps/) | 15 self-contained, 30-section implementation specifications ordered sequentially. |

---

## 3. Mandatory Reading Order for Future AI Sessions

Before implementing any Phase 11 step, every future coding agent or developer **MUST**:

1. Read `AGENTS.md` at the repository root (and follow its strict VSA + CQRS, `IApplicationDbContext`, `private set;`, `AppException`, CPM, and no-autonomous-commit rules).
2. Read this `docs/phase-11/README.md`.
3. Read `docs/phase-11/MASTER_SPECIFICATION.md`.
4. Read `docs/phase-11/BUSINESS_RULES.md`.
5. Read `docs/phase-11/DECISIONS_REGISTER.md`.
6. Read `docs/phase-11/IMPLEMENTATION_PROGRESS.md`.
7. Read the specific `docs/phase-11/steps/<NN>-*.md` file for the authorized step.
8. Inspect the current repository state (do not rely on stale assumptions).
9. Identify unresolved blockers (`PENDING DECISION` / `PENDING PROVIDER CONFIRMATION`) before coding.
10. Implement **only** the explicitly authorized step scope.

After every implementation session, update `IMPLEMENTATION_PROGRESS.md`, the relevant step file, and `DECISIONS_REGISTER.md` (if any new decisions were approved) with changed files, migrations, API/UI changes, test results, known bugs, remaining work, and the recommended next step.

### Mandatory Session Report Format (Permanent Owner Preference)

All Phase 11 implementation, review, and correction session reports **MUST** be returned:
- Inside **ONE SINGLE fenced Markdown code block** using `markdown` as the language.
- Entirely copyable with one Copy button (no splitting across multiple code blocks, no important details outside the code block, and **no nested triple-backtick code fences** inside the report).
- Using Markdown headings, tables, lists, and inline code only, with complete technical details and zero confidential credentials or secrets.

---

## 4. Implementation Steps Index

| Step | Title | Document | Status |
|---|---|---|---|
| 01 | Architecture & Foundation | [`01-architecture-foundation.md`](./steps/01-architecture-foundation.md) | `IMPLEMENTED & TESTED` *(Independently reviewed)* |
| 02 | Billing Settings & Permissions | [`02-billing-settings-permissions.md`](./steps/02-billing-settings-permissions.md) | `IMPLEMENTED & TESTED` *(Independently reviewed; `S02-MED-002` / `S02-INFO-001` external pending)* |
| 03 | Invoices & Receipts | [`03-invoices-receipts.md`](./steps/03-invoices-receipts.md) | `IMPLEMENTED & TESTED` *(Independently reviewed; `PD-04` tax compliance pending)* |
| 04 | Payment Engine | [`04-payment-engine.md`](./steps/04-payment-engine.md) | `IMPLEMENTED & TESTED` *(Independently reviewed; `P11-01`/`P11-02` hardened)* |
| 05 | Manual Billing | [`05-manual-billing.md`](./steps/05-manual-billing.md) | `IMPLEMENTED & TESTED` *(Independently reviewed; cross-env idempotency fixed)* |
| 06 | Paymob Integration | [`06-paymob-integration.md`](./steps/06-paymob-integration.md) | `IMPLEMENTED & TESTED` *(Sandbox E2E verified; Live/refunds/MIT external pending)* |
| 07 | Payment Methods | [`07-payment-methods.md`](./steps/07-payment-methods.md) | `IMPLEMENTED & TESTED` *(Tokenization/saved-card external pending)* |
| 08 | Subscription Billing Lifecycle | [`08-subscription-billing-lifecycle.md`](./steps/08-subscription-billing-lifecycle.md) | `IMPLEMENTED & TESTED` *(Independently reviewed; auto-charge external pending)* |
| 09 | Subscription Changes | [`09-subscription-changes.md`](./steps/09-subscription-changes.md) | `IMPLEMENTED & TESTED` *(Independently reviewed)* |
| 10 | Refunds & Account Credits | [`10-refunds-account-credits.md`](./steps/10-refunds-account-credits.md) | `IMPLEMENTED & TESTED` *(Batch 01 verified; Paymob refunds disabled)* |
| 11 | Disputes & Reconciliation | [`11-disputes-reconciliation.md`](./steps/11-disputes-reconciliation.md) | `IMPLEMENTED & TESTED` *(Batch 02 & `P11-01` verified)* |
| 12 | Automation & Notifications | [`12-automation-notifications.md`](./steps/12-automation-notifications.md) | `IMPLEMENTED & TESTED` *(`PD-13` null retry guard; `S02-MED-002` pending)* |
| 13 | Platform Admin UI | [`13-platform-admin-ui.md`](./steps/13-platform-admin-ui.md) | `IMPLEMENTED & TESTED` *(Vitest + tsc + eslint verified)* |
| 14 | Billing Dashboard & Reports | [`14-billing-dashboard-reports.md`](./steps/14-billing-dashboard-reports.md) | `IMPLEMENTED & TESTED` *(Batch 04 verified)* |
| 15 | Final Audit & Hardening | [`15-final-audit-hardening.md`](./steps/15-final-audit-hardening.md) | `POST-ACCEPTANCE HARDENING COMPLETE` *(Production release external pending)* |
