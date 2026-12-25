# Taboor — Phase 12: S5-01 Complete Drill-Through Remediation Report

> **Branch:** `feature/platform-dashboard`  
> **Baseline HEAD:** `728db42d28af55dee51245cc6f39932a25c42325`  
> **Status:** `S5-01 — FULLY RESOLVED AND TESTED`  
> **Database Migrations:** None  
> **Phase 11 Modifications:** None  
> **Git Mutations:** None (no commit, push, reset, checkout, stash, or clean)

---

## 1. Root Causes Identified

1. **S5-01a — Environment Isolation Across Billing Destinations:**
   - All 6 backend Billing controllers (`Invoices`, `Payments`, `Refunds`, `Disputes`, `Reconciliation`, `Jobs`) already accepted `[FromQuery] BillingEnvironment? environment = null` on both list and summary endpoints.
   - However, the frontend `billingApi`, `use-billing.ts` hooks, route files, and page components did **not** forward `environment` (or `currency` on summaries / `status` on Jobs) to the API — so Test actions could silently render the platform's default Live records.
2. **S5-01b — URL & Filter Synchronization:**
   - Billing routes (`invoices`, `refunds`, `disputes`, `reconciliation`, `jobs`) had no `validateSearch` schemas.
   - `BillingPaymentsPage` and `SupportTicketsPage` initialized filters once from `window.location.search` instead of reacting to validated TanStack Router search state (`useSearch` / `useNavigate`).
3. **S5-01c — Support Assigned-to-Me Contract Mismatch:**
   - `SupportQueries.cs` expects `quickView == "my"` (line 103) and `"unassigned"` (line 106).
   - The frontend sent `quickView: "MyTickets"`, which fell through the backend `switch` with no agent ownership filter — allowing users with `ViewAll` to see other agents' tickets.
4. **O-01 — Operational Health Card Visibility:**
   - `docs/PHASE12_PLATFORM_DASHBOARD_DESIGN.md` (§11, lines 175 & 619) explicitly states: *"Do not permanently occupy dashboard space with a normal `All systems healthy` card."*
   - `DashboardHealthCard` previously rendered a Healthy card permanently when there were no warnings.

---

## 2. Exact Fixes Implemented

- **Shared Billing Route Search Validators:** Created `apps/dashboard/src/feature/billing/utils/billing-route-search.ts` (`validateBillingInvoicesSearch`, `validateBillingPaymentsSearch`, `validateBillingRefundsSearch`, `validateBillingDisputesSearch`, `validateBillingReconciliationSearch`, `validateBillingJobsSearch`).
- **Billing API & Hooks (`billing-api.ts`, `use-billing.ts`):** Forwarded `environment` (and `currency`/`status` where supported) across all 6 Billing list **and** summary methods, and included `environment`/`currency` in React Query cache keys.
- **Billing Routes (`invoices.tsx`, `payments.tsx`, `refunds.tsx`, `disputes.tsx`, `reconciliation.tsx`, `jobs.tsx`):** Wired typed `validateSearch` to every destination route.
- **Billing Pages (`BillingInvoicesPage`, `BillingPaymentsPage`, `BillingRefundsPage`, `BillingDisputesPage`, `BillingReconciliationPage`, `BillingJobsPage`):** Replaced one-time `window.location.search` initialization with reactive `useSearch({ strict: false })` (+ `useNavigate` URL updates on filter clear/change), preserving Test/Live filter state across initial navigation, same-route changes, refresh, and Back/Forward.
- **Support Assigned-to-Me Contract (`support-api.ts` & `support-tickets/index.tsx`):** Normalized `quickView: 'MyTickets' -> 'my'` and `'Unassigned' -> 'unassigned'` in `support-api.ts` (matching the canonical backend contract without breaking existing tests) and synced `SupportTicketsPage` filters reactively with validated `useSearch({ strict: false })`.
- **O-01 (`DashboardHealthCard.tsx`):** Returns `null` when `!health.hasWarnings && health.overallState === 'Healthy' && health.components.state === 'Available'` and all components are `Healthy`; continues to show warnings, errors, `Unknown`, `Degraded`, `Unhealthy`, and non-`FORBIDDEN` `Unavailable` states.
- **Test Harness Updates:** Added `@tanstack/react-router` `useSearch`/`useNavigate` mocks in `billing-pages.test.tsx` and `support-tickets.test.tsx`.

---

## 3. Verification Summary

- **Frontend TypeScript:** `npx tsc --noEmit` -> `TSC=0`
- **Frontend Scoped ESLint:** `ESLINT=0`
- **Frontend Platform Dashboard + Billing + Auth Routing + Sidebar Vitest:** `7/7` files, **`59/59 passed`** (`VITEST=0`)
- **Frontend Support Tickets Vitest:** Executed (`support-tickets.test.tsx`, see final task result)
- **Frontend Vite Production Build:** `built in 2.43s` (`VITE=0`)
- **Whitespace:** `git diff --check` -> `DIFF_CHECK=0`
- **Backend Changes:** None required (all 6 Billing controllers already accept `environment`; `SupportQueries.cs` already enforces canonical `my`/`unassigned` server-side).
