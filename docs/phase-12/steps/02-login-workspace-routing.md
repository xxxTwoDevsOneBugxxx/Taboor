# Taboor — Phase 12 / Step 02: Login & Workspace Routing

> **Status:** `COMPLETE`  
> **Branch:** `feature/platform-dashboard`  
> **Scope:** Login landing, strict binary workspace isolation, safe `returnTo` validation, and `/platform-dashboard` authorized placeholder only.  
> **Out of Scope (deferred to Steps 03–08):** Dashboard KPIs, backend aggregation APIs, Action Needed, Trends, Recent Activity, full Dashboard UI.

## 1. Approved Owner Decisions Enforced

| Decision ID | Decision | Enforcement |
|---|---|---|
| `PD-12-01` | Platform Admin Dashboard route `/platform-dashboard` | Activated in `sidebarConfig.ts` and created under `_authenticated/_platformAdmin/platform-dashboard.tsx`. Replaces `/plans` as default landing destination. |
| `PD-12-02` | Strict binary workspace isolation | No workspace switcher, no last-selected workspace persistence. Cross-workspace redirects rejected in `_authenticated/route.tsx` and `resolveSafeReturnTo`. |
| `PD-12-03` | Reuse `Platform.Dashboard.View` | Enforced in sidebar visibility, default landing fallback, `resolveSafeReturnTo`, and `/platform-dashboard` route component. No new permission created. |
| `PD-12-04` | Authorized Test Preview (isolated from Live) | Not implemented in Step 02 (deferred to Steps 03–06). |

## 2. Files Created / Modified

- Created `apps/dashboard/src/lib/auth-routing.ts`
  - Exports `DASHBOARD_VIEW_PERMISSION`, `PLATFORM_DEFAULT_ROUTE`, `TENANT_DEFAULT_ROUTE`, `isPlatformPath`, `isTenantPath`, `getFirstAccessiblePlatformRoute`, `getDefaultPlatformRoute`, `getDefaultAuthenticatedRoute`, `sanitizeRelativeReturnTo`, `resolveSafeReturnTo`, `fetchPlatformPermissionsSafe`.
- Created `apps/dashboard/src/routes/_authenticated/_platformAdmin/platform-dashboard.tsx`
  - Minimal Step 02 authorized placeholder enforcing `Platform.Dashboard.View` (redirects to first permitted platform route when missing, or renders a localized access-denied card with zero redirect loops).
- Updated `apps/dashboard/src/components/layout/sidebarConfig.ts`
  - Removed `isFuture: true` from the `/platform-dashboard` item and added `requiredPermission: 'Platform.Dashboard.View'` (automatically includes `/platform-dashboard` in `PLATFORM_PATHS`).
- Updated `apps/dashboard/src/routes/index.tsx`
  - Replaced hardcoded `/plans` redirect with `getDefaultAuthenticatedRoute(user, permissions)`.
- Updated `apps/dashboard/src/routes/login.tsx`
  - Added validated `returnTo` search param, passed `returnTo` to `<LoginForm />`, and redirected already-authenticated users via `resolveSafeReturnTo`.
- Updated `apps/dashboard/src/feature/auth/Components/LoginForm.tsx`
  - Accepted optional `returnTo` prop, fetched platform permissions safely after login for Platform Admins, and navigated via `resolveSafeReturnTo`.
- Updated `apps/dashboard/src/routes/_authenticated/route.tsx`
  - Preserved safe relative `returnTo` on unauthenticated redirect to `/login`, used `isPlatformPath`/`isTenantPath`, and replaced hardcoded `/plans` cross-workspace redirect with `getDefaultPlatformRoute(permissions)`.
- Regenerated `apps/dashboard/src/routeTree.gen.ts` via `npx tsr generate`.
- Created `apps/dashboard/src/lib/__tests__/auth-routing.test.ts` (16 unit tests).

## 3. Verification Results

- `npx tsc --noEmit` — Exit `0`
- Scoped `npx eslint` on modified/created Step 02 files — Exit `0`
- `npx vitest run src/lib/__tests__/auth-routing.test.ts src/components/layout/__tests__/app-sidebar.test.tsx` — Exit `0` (`2` test files, `20/20` tests passed)
- `npx vite build` — Exit `0` (`built in 2.53s`)
- Live interactive browser verification: **NOT VERIFIED** in this step (local dev server/auth session was not launched during this execution).

## 4. Remaining Limitations

- `/platform-dashboard` is intentionally a minimal authorized placeholder until Steps 03–06 deliver APIs and full dashboard widgets.
- Frontend route guards remain UX enforcement only; backend endpoint authorization remains mandatory for all Step 03–05 APIs.
- If `rolesApi.getMyPermissions()` fails transiently during login or route guard execution, `fetchPlatformPermissionsSafe` returns `null` so routing falls back to `/platform-dashboard`, where the page guard renders an access-denied card rather than causing a redirect loop.
