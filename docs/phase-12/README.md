# Taboor — Phase 12: Platform Dashboard Documentation

> **Status:** `PHASE 12 — R-01 RESOLVED AND READY FOR INDEPENDENT RE-AUDIT`
> **Branch:** `feature/platform-dashboard`
> **Primary Design Record:** [`../PHASE12_PLATFORM_DASHBOARD_DESIGN.md`](../PHASE12_PLATFORM_DASHBOARD_DESIGN.md)
> **Phase 11 Dependency:** `PHASE 11 — FINAL LOCAL ACCEPTANCE COMPLETE` *(external production release dependencies separate)*

## Document Map

| File | Purpose |
|---|---|
| [`MASTER_SPECIFICATION.md`](./MASTER_SPECIFICATION.md) | Consolidated architecture, approved decisions, module boundaries, and target API/UI stack. |
| [`BUSINESS_RULES.md`](./BUSINESS_RULES.md) | Routing, isolation, permission, financial separation, freshness, and activity rules. |
| [`DECISIONS_REGISTER.md`](./DECISIONS_REGISTER.md) | Approved owner decisions (`PD-12-01`–`PD-12-04`) and open technical review notes. |
| [`IMPLEMENTATION_PROGRESS.md`](./IMPLEMENTATION_PROGRESS.md) | Live 8-step tracker preserving all original Phase 12 steps (`0/8` coded). |
| [`METRIC_DEFINITIONS.md`](./METRIC_DEFINITIONS.md) | Verified source-of-truth formulas, entities, edge cases, and gaps for the 6 KPIs. |
| [`steps/01-architecture-dashboard-contracts.md`](./steps/01-architecture-dashboard-contracts.md) | Complete resolution of the 10 open architecture contracts & 3 review observations. |
| [`steps/02-login-workspace-routing.md`](./steps/02-login-workspace-routing.md) | Step 02 login landing, strict workspace isolation, safe `returnTo` validation, and `/platform-dashboard` placeholder. |
| [`steps/03-dashboard-backend-apis-metrics.md`](./steps/03-dashboard-backend-apis-metrics.md) | Step 03 backend APIs (`summary`, `actions`, `trends`, `activity`, `health`), fail-closed audit, metric formulas, and SQL Server tests. |
| [`steps/04-dashboard-frontend-summary-cards.md`](./steps/04-dashboard-frontend-summary-cards.md) | Step 04 frontend foundation, 6 Summary Cards, EN/AR locales, `TEST MODE` badge/banner, and Vitest tests. |
| [`steps/05-dashboard-operational-widgets.md`](./steps/05-dashboard-operational-widgets.md) | Step 05 operational widgets: Action Needed, Trends charts, Recent Activity, and Operational Health warnings. |
| [`steps/06-platform-dashboard-ui.md`](./steps/06-platform-dashboard-ui.md) | Step 06 complete responsive Platform Dashboard UI including Quick Actions and `S5-02`–`S5-05` polish. |
| [`steps/07-permissions-performance-hardening.md`](./steps/07-permissions-performance-hardening.md) | Step 07 permissions, cache key isolation, role invalidation, authoritative currencies, and MonsterASP-safe query gating. |
| [`steps/08-final-audit-responsive-verification.md`](./steps/08-final-audit-responsive-verification.md) | Step 08 final audit reconciliation, automated verification results, and remaining live E2E checklist. |
| [`FINAL_REMEDIATION_REPORT.md`](./FINAL_REMEDIATION_REPORT.md) | Final remediation matrix for independent audit findings `A`–`H`, exact files, test results, and Git state. |
| [`POST_CODEX_REMEDIATION_REPORT.md`](./POST_CODEX_REMEDIATION_REPORT.md) | Post-Codex blocker remediation (`B-01`, `B-02`, `S5-01`, `F-04`, `P12`, `A-01a`), verification, and handover. |
| [`S5-01_COMPLETE_REMEDIATION_REPORT.md`](./S5-01_COMPLETE_REMEDIATION_REPORT.md) | Complete S5-01a/b/c drill-through remediation & O-01 Health card alignment. |
| [`R01_FINAL_ATOMIC_ISOLATION_REMEDIATION_REPORT.md`](./R01_FINAL_ATOMIC_ISOLATION_REMEDIATION_REPORT.md) | Final R-01 atomic environment snapshot verification, deterministic barrier tests, and zero-write proof. |

## Approved Decisions Summary (`2026-12-31`)

| Decision ID | Decision | Status |
|---|---|---|
| `PD-12-01` | Route `/platform-dashboard` (pathless `_platformAdmin`, replaces `/plans`, preserves Tenant `/dashboard`) | `APPROVED` |
| `PD-12-02` | Strict binary workspace isolation (no switcher, no persistence, safe same-workspace `returnTo`) | `APPROVED` |
| `PD-12-03` | Reuse existing `Platform.Dashboard.View` (entry gate only; independent per-widget auth) | `APPROVED` |
| `PD-12-04` | Authorized Test Preview + strict Live/Test separation (`TEST MODE` badge; Live `Unavailable`, never `0`) | `APPROVED` |

## Mandatory Reading Order

1. `AGENTS.md`
2. `docs/PHASE12_PLATFORM_DASHBOARD_DESIGN.md`
3. `docs/phase-12/README.md`
4. `docs/phase-12/DECISIONS_REGISTER.md`
5. `docs/phase-12/METRIC_DEFINITIONS.md`
6. `docs/phase-12/steps/01-architecture-dashboard-contracts.md`
