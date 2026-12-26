# Taboor — Phase 12 / Step 07: Permissions & Performance Hardening

> **Status:** `COMPLETE (LOCAL)`  
> **Branch:** `feature/platform-dashboard`  
> **Scope:** Permission-scoped React Query cache keys + role mutation invalidation (`F-04`), authoritative Billing Settings currencies (`F-01`), Test Preview `interactionId` regeneration on period/currency change (`F-02`), permission-gated query enabling (MonsterASP-safe), and cache isolation regression tests.

## 1. Files Created / Modified

- Updated `apps/dashboard/src/feature/platform-dashboard/hooks/use-platform-dashboard.ts` (`computePermissionScopeKey`, `buildDashboardQueryKey`, `useDashboardBillingSettings`)
- Updated `apps/dashboard/src/feature/roles/hooks/use-roles.ts` (invalidates `['platform-dashboard']` on role activate/deactivate/permissions update)
- Updated `apps/dashboard/src/feature/platform-dashboard/components/PlatformDashboardPage.tsx` (`F-01`, `F-02`, permission-gated `enabled` flags for Actions/Trends/Activity/Health)
- Created `apps/dashboard/src/feature/platform-dashboard/__tests__/dashboard-hardening.test.ts`

## 2. Verification Results

- `npx tsc --noEmit` — Exit `0`
- `npx eslint src/feature/platform-dashboard/ src/feature/roles/hooks/use-roles.ts` — Exit `0` (`0` errors, `0` warnings)
- `npx vitest run src/feature/platform-dashboard/ src/lib/__tests__/auth-routing.test.ts src/components/layout/__tests__/app-sidebar.test.tsx` — Exit `0` (`6` files, `44/44` tests passed)
- Updated `useUpdateUserRoles` in `use-users.ts` to invalidate `my-platform-permissions` and `platform-dashboard` (`F-04`).
- Forwarded `AbortSignal` through `billingApi.getSettings(signal)` in `useDashboardBillingSettings`.
- `npx vite build` — Exit `0`
