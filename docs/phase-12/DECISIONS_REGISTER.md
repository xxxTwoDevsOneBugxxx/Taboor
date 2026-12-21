# Taboor — Phase 12: Decisions Register

## 1. Approved Owner Decisions (`2026-12-31`)

| Decision ID | Topic | Approved Decision | Status | Source Impact |
|---|---|---|---|---|
| `PD-12-01` | Dashboard Route | `/platform-dashboard` (pathless `_platformAdmin`, replaces `/plans`, preserves `/dashboard`) | `APPROVED` | `sidebarConfig.ts:132`, `index.tsx:17`, `login.tsx:37`, `_authenticated/route.tsx:38` |
| `PD-12-02` | Workspace Isolation | Strict binary workspace isolation (no switcher, no persistence, safe same-workspace `returnTo`) | `APPROVED` | `_authenticated/route.tsx:36-43`, `login.tsx` |
| `PD-12-03` | Dashboard Permission | Reuse existing `Platform.Dashboard.View` (entry gate only; per-widget backend auth) | `APPROVED` | `Permissions.cs:16`, `PermissionRegistry.cs:62-66` |
| `PD-12-04` | Billing Environment | Authorized Test Preview + strict Live/Test separation (`TEST MODE` badge; Live `Unavailable`, never `0`) | `APPROVED` | `GetBillingOverviewQuery.cs:45`, `BillingSettings` |

## 2. Step 01 Observations & Resolutions

| Observation | Status | Resolution |
|---|---|---|
| **A. Dashboard API Contracts** | `PROPOSED` (finalized) | Exact paths, query params, DTOs, error handling, pagination/caps, and data ownership finalized in `steps/01-architecture-dashboard-contracts.md` §2 & §5. |
| **B. Test Preview Audit** | `APPROVED` (fail-closed per section) | Uses `IAuditLogService.WriteViewIfAbsentAsync` (`IAuditLogService.cs:26-31`) with `HistoryEventKeys.DashboardTestPreviewAccessed`, non-sensitive metadata only, zero secrets logged. **Fail-closed:** Test Preview data is NOT returned unless audit persistence succeeds; on failure, only the Test Preview section returns `state: "Error"` while other Dashboard widgets keep working. |
| **C. Active Paid Subscriptions** | `VERIFIED IN SOURCE` / `APPROVED` | `TenantSubscriptionConfiguration.cs:134-137` (`UX_TenantSubscriptions_Tenant_ActiveOrTrialing`) enforces at most 1 row per tenant in `Active\|Trialing\|PastDue`. Dashboard query filters `!s.Tenant.IsDeleted && Status == Active && StartDate <= utcNow && EndDate > utcNow && AgreedPrice > 0m` (no `GroupBy().First()` heuristic; shared `GetCommercialReportQuery.cs:78` untouched). |
| **D. Net Collections** | `VERIFIED IN SOURCE` / `APPROVED` | Preserves Phase 11 formula `Net Collections = Gross Collections - Confirmed Refunds` (`GetBillingOverviewQuery.cs:79-139`). No automatic dispute deduction, no double-counting, no new engine. |
| **E. Multi-Currency Isolation** | `APPROVED` (mandatory rule) | Never aggregate `EGP` and `USD` without an approved exchange-rate source; always label currency; return separate per-currency figures instead of estimating conversions. |
| **First Login (AC #5)** | `RESOLVED` | Automatically routes each user to their sole authorized workspace default (`/platform-dashboard` or `/dashboard`). No manual selector or workspace switcher. |

## 3. Final Readiness Note

All Step 01 architecture observations are closed: **`PHASE 12 — STEP 01 ACCEPTED FOR OWNER SIGN-OFF`** | **`STEP 02 — NOT STARTED`**. Awaiting explicit owner authorization to begin **Step 02 — Login & Workspace Routing**.
