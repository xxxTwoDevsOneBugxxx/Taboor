# Taboor — Phase 12: Business Rules

## 1. Routing & Workspace Isolation (`PD-12-01`, `PD-12-02`)

1. **Platform default route:** `/platform-dashboard` (pathless `_platformAdmin` child route, reusing `sidebarConfig.ts:132`). Replaces hardcoded `/plans` redirects in `index.tsx:17`, `login.tsx:37`, and `_authenticated/route.tsx:38`.
2. **Tenant default route:** `/dashboard` remains strictly unchanged.
3. **Strict binary isolation:** Platform Admin users access only Platform routes; Business users access only Tenant `/dashboard` routes; end-users (`Customer`/`User`) are rejected from the web dashboard (`isPlatformAdmin.ts:10-20`).
4. **No switcher / no dual-workspace:** No workspace switcher UI and no last-selected workspace persistence.
5. **First-login routing (Review Observation A):** Automatically routes each authenticated user to their sole authorized workspace default (`/platform-dashboard` or `/dashboard`) — never a manual workspace selection screen.
6. **Safe `returnTo` restoration:** Only relative same-origin paths within the authenticated user's authorized workspace are permitted; absolute URLs, protocol-relative URLs (`//`), `/login`, `/api/*`, and cross-workspace paths are rejected and fall back to the workspace default.

## 2. Authorization & Privacy (`PD-12-03`)

1. **Entry permission:** Reuse existing `Permissions.Dashboard.View` (`"Platform.Dashboard.View"`, `Permissions.cs:16`, `PermissionRegistry.cs:62-66`). Do **not** create a duplicate Dashboard permission.
2. **No privilege escalation:** `Platform.Dashboard.View` alone never grants Billing, Support, Reports, Tenants, Subscriptions, History, or System Health data.
3. **Server-side omission:** Unauthorized widget queries are **not executed** and their DTO properties are omitted/`null` in API responses.
4. **Personal vs. Global scoping:** Personal support actions (`Assigned to me`) are strictly scoped to the authenticated user/teams; global counts require global module permissions.
5. **Activity feed double-gating:** Every event in Recent Activity requires `Platform.History.View` **AND** the underlying module's View permission (e.g., Billing events require `Platform.Billing.View`).
6. **Cache isolation:** Cache keys must include `userId`, effective permission/settings version, `period`, `environment`, and `currency`.

## 3. Financial & Billing Environment Rules (`PD-12-04`)

1. **Strict Live/Test separation:** Never sum or mix `Test` and `Live` financial figures.
2. **Authorized Test Preview:** Only users holding `Platform.Billing.View` may request `environment=Test` preview; persistent `TEST MODE` badge must remain visible whenever Test data is shown.
3. **Disabled Live policy:** While Live gateway configuration is disabled, `Live` financial widgets MUST return `availability: "Unavailable"` with a localized reason — **never `0`**.
4. **Contracted vs. Cash:** MRCV (`GetCommercialReportQuery`) is contracted recurring value and must never be labeled as collections/cash received.
5. **No fabricated history:** Missing pre-Phase-11 payment records must never be treated as `0` collections or fabricated.
6. **Multi-currency isolation:** Never aggregate `EGP` and `USD` (or any distinct currencies) into one monetary figure without an approved exchange-rate source. Financial widgets must identify their currency, keep currency selection consistent across related widgets, and display separate per-currency values when exchange rates are unavailable. Never invent exchange rates.
7. **Preserved Phase 11 Net Collections formula:** `Net Collections = Gross Collections - Confirmed Refunds` (`GetBillingOverviewQuery.cs:79-139`). Do not subtract disputes automatically or double-count refunds/credits.

## 4. Time, Freshness & Partial Failures

1. **Stock vs. Flow:** Current-state metrics (`Active Tenants`, `Active Paid Subscriptions`, `Active Trials`, `MRCV`, `Outstanding Balance`, `Subscription Distribution`) are labeled `Now`/`Current` and are unaffected by period changes. Flow metrics (`Net Collections`, `Tenant Growth`, `Collections Trend`) respond to `7d` / `30d` / `90d` (default `30d`).
2. **Timezone consistency:** All period-based boundaries should use the platform presentation timezone via `ReportDateRangeResolver.Resolve(..., timeZoneId: loc.DefaultTimeZone)` (Cairo-safe).
3. **Partial failure isolation:** Each dashboard section loads independently; one failing section must show an honest `Error`/`Unavailable` state without breaking the rest of the page.
4. **Truthful health states:** Preserve `Healthy`, `Degraded`, `Unhealthy`, `Unknown`, `Unavailable`, `Stale`. `Unknown` is never rendered as healthy.
