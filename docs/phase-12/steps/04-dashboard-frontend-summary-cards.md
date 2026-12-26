# Taboor — Phase 12 / Step 04: Dashboard Frontend Foundation & Summary Cards

> **Status:** `COMPLETE (LOCAL)`  
> **Branch:** `feature/platform-dashboard`  
> **Scope:** `/platform-dashboard` foundation replacing Step 02 placeholder, 6 real-API Summary Cards, strict Live/Test & multi-currency UI, `TEST MODE` badge/banner, EN/AR RTL/LTR localization, and component tests.  
> **Out of Scope (deferred to Steps 05+):** Action Needed, Trends charts, Recent Activity, System Health warnings.

## 1. Files Created / Modified

- Created `apps/dashboard/src/locales/en/platformDashboard.json`
- Created `apps/dashboard/src/locales/ar/platformDashboard.json`
- Updated `apps/dashboard/src/lib/i18n/resources.ts`
- Created `apps/dashboard/src/feature/platform-dashboard/platform-dashboard-types.ts`
- Created `apps/dashboard/src/feature/platform-dashboard/api/platform-dashboard-api.ts`
- Created `apps/dashboard/src/feature/platform-dashboard/hooks/use-platform-dashboard.ts`
- Created `apps/dashboard/src/feature/platform-dashboard/components/DashboardSummaryCards.tsx`
- Created `apps/dashboard/src/feature/platform-dashboard/components/PlatformDashboardPage.tsx`
- Updated `apps/dashboard/src/routes/_authenticated/_platformAdmin/platform-dashboard.tsx`
- Created `apps/dashboard/src/feature/platform-dashboard/__tests__/dashboard-summary-cards.test.tsx`

## 2. Six Summary Cards Implemented

1. **Active Tenants** (`Platform.Tenants.View`, stock `Current`)
2. **Active Paid Subscriptions** (`Platform.Subscriptions.View`, stock `Current`)
3. **Active Trials** (`Platform.Subscriptions.View`, stock `Current`)
4. **Monthly Recurring Contracted Value (MRCV)** (`Platform.Reports.ViewCommercial`, stock `Current`, separate ISO-4217 currency entries)
5. **Net Collections** (`Platform.Billing.View`, flow `Selected period`, selected currency)
6. **Outstanding Balance** (`Platform.Billing.View`, stock `Current`, selected currency)

## 3. Verification Results

- `npx tsc --noEmit` — Exit `0`
- Scoped `npx eslint` — Exit `0` (`0` errors, `0` warnings)
- `npx vitest run src/feature/platform-dashboard/__tests__/dashboard-summary-cards.test.tsx src/lib/__tests__/auth-routing.test.ts src/components/layout/__tests__/app-sidebar.test.tsx` — Exit `0` (`3` files, `27/27` tests passed)
- `npx vite build` — Exit `0` (`built in 2.33s`)
- Live browser against `/api/platform/dashboard/summary`: **NOT VERIFIED** (hosted API `taboorapi.runasp.net` does not yet have Step 03 deployed; local API not started against remote hosted DB).
