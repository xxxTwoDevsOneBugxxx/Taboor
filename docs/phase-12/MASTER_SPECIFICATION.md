# Taboor — Phase 12: Master Specification

> **Status:** `PHASE 12 — STEP 01 ACCEPTED FOR OWNER SIGN-OFF` | `STEP 02 — NOT STARTED` (Design & Contracts Only; No Code Implemented)

## 1. Purpose & Scope

The Platform Dashboard (`/platform-dashboard`) is the Platform Admin home page, daily operational control center, and primary entry point into the Taboor platform management workspace. It summarizes authoritative data from completed modules and deep-links to detailed pages without replacing them:

- **Does NOT replace:** Platform Reports, Billing Dashboard, Support, History, System Health, Tenant Management, Subscription Management, or Tenant Dashboard.
- **Explicit Exclusions:** New tenant operational workflows, queues, appointments, customer-facing apps, new payment engines/gateways, alternative accounting rules, unapproved subscription lifecycle changes, promotions, external BI/analytics, unapproved monitoring, redesign of Platform Admin or Tenant Dashboard, unapproved role/permission models, unnecessary DB migrations.

## 2. Architecture Alignment (`VERIFIED IN SOURCE`)

- **Backend:** ASP.NET Core (.NET 10), EF Core, SQL Server, MediatR, Vertical Slice Architecture + CQRS (`IApplicationDbContext`, `.AsNoTracking()`, SQL-side projections/aggregations, zero generic repositories).
  - Proposed feature folder: `apps/api/Taboor_Application/Features/PlatformDashboard/Queries/` + thin `PlatformDashboardController` in `apps/api/Taboor_API/Controllers/Platform/`.
  - **Database migrations:** None required (`PROPOSED`).
- **Frontend:** React 19, TypeScript, Vite, TanStack Router, TanStack Query, Tailwind CSS, Base UI/shadcn, `i18next` (EN LTR / AR RTL).
  - Proposed feature folder: `apps/dashboard/src/feature/platform-dashboard/` + route `apps/dashboard/src/routes/_authenticated/_platformAdmin/platform-dashboard.tsx`.
  - **Shared components to reuse (`VERIFIED IN SOURCE`):**
    - `apps/dashboard/src/components/layout/DashboardShell.tsx`
    - `apps/dashboard/src/components/layout/PageHeader.tsx`
    - `apps/dashboard/src/components/ui/summary-cards.tsx`
    - `apps/dashboard/src/feature/reports/components/ReportChartCard.tsx` *(no external charting library installed in `apps/dashboard/package.json`)*

## 3. Page Sections

1. **Dashboard Header:** Title, concise subtitle, period selector (`Last 7 days` / `Last 30 days` [default] / `Last 90 days`), freshness (`Last Updated`), persistent `TEST MODE` badge when in Test Preview (`PD-12-04`).
2. **Action Needed:** Separated into `Assigned to me` and `Platform-wide`, priority tiers (`Critical`, `High`, `Medium`, `Informational`), deep links, truthful empty state.
3. **Summary Metrics:** Up to 6 cards for Owner (Active Tenants, Active Paid Subscriptions, Active Trials, MRCV, Net Collections, Outstanding Balance); unauthorized cards omitted server-side.
4. **Trends & Insights:** Up to 3 charts (Tenant Growth, Collections Trend, Subscription Distribution) using `ReportChartCard`.
5. **Recent Important Activity:** Up to 5 deduplicated meaningful events excluding routine view/filter/pagination noise, gated by `Platform.History.View` AND underlying module permission.
6. **Quick Actions:** Compact permission-gated shortcuts (Create Tenant, Manage Subscriptions, Open Support Workspace, View Billing, Review Failed Payments, Open Platform Reports).
7. **Conditional Operational Health Warnings:** Rendered only when degraded/unhealthy/unknown/unavailable/stale; never shows a permanent `All systems healthy` card.

## 4. Target Section Endpoints (`PROPOSED` — See Step 01)

- `GET /api/platform/dashboard/summary`
- `GET /api/platform/dashboard/actions`
- `GET /api/platform/dashboard/trends`
- `GET /api/platform/dashboard/activity`
- `GET /api/platform/dashboard/health`
