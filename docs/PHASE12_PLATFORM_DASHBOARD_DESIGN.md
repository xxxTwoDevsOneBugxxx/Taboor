# Taboor — Phase 12: Platform Dashboard Design

> **Status:** `PHASE 12 — STEP 01 ACCEPTED FOR OWNER SIGN-OFF` | `STEP 02 — NOT STARTED`
>
> **Detailed Architecture Docs:** [`./phase-12/README.md`](./phase-12/README.md) · [`./phase-12/steps/01-architecture-dashboard-contracts.md`](./phase-12/steps/01-architecture-dashboard-contracts.md)
>
> **Phase 11 Dependency:** `PHASE 11 — FINAL LOCAL ACCEPTANCE COMPLETE` *(external production release dependencies remain separate from local acceptance)*.
>
> **Last Updated:** `2026-12-31` *(approved owner decisions `PD-12-01` through `PD-12-04` incorporated)*.
>
> This document serves as the Phase 12 product design record and implementation handoff for Antigravity. It does not authorize implementation at this time.

### Approved Owner Decisions Record (`2026-12-31`)

| Decision ID | Decision | Status |
|---|---|---|
| `PD-12-01` | `/platform-dashboard` | APPROVED |
| `PD-12-02` | Strict workspace isolation | APPROVED |
| `PD-12-03` | Reuse `Platform.Dashboard.View` | APPROVED |
| `PD-12-04` | Authorized Test Preview, isolated from Live | APPROVED |

---

## 1. Purpose and Audience

The Platform Dashboard is the Platform Admin home page, daily operational control center, and primary entry point into the Taboor platform management workspace.

It summarizes authoritative information from completed platform modules, highlights operational and financial matters requiring attention, and provides permission-aware navigation to detailed management pages.

The dashboard must help authorized platform users answer the following questions:

- What is happening across the platform?
- What requires immediate attention?
- What work is assigned to me?
- How is the platform growing?
- What is the current commercial position?
- How much money has actually been collected?
- Are there any operational problems?
- Where should I go to investigate or take action?

The Platform Dashboard does not replace:

- Platform Reports.
- Billing Dashboard.
- Support.
- History.
- System Health.
- Tenant Management.
- Subscription Management.
- Tenant Dashboard.

There is one responsive Platform Dashboard whose visible content depends on the authenticated user's effective permissions.

The Platform Owner can see the broad platform picture.

Support staff see authorized support information, assigned work, and permitted operational summaries.

Finance staff see financial information only when they hold the relevant Billing permissions.

Other platform staff see only the sections, metrics, actions, and activity permitted by their effective permissions.

A widget's absence must be enforced by both the backend and frontend. Unauthorized data must never be included in a general dashboard response.

---

## 2. Dashboard Responsibilities and Module Separation

Each dashboard and reporting module has a distinct responsibility.

| Module | Primary Responsibility |
|---|---|
| Platform Dashboard | Overall platform overview and operational control center |
| Billing Dashboard | Detailed financial performance, payments, collections, refunds, and outstanding balances |
| Tenant Dashboard | Business operations, queues, appointments, branches, services, and staff |
| Platform Reports | Detailed platform analytics and commercial reporting |
| System Health | Technical health, infrastructure, background services, and operational monitoring |
| Support | Support tickets, assignments, customer communication, and issue resolution |
| History | Authorized audit history and historical activity |

The Platform Dashboard must summarize information and provide navigation rather than duplicate complete management modules.

Detailed analysis, filtering, financial operations, and administrative mutations remain within their corresponding modules.

---

## 3. Login and Workspace Routing

### 3.1 Dashboard Routes (`PD-12-01`)

Use the following approved target routes:

| Workspace | Dashboard Route |
|---|---|
| Platform Admin | `/platform-dashboard` |
| Tenant / Business | `/dashboard` |

`/platform-dashboard` follows the existing pathless `_platformAdmin` routing convention and uses the existing `/platform-dashboard` sidebar placeholder (`apps/dashboard/src/components/layout/sidebarConfig.ts`).

The Platform Dashboard becomes the default landing page for the platform workspace, replacing the current `/plans` default redirects according to the existing authorization flow.

Preserve the Tenant `/dashboard` route independently.

Do not introduce duplicate dashboard routes or unnecessary route aliases.

### 3.2 Ordinary Login

A successful ordinary login into the platform workspace must land on:

`/platform-dashboard`

A successful ordinary login into the business workspace must land on:

`/dashboard`

### 3.3 Protected URL Return (`PD-12-02`)

If authentication was required for a specific protected URL within the authenticated user's authorized workspace, return the user to that URL after successful login, subject to current authorization.

The authorized return URL takes priority over the default dashboard destination.

Validate return URLs to prevent:

- Open redirects.
- Cross-workspace redirects.
- Unauthorized workspace access.
- Invalid route navigation.
- Redirect loops.

Exact `returnTo` validation rules are marked `OPEN — STEP 01 ARCHITECTURE CONTRACT`.

### 3.4 Strict Binary Workspace Isolation (`PD-12-02`)

Taboor enforces **strict binary workspace isolation** between the Platform Admin workspace and the Tenant / Business workspace:

- Platform Admin users access only the Platform Admin workspace and cannot navigate into Tenant `/dashboard` routes.
- Tenant / Business users access only the Tenant workspace and cannot navigate into Platform Admin routes.
- Do **not** introduce a workspace switcher.
- Do **not** add dual-workspace persistence or last-selected workspace tracking.
- Do **not** relax existing route guards in `_authenticated/route.tsx`.
- If a user attempts to access a route outside their authorized workspace, redirect safely to their authorized default dashboard (or display the appropriate access-denied/account-state experience if no authorized workspace is available).
- Never enter a redirect loop.

### 3.5 Workspace Boundary Enforcement

Workspace isolation is strictly enforced by current server-backed authentication and route authorization — never by client-side navigation preferences.

Every destination must independently enforce current authorization.

Review:

- Login redirects.
- Root redirects.
- Sidebar navigation.
- Home navigation.
- Protected route handling.
- Logout behavior.
- Session expiration.
- Permission revocation.

Preserve existing authentication and authorization behavior outside the required routing changes.

---

## 4. Platform Dashboard Page Structure

The dashboard should contain the following primary sections:

1. Dashboard Header.
2. Action Needed.
3. Summary Metrics.
4. Trends and Insights.
5. Recent Important Activity.
6. Quick Actions.

Operational health warnings should appear conditionally when relevant.

Do not permanently occupy dashboard space with unnecessary status cards, decorative widgets, or duplicated module content.

---

## 5. Dashboard Header

The dashboard header should use the existing Platform Admin page header and shell conventions.

Include:

- Localized dashboard title.
- Concise contextual description where appropriate.
- Selected reporting period.
- Data freshness information where meaningful.

Supported reporting periods:

- Last 7 days.
- Last 30 days.
- Last 90 days.

Default:

`Last 30 days`

The reporting period must affect period-based metrics and charts only.

Current-state metrics must remain independent of the selected period.

Avoid unnecessary controls, filters, or decorative elements.

Do not introduce a manual refresh button without a demonstrated operational need.

---

## 6. Action Needed

### 6.1 Purpose

The Action Needed section is the highest-priority operational section of the Platform Dashboard.

It highlights meaningful situations requiring investigation, follow-up, or administrative action.

It should appear near the top of the page and remain compact.

The section must not become a duplicate notification center.

### 6.2 Personal and Platform-Wide Scope

Separate action-needed information into:

- `Assigned to me`
- `Platform-wide`

Personal tasks and global operational totals must never be confused.

Personal tasks must be scoped to the authenticated user and their authorized teams.

Platform-wide information requires the corresponding global permissions.

### 6.3 Priority Levels

Use a consistent priority model.

| Priority | Candidate Examples |
|---|---|
| Critical | Critical system failures, critical billing automation failures |
| High | Failed subscription renewals requiring intervention, urgent support escalations, significant disputes |
| Medium | Overdue invoices, overdue support tickets, reconciliation discrepancies |
| Informational | Upcoming renewals, pending follow-ups, upcoming operational deadlines |

These examples are not authorization to invent unavailable data or new business workflows.

Priority must reflect the actual severity and state of the underlying issue.

Do not classify every payment failure, support ticket, or automation event as critical.

Where source modules already define severity or priority, reuse those definitions where appropriate.

### 6.4 Candidate Action Sources

Depending on completed functionality and permissions, the section may include:

- Overdue assigned support tickets.
- Urgent assigned support tickets.
- Significant platform support backlog.
- Unassigned support tickets requiring attention.
- Failed payment follow-up.
- Failed automatic subscription renewals.
- Subscriptions approaching the end of their grace period.
- Overdue invoices.
- Pending refunds requiring action.
- Open payment disputes.
- Reconciliation discrepancies.
- Failed billing automation jobs.
- Degraded operational health.

Billing-related actions must depend on the final approved Phase 11 contracts.

### 6.5 Action Navigation

Every actionable item should provide a meaningful deep link to the relevant module.

Where supported, links should open the destination with the appropriate filters already applied.

Examples:

- Failed payments → Billing Payments filtered to failed payments.
- Overdue invoices → Billing Invoices filtered to overdue invoices.
- Assigned support tickets → Support filtered to the authenticated assignee.
- Open disputes → Billing Disputes filtered to open disputes.
- Operational failures → System Health or the relevant automation page.

Do not introduce new financial or administrative mutation operations directly into the dashboard.

### 6.6 Empty State

When no authorized action items require attention, show a compact and truthful empty state.

Do not fabricate alerts.

Do not occupy unnecessary space with a large success card.

---

## 7. Summary Metrics

### 7.1 Purpose

Provide a compact responsive row or grid of approximately four to six meaningful summary cards.

The Platform Owner's default dashboard should prioritize the following six metrics when reliable data is available.

| Metric | Time Scope |
|---|---|
| Active Tenants | Now |
| Active Paid Subscriptions | Now |
| Active Trials | Now |
| Monthly Recurring Contracted Value | Now |
| Net Collections | Selected Period |
| Outstanding Balance | Now |

Users with limited permissions may see fewer cards.

Do not display unauthorized placeholders that reveal hidden financial or operational categories.

Do not force six cards when fewer authorized metrics are available.

### 7.2 Active Tenants

Display the current number of active tenants according to the existing approved tenant status definition.

Reuse authoritative tenant queries.

Do not silently redefine tenant activity based on subscription state.

### 7.3 Active Paid Subscriptions

Display the current number of active subscriptions that satisfy the final approved paid-subscription definition.

Do not count:

- Free trials as paid subscriptions.
- Free plans as paid subscriptions.
- Complimentary subscriptions as paid collections.
- Unpaid administrative overrides as confirmed paid subscriptions.

Review grace-period, partially paid, grandfathered, and exceptional subscription scenarios against the final Phase 11 contracts.

Do not invent new subscription classification rules.

### 7.4 Active Trials

Display the current number of tenants with valid active trial subscriptions.

Keep trial subscriptions distinct from paid subscriptions.

Use existing trial lifecycle and expiration rules.

### 7.5 Monthly Recurring Contracted Value

Display the current contracted monthly recurring value using the approved commercial reporting definitions.

Reuse existing Platform Reports logic, including the established MRCV calculation where applicable.

This metric represents contracted commercial value.

It does not represent:

- Actual collections.
- Confirmed payments.
- Cash received.
- Net collections.
- Outstanding balances.

Use an explicit label and localized explanatory tooltip where appropriate.

### 7.6 Net Collections

Display actual net collections for the selected reporting period.

Use the final approved Phase 11 financial reporting definition.

The metric must be based on verified financial records.

Do not independently invent formulas for:

- Gross collections.
- Net collections.
- Refund deductions.
- Chargeback deductions.
- Gateway fees.
- Tax treatment.
- Account credit usage.

Reuse the authoritative Billing reporting calculations.

Per approved decision **`PD-12-04`** (Authorized Test Preview + Strict Live/Test Separation):

- Keep `Test` and `Live` financial records completely isolated; never combine Test and Live financial figures.
- Authorized Platform Admin users may select `Test` Preview with a persistent, unmistakable `TEST MODE` indicator.
- While the provider's `Live` configuration is disabled, `Live` financial metrics must display `Unavailable` with a clear explanation — never `0` / zero.
- Test Preview access policy and audit requirements are marked `OPEN — STEP 01 ARCHITECTURE CONTRACT`.

If a reliable net collections dataset is unavailable, show a truthful `Unavailable` state or omit the card until it exists.

### 7.7 Outstanding Balance

Display the current outstanding financial balance according to the approved Phase 11 definition.

Reuse authoritative invoice and financial reporting queries.

Do not calculate outstanding balances from subscription prices alone.

Do not include:

- Draft invoices.
- Void invoices.
- Fabricated historical invoices.
- Test-mode financial records in Live metrics (keep `Test` and `Live` strictly separated per `PD-12-04`; display `Unavailable` rather than `0` when Live cannot legitimately be retrieved).

Keep outstanding balances distinct from contracted recurring value and actual collections.

### 7.8 Role-Based Metric Selection

The dashboard should adapt to the authenticated user's effective permissions.

Examples:

**Platform Owner**

- Broad commercial overview.
- Tenant metrics.
- Subscription metrics.
- Billing metrics.
- Operational alerts.

**Finance Staff**

- Authorized financial metrics.
- Payment follow-up.
- Outstanding balances.
- Refund or dispute information when permitted.

**Support Staff**

- Assigned support tickets.
- Overdue assigned tickets.
- Authorized support backlog.
- Relevant tenant summaries when permitted.

These are presentation examples, not hard-coded role authorization rules.

Effective permissions remain authoritative.

### 7.9 Card Navigation

Where appropriate, summary cards should link to their corresponding detailed module or report.

Reuse existing SummaryCards behavior.

Do not make non-actionable cards appear clickable.

---

## 8. Trends and Insights

Provide up to three compact charts when the required data is available and authorized.

The dashboard must remain an overview rather than a complete analytics workspace.

### 8.1 Tenant Growth

Display new tenant registrations or creations across the selected reporting period.

Requirements:

- Use authoritative tenant creation data.
- Apply the configured presentation timezone.
- Use appropriate date grouping.
- Distinguish new tenant registrations from total active tenants.
- Do not fabricate historical data.
- Link to the corresponding tenant report or management page.

### 8.2 Collections Trend

Display verified financial collections across the selected reporting period.

Requirements:

- Reuse approved Phase 11 Billing reporting definitions.
- Clearly identify whether the displayed series represents gross or net collections.
- Exclude failed and pending payments from confirmed collections.
- Exclude Test records from Live commercial reporting; keep `Test` and `Live` strictly separated per `PD-12-04` and display `Unavailable` (never `0`) while Live configuration is disabled.
- Apply approved refund and chargeback accounting rules.
- Preserve currency separation.
- Link to the Billing Dashboard or corresponding financial report.

Do not use contracted subscription values as a substitute for actual collections.

### 8.3 Subscription Distribution

Display the current distribution of eligible subscriptions across subscription plans.

Requirements:

- Use authoritative subscription and plan data.
- Preserve the approved subscription classification rules.
- Clearly distinguish paid, trial, free, and complimentary subscriptions where relevant.
- Avoid double-counting tenants.
- Label this chart as a current snapshot if it is not affected by the selected period.
- Link to the corresponding subscription or commercial report.

The chart may use an existing bar or donut chart component, depending on the verified design system.

### 8.4 Chart Design

Reuse existing chart components and reporting conventions.

Requirements:

- Responsive sizing.
- Accessible labels.
- Localized legends.
- Clear units.
- Correct currency formatting.
- Correct date formatting.
- EN LTR and AR RTL support.
- Meaningful empty states.
- No fabricated trend comparisons.

Do not introduce a new charting library unless the existing components cannot meet an essential requirement and the owner approves the dependency.

---

## 9. Recent Important Activity

Display up to five meaningful recent platform events.

Candidate events:

- New tenant created.
- Subscription activated.
- Subscription renewed.
- Subscription canceled.
- Significant payment failure.
- Refund confirmed.
- Urgent support event.
- Significant operational incident.

Only include events supported by existing authoritative module records or approved History events.

### 9.1 Activity Filtering

Exclude routine noise, including:

- Ordinary page views.
- Filtering.
- Sorting.
- Pagination.
- Background refetches.
- Repeated identical events.
- Routine read operations.

Deduplicate related activity where appropriate.

Avoid allowing repeated low-value events to crowd out meaningful platform activity.

### 9.2 Activity Content

Each item should contain:

- Localized event description.
- Relevant permitted entity reference.
- Event timestamp.
- Appropriate visual indicator.
- Permission-aware destination link.

Do not expose sensitive audit payloads.

Do not display confidential payment information.

Do not expose private tenant operations or customer details.

### 9.3 Activity Authorization

Apply existing History visibility and sensitive-data rules.

Evaluate the underlying module permissions before returning each event.

A user must not gain access to Billing activity simply because they can access the Platform Dashboard or History.

---

## 10. Quick Actions

Provide a small number of common permission-gated shortcuts to existing workflows.

Candidate actions:

- Create Tenant.
- Manage Subscriptions.
- Open Support Workspace.
- View Billing.
- Review Failed Payments.
- Open Platform Reports.

Quick actions must:

- Use existing authorized routes.
- Respect effective permissions.
- Remain compact.
- Avoid duplicating large forms.
- Avoid introducing direct financial mutation buttons.
- Avoid exposing unavailable workflows.

The dashboard is a navigation and overview surface, not a replacement for detailed administrative workflows.

---

## 11. Operational Health Warnings

Do not permanently occupy dashboard space with a normal `All systems healthy` card.

Display an operational warning when an authorized, measured component is degraded or unhealthy.

Candidate sources:

- Existing System Health checks.
- Database availability.
- Critical background services.
- Billing automation health.
- Reconciliation processing health.
- Other existing monitored components.

Do not invent monitoring capabilities.

### Health States

Preserve truthful distinctions between:

- Healthy.
- Degraded.
- Unhealthy.
- Unknown.
- Unavailable.
- Stale.

`Unknown` must never be rendered as healthy.

When health information is unavailable, do not claim that all systems are operational.

Operational warnings should link to System Health or the corresponding detailed monitoring page.

Avoid exposing infrastructure secrets, connection strings, stack traces, or sensitive diagnostic information.

---

## 12. Time and Metric Semantics

### 12.1 Reporting Period

Supported periods:

- Last 7 days.
- Last 30 days.
- Last 90 days.

Default:

`Last 30 days`

The selected period controls flow metrics and charts such as:

- New tenants.
- Gross or net collections.
- Relevant period-based financial activity.
- Other approved period-based metrics.

### 12.2 Current-State Metrics

Stock metrics represent current snapshots.

Examples:

- Active tenants.
- Active paid subscriptions.
- Active trials.
- Monthly recurring contracted value.
- Outstanding balance.
- Current subscription distribution.
- Current support backlog.

Label these metrics as `Now`, `Current`, or the localized equivalent.

Do not imply that they change when the reporting period changes.

### 12.3 Timezone

Use the configured platform presentation timezone.

Reuse existing Cairo-safe reporting period logic where applicable.

Apply consistent date boundaries across all dashboard queries.

Do not mix UTC date boundaries and presentation-timezone boundaries without an explicit documented reason.

### 12.4 Financial Semantics

Keep the following values distinct:

- Contracted recurring value.
- Gross collections.
- Net collections.
- Refunds.
- Outstanding balances.
- Account credits.
- Failed payments.
- Pending payments.

Use the final approved Phase 11 definitions.

Display the relevant currency and reporting period beside financial figures.

Do not sum different currencies without an approved currency conversion mechanism.

EGP remains the initial supported operational currency.

### 12.5 Historical Data

Do not manufacture historical financial data.

Existing subscriptions created before Phase 11 must not be presented as historical confirmed collections unless valid payment evidence exists.

Do not assume missing historical payment data represents zero collections.

Clearly communicate incomplete reporting coverage where relevant.

---

## 13. Data Freshness and Widget States

Every independently loaded dashboard section must support meaningful data states.

| State | Meaning |
|---|---|
| Loading | Data is currently being requested |
| Available | Valid authorized data is available |
| Empty | The authoritative query completed successfully and returned no relevant records |
| Unavailable | The source could not provide reliable data |
| Stale | Previously retrieved data exists but is no longer sufficiently current |
| Error | The request failed and requires an appropriate recovery experience |

Unauthorized widgets must be omitted rather than displayed as unavailable financial or operational placeholders.

### Last Updated

Display `Last Updated` information where meaningful, particularly for operational and financial summaries.

Do not present cached or stale values as live measurements.

Use actual successful retrieval or source timestamps.

Do not display a new timestamp when a refresh fails.

### Partial Failures

A failure in one independent dashboard section must not break the entire page.

Examples:

- Billing data unavailable while tenant metrics remain usable.
- Support data unavailable while financial metrics remain usable.
- System Health unavailable while recent activity remains usable.

Each affected section must display an honest state without exposing internal exceptions.

---

## 14. Permissions and Privacy

### 14.1 Independent Widget Authorization (`PD-12-03`)

Reuse the existing registered permission identifier:

`Platform.Dashboard.View`

Do **not** create a duplicate Dashboard permission.

Evaluate every widget independently against the same effective permissions that protect its source module.

`Platform.Dashboard.View` serves solely as the Dashboard entry/navigation gate and must **never** grant access to Billing, Support, Reports, Tenants, History, or System Health data automatically.

Unauthorized widgets must be omitted server-side.

The detailed per-widget authorization matrix is marked `OPEN — STEP 01 ARCHITECTURE CONTRACT`.

### 14.2 Financial Authorization

Financial amounts, payment failures, refunds, disputes, and reconciliation information must be visible only to users holding the relevant Billing permissions.

Support access alone must not disclose financial information.

Reuse the final approved Phase 11 permission identifiers.

### 14.3 Personal and Global Data

Personal task lists must be scoped to:

- The authenticated assignee.
- Authorized teams.
- Existing module visibility rules.

Platform-wide counts require the corresponding global authorization.

### 14.4 Backend Enforcement

The backend must:

- Evaluate permissions before executing restricted widget queries.
- Return only authorized sections.
- Avoid serializing unauthorized values.
- Avoid revealing restricted data through error messages.
- Prevent unauthorized access through direct endpoint requests.

Do not rely on CSS, conditional rendering, or client-side permission checks as the primary security mechanism.

### 14.5 Cache Isolation

Dashboard caching must not leak data between:

- Different users.
- Different effective permission sets.
- Different workspaces.
- Different reporting periods.
- Different billing environments.

Permission changes must be respected according to the existing authorization and cache invalidation architecture.

Do not reuse cached privileged dashboard responses for less privileged users.

### 14.6 Privacy

Avoid exposing:

- Private tenant operational data.
- Customer details.
- Payment credentials.
- Sensitive financial references.
- Internal support notes.
- Confidential audit payloads.
- Infrastructure secrets.

Use concise permitted summaries and authorized detail links.

---

## 15. Backend Architecture

Follow the existing Taboor architecture and all applicable `AGENTS.md` instructions.

Use:

- .NET 10.
- ASP.NET Core.
- Entity Framework Core.
- SQL Server.
- MediatR.
- Vertical Slice Architecture.
- CQRS.
- Existing application authorization infrastructure.

### 15.1 Query Architecture

Implement read-only dashboard queries using the repository's established conventions.

Prefer:

- Direct `IApplicationDbContext` reads.
- `.AsNoTracking()`.
- DTO projections.
- Database-side aggregation.
- Existing authoritative reporting logic.
- Efficient SQL queries.

Avoid:

- Loading unrelated complete entities.
- N+1 queries.
- Unnecessary entity tracking.
- Repeated identical calculations.
- Large in-memory aggregations.
- Duplicate financial formulas.
- Executing unauthorized widget queries.

### 15.2 Section-Based API Architecture

Prefer independently loadable dashboard sections instead of a single oversized endpoint.

Candidate sections:

- Summary Metrics.
- Action Needed.
- Trends and Insights.
- Recent Activity.
- Operational Health.

Exact endpoint contracts must be reviewed and locked during Step 01.

### 15.2.1 Open Step 01 Architecture Contracts

The following technical details remain intentionally deferred and are not yet approved:

| Item | Status |
|---|---|
| Exact API endpoint paths | `OPEN — STEP 01 ARCHITECTURE CONTRACT` |
| Request query parameters | `OPEN — STEP 01 ARCHITECTURE CONTRACT` |
| Response DTO contracts | `OPEN — STEP 01 ARCHITECTURE CONTRACT` |
| Metric source-of-truth definitions | `OPEN — STEP 01 ARCHITECTURE CONTRACT` |
| Stale thresholds and refresh intervals | `OPEN — STEP 01 ARCHITECTURE CONTRACT` |
| Partial failure behavior | `OPEN — STEP 01 ARCHITECTURE CONTRACT` |
| Cache key and invalidation contracts | `OPEN — STEP 01 ARCHITECTURE CONTRACT` |
| Safe `returnTo` validation rules | `OPEN — STEP 01 ARCHITECTURE CONTRACT` |
| Detailed per-widget authorization matrix | `OPEN — STEP 01 ARCHITECTURE CONTRACT` |
| Test Preview access policy and audit requirements | `OPEN — STEP 01 ARCHITECTURE CONTRACT` |

Related lightweight queries may be grouped where appropriate.

Avoid unnecessary request fragmentation.

Do not execute every widget query for every user.

### 15.3 Reusable Metric Definitions

Reuse existing authoritative queries and calculations from:

- Tenant Management.
- Subscription Management.
- Platform Reports.
- Billing.
- Support.
- History.
- System Health.

Where shared query logic is needed, extract it carefully without introducing conflicting definitions or unnecessary architectural abstractions.

### 15.4 Database Performance

Review:

- SQL execution plans where necessary.
- Existing indexes.
- Query projections.
- Date filtering.
- Aggregation efficiency.
- Query counts.
- Pagination and limits.
- Cancellation token propagation.

Add database indexes only when justified by actual query requirements.

Do not introduce database migrations unnecessarily.

---

## 16. Frontend Architecture

Follow the existing dashboard application conventions.

Use the established stack:

- React 19.
- TypeScript.
- Vite.
- TanStack Router.
- TanStack Query.
- Tailwind CSS.
- Existing shadcn/Base UI components.
- Existing internationalization infrastructure.

### 16.1 Feature Organization

Use the repository's existing feature-based organization.

A dedicated Platform Dashboard feature should follow the established conventions for:

- API clients.
- Query keys.
- Types.
- Components.
- Hooks.
- Routes.
- Localization.
- Permission-aware rendering.

Inspect the actual repository structure before selecting final file names.

### 16.2 Data Fetching

Use independently managed queries for dashboard sections where appropriate.

Requirements:

- Fetch authorized data on entry.
- Refresh relevant data when returning to the active browser tab.
- Invalidate relevant queries after local mutations.
- Cancel unnecessary requests.
- Preserve meaningful loading and error states.
- Avoid duplicate requests.

### 16.3 Refresh Strategy

Prefer modest active-tab refresh for operational action-needed counts.

Avoid constant polling of:

- Heavy financial charts.
- Historical trend series.
- Expensive commercial aggregations.

Pause unnecessary refresh behavior when the browser tab is inactive.

Choose actual refresh and stale-time values after inspecting existing query conventions and measuring dashboard query cost.

Do not invent aggressive polling intervals.

### 16.4 Performance

Account for the current shared IIS hosting environment on MonsterASP.

Avoid unnecessary database load and background activity.

The dashboard must not depend on a continuously running browser session or background worker to calculate authoritative current-state metrics.

---

## 17. Visual Design and User Experience

Preserve the existing Taboor Platform Admin design system.

### 17.1 Brand Palette

Use existing semantic design tokens and approved brand colors.

| Token | Color |
|---|---|
| Ink | `#0b4c56` |
| Deep Teal | `#103f4b` |
| Teal | `#159f99` |
| Soft Teal | `#e3f3ee` |
| Indigo | `#6b72cd` |
| Amber | `#f6a253` |
| Cream | `#f5f0e7` |
| Paper | `#fffdf8` |

Do not introduce unrelated colors or a separate dashboard design language.

Use semantic colors for warning, error, success, and informational states.

### 17.2 Typography

Preserve existing typography:

- Inter for English.
- Tajawal for Arabic.

Reuse existing typography scales, spacing, border radii, icons, and component conventions.

### 17.3 Shared Components

Reuse existing components where appropriate:

- DashboardShell.
- PageHeader.
- SummaryCards.
- ReportChartCard.
- Existing chart components.
- Badges.
- Skeletons.
- Empty states.
- Error states.
- Accessible links.
- Existing tooltips.

Do not duplicate shared components unnecessarily.

### 17.4 Layout

The desktop layout should prioritize:

- Compact dashboard density.
- Clear operational hierarchy.
- Readable summary cards.
- Balanced chart placement.
- Efficient use of available space.
- Consistency with existing Platform Admin pages.

Suggested visual hierarchy:

1. Dashboard Header and period selector.
2. Action Needed.
3. Summary Metrics.
4. Trends and Insights.
5. Recent Important Activity and Quick Actions.

The final arrangement may adapt to the number of authorized widgets and available screen width.

### 17.5 Responsive Design

Support:

- Large desktop displays.
- Standard desktop displays.
- Laptops.
- Tablets.
- Mobile browsers.

Required verification resolutions:

| Resolution | Target |
|---|---|
| `2560 × 1440` | Large Desktop |
| `1920 × 1080` | Desktop |
| `1440 × 900` | Laptop |
| `1280 × 800` | Compact Laptop |
| `768 × 1024` | Tablet |
| `390 × 844` | Mobile |

Requirements:

- No unintended horizontal overflow.
- Responsive card reflow.
- Responsive chart sizing.
- Accessible touch targets.
- Correct sidebar behavior.
- Correct RTL layout.
- Readable financial values.
- No clipped labels.

### 17.6 Localization

Support:

- English LTR.
- Arabic RTL.

Localize:

- Titles.
- Labels.
- Metrics.
- Alert priorities.
- Activity descriptions.
- Chart legends.
- Empty states.
- Error states.
- Date ranges.
- Currency formatting.
- Data freshness labels.

Reuse existing platform date and currency formatting utilities.

Use logical CSS properties where appropriate.

Preserve existing dark-theme token readiness without introducing an unapproved runtime theme-switching feature.

---

## 18. Phase 11 Billing Dependencies

Phase 12 must depend on the final approved Phase 11 financial contracts.

Before implementation, verify the availability and behavior of:

- Billing Dashboard queries.
- Verified payment records.
- Payment allocations.
- Invoice balances.
- Refund records.
- Account credit accounting.
- Disputes and chargebacks.
- Reconciliation records.
- Billing automation health.
- Subscription lifecycle states.
- Billing permissions.
- Test and Live environment isolation.
- Financial reporting definitions.

Do not assume every planned Phase 11 capability is operational.

Do not calculate financial metrics using incomplete or unverified data.

If a required financial dataset is unavailable:

- Omit the corresponding unauthorized or unsupported widget.
- Display a truthful unavailable state where appropriate.
- Document the dependency.
- Preserve the remaining dashboard functionality.

The Platform Dashboard must not introduce an alternative financial reporting engine.

---

## 19. Proposed Implementation Plan

Phase 12 is divided into eight incremental implementation steps.

Each step must have its own scope, requirements, acceptance criteria, verification results, and owner approval.

### Step 01 — Architecture & Dashboard Contracts

Define and verify:

- Existing repository architecture.
- Dashboard module boundaries.
- Authoritative metric definitions.
- Source module dependencies.
- Widget authorization requirements.
- Dashboard DTO contracts.
- API section architecture.
- Query performance strategy.
- Data freshness strategy.
- Phase 11 compatibility.

No unnecessary frontend implementation during this step.

### Step 02 — Login & Workspace Routing

Implement:

- `/platform-dashboard` routing (pathless `_platformAdmin` convention, reusing existing sidebar placeholder).
- Platform default landing page replacing `/plans` redirects.
- Tenant `/dashboard` route preservation.
- Safe protected URL `returnTo` restoration strictly within the authenticated user's authorized workspace.
- Strict binary workspace isolation (no workspace switcher, no dual-workspace persistence, existing route guards preserved).
- Authorized fallback and redirect-loop protection.
- Sidebar and Home navigation updates.
- Routing regression tests.

### Step 03 — Dashboard Metrics & Aggregations

Implement authoritative backend queries for:

- Active tenants.
- Active paid subscriptions.
- Active trials.
- Monthly recurring contracted value.
- Net collections.
- Outstanding balance.
- Authorized role-relevant metrics.

Verify:

- Metric definitions.
- Financial accuracy.
- Environment isolation.
- Currency isolation.
- Permission enforcement.
- Current versus period-based semantics.
- Query efficiency.

### Step 04 — Action Needed & Operational Alerts

Implement:

- Personal action-needed queries.
- Platform-wide action-needed queries.
- Priority classification.
- Authorized support summaries.
- Authorized financial follow-up.
- Operational warnings.
- Permission-aware deep links.
- Truthful empty and unavailable states.

Reuse existing module workflows.

### Step 05 — Trends & Recent Activity

Implement:

- Tenant growth series.
- Verified collections trend.
- Subscription distribution.
- Recent important activity.
- Activity deduplication.
- Authorized event summaries.
- Date grouping.
- Timezone-safe reporting.
- Source-module navigation.

Do not fabricate historical information.

### Step 06 — Platform Dashboard UI

Implement the responsive dashboard page using the existing Taboor design system.

Include:

- Dashboard Header.
- Period selector.
- Action Needed.
- Summary Metrics.
- Trends and Insights.
- Recent Important Activity.
- Quick Actions.
- Conditional operational warnings.
- Loading states.
- Empty states.
- Error states.
- Data freshness indicators.
- English and Arabic localization.
- Responsive desktop, tablet, and mobile layouts.

### Step 07 — Permissions & Performance Hardening

Perform a dedicated review of:

- Backend authorization.
- Frontend permission handling.
- Unauthorized data exposure.
- Cache isolation.
- Permission changes.
- Query efficiency.
- SQL execution behavior.
- API response sizes.
- Refresh strategy.
- Partial failures.
- Stale data behavior.
- MonsterASP hosting considerations.
- Security regression tests.

Correct confirmed defects without expanding the approved scope.

### Step 08 — Final Audit & Responsive Verification

Perform:

- Full implementation review.
- Backend regression testing.
- Frontend regression testing.
- Financial metric verification.
- Authorization testing.
- Workspace routing testing.
- Actual browser verification.
- EN LTR verification.
- AR RTL verification.
- Responsive resolution testing.
- Accessibility review.
- Performance review.
- Documentation completion.
- Final owner acceptance review.

Phase 12 must not be marked completed until the owner approves the final results.

---

## 20. Documentation and Progress Tracking

Before Phase 12 implementation begins, create a durable documentation structure following the established Phase 11 documentation approach.

Proposed structure:

- `docs/phase-12/README.md`
- `docs/phase-12/MASTER_SPECIFICATION.md`
- `docs/phase-12/BUSINESS_RULES.md`
- `docs/phase-12/DECISIONS_REGISTER.md`
- `docs/phase-12/IMPLEMENTATION_PROGRESS.md`
- `docs/phase-12/METRIC_DEFINITIONS.md`
- `docs/phase-12/steps/01-architecture-dashboard-contracts.md`
- `docs/phase-12/steps/02-login-workspace-routing.md`
- `docs/phase-12/steps/03-dashboard-metrics-aggregations.md`
- `docs/phase-12/steps/04-action-needed-operational-alerts.md`
- `docs/phase-12/steps/05-trends-recent-activity.md`
- `docs/phase-12/steps/06-platform-dashboard-ui.md`
- `docs/phase-12/steps/07-permissions-performance-hardening.md`
- `docs/phase-12/steps/08-final-audit-responsive-verification.md`

Each implementation step must document:

- Objective.
- Approved requirements.
- Verified repository state.
- Dependencies.
- Implementation scope.
- Architecture.
- Permissions.
- API contracts.
- UI requirements.
- Localization.
- Security.
- Performance.
- Edge cases.
- Acceptance criteria.
- Automated tests.
- Regression tests.
- Modified files.
- Remaining decisions.
- Blockers.
- Implementation results.

Use the established progress states:

- `NOT STARTED`
- `IN PROGRESS`
- `BLOCKED`
- `READY FOR REVIEW`
- `COMPLETED`

Only the owner may approve a step as `COMPLETED`.

Preserve the existing requirement that Antigravity implementation and review reports are returned inside one complete copyable Markdown code block.

This documentation structure is a future preparation requirement, not authorization to create or modify files during Phase 11.

---

## 21. Acceptance Criteria

Phase 12 is acceptable only when all applicable requirements below have been verified.

### Routing and Workspace

1. Ordinary platform login lands on `/platform-dashboard`.
2. Ordinary business login lands on `/dashboard`.
3. Authorized protected URLs are restored after login strictly within the authenticated user's authorized workspace.
4. Strict binary workspace isolation is enforced (no workspace switcher, no dual-workspace persistence, and no cross-workspace redirects).
5. First-login routing automatically selects the user's sole authorized workspace default (`/platform-dashboard` or `/dashboard`) — no manual workspace selection or workspace switcher is permitted.
6. Revoked workspace access falls back safely.
7. Logout and subsequent login behave correctly.
8. No redirect loops or unauthorized redirects occur.

### Authorization and Privacy

9. Every card, alert, action, chart, and activity item is independently permission-gated.
10. Unauthorized widget queries are not executed unnecessarily.
11. Unauthorized widget data is not serialized.
12. Support-only users cannot retrieve restricted Billing amounts.
13. Personal tasks are correctly scoped.
14. Platform-wide information requires the appropriate permissions.
15. Cached dashboard data cannot leak between users or permission sets.

### Financial and Operational Accuracy

16. Contracted recurring value remains distinct from actual collections.
17. Net collections use the final approved Phase 11 calculation.
18. Outstanding balances use authoritative financial records.
19. Trials remain distinct from paid subscriptions.
20. Test financial records remain strictly separated from Live metrics; Live shows `Unavailable` (never `0`) while disabled, and authorized Test Preview displays a persistent `TEST MODE` indicator (`PD-12-04`).
21. Different currencies are not combined without approved conversion.
22. Current-state metrics remain independent of the reporting period.
23. Period-based metrics use consistent timezone boundaries.
24. Missing historical data is not fabricated.

### Dashboard Behavior

25. Action-needed items are prioritized appropriately.
26. Personal and platform-wide actions remain distinct.
27. Deep links navigate to valid authorized destinations.
28. Recent activity excludes routine noise and duplicate events.
29. The recent activity feed contains no more than five meaningful events.
30. Degraded health appears when supported by authoritative measurements.
31. Healthy, unknown, unavailable, and stale states remain truthful.
32. One failed widget does not break the entire dashboard.
33. Empty and newly deployed platforms display useful truthful states.
34. Data freshness information accurately represents successful retrieval.

### Design and Localization

35. The dashboard follows the existing Taboor design system.
36. English LTR rendering is correct.
37. Arabic RTL rendering is correct.
38. Financial values and localized dates are readable.
39. All required responsive resolutions work without unintended horizontal overflow.
40. Loading, empty, error, and stale states are visually consistent.
41. Existing shared components are reused where appropriate.

### Performance and Verification

42. Dashboard queries avoid unnecessary entity loading.
43. Restricted queries are permission-aware.
44. Refresh behavior does not create unnecessary database load.
45. Heavy charts are not continuously polled.
46. Focused backend authorization tests pass.
47. Financial aggregation tests pass.
48. Frontend interaction tests pass.
49. Existing module regression tests pass, excluding documented unrelated baseline failures.
50. Actual browser verification is completed.
51. Full project verification follows applicable `AGENTS.md` instructions.
52. Documentation accurately reflects the final implementation.
53. The owner reviews and approves the completed phase.

---

## 22. Explicitly Out of Scope

Phase 12 must not introduce:

- New tenant operational workflows.
- Queue management functionality.
- Appointment management functionality.
- Customer-facing applications.
- New payment processing engines.
- Alternative financial accounting rules.
- New payment gateways.
- Unapproved subscription lifecycle changes.
- New promotional systems.
- Advanced business intelligence platforms.
- Unapproved monitoring infrastructure.
- External analytics dependencies.
- A redesign of the existing Platform Admin application.
- A redesign of the Tenant Dashboard.
- Unapproved role or permission models.
- Unnecessary database migrations.

Do not duplicate functionality already provided by completed platform modules.

---

## 23. Handoff Boundary

Antigravity must preserve this document as the Phase 12 Platform Dashboard design record.

Before Phase 12 implementation begins:

1. Phase 11 local acceptance is complete (`PHASE 11 — FINAL LOCAL ACCEPTANCE COMPLETE`); external production release dependencies remain separate.
2. The final Phase 11 Billing contracts must be reviewed.
3. All dashboard metric definitions must be reconciled with authoritative source modules.
4. Existing route and workspace behavior must be inspected.
5. Any conflicts with the current repository must be reported.
6. Remaining Step 01 architecture contracts (`OPEN — STEP 01 ARCHITECTURE CONTRACT`) must be finalized.
7. The detailed Phase 12 documentation must be prepared.
8. The owner must explicitly authorize Step 01.

The examples in this document must not be interpreted as permission to invent unavailable metrics, financial formulas, monitoring capabilities, or operational workflows.

Do not begin Phase 12 while Phase 11 remains under implementation or review.

Do not implement all eight steps in a single uncontrolled operation.

Execute Phase 12 incrementally, with verification and owner approval between steps.

---

## 24. Current Phase Status

| Phase | Status |
|---|---|
| Phase 01–10 | COMPLETED |
| Phase 11 — Billing & Payments | `PHASE 11 — FINAL LOCAL ACCEPTANCE COMPLETE` *(external production release dependencies separate)* |
| Phase 12 — Platform Dashboard | `PHASE 12 PLAN — OWNER DECISIONS INCORPORATED` |
| Remaining Tenant Panel Development | DEFERRED UNTIL PLATFORM PHASES ARE COMPLETED |

### Phase 12 Implementation Progress

| Step | Title | Status |
|---|---|---|
| 01 | Architecture & Dashboard Contracts | NOT STARTED |
| 02 | Login & Workspace Routing | NOT STARTED |
| 03 | Dashboard Metrics & Aggregations | NOT STARTED |
| 04 | Action Needed & Operational Alerts | NOT STARTED |
| 05 | Trends & Recent Activity | NOT STARTED |
| 06 | Platform Dashboard UI | NOT STARTED |
| 07 | Permissions & Performance Hardening | NOT STARTED |
| 08 | Final Audit & Responsive Verification | NOT STARTED |

**Approved Implementation Progress: 0/8 — 0%**

**Final Status: `PHASE 12 PLAN — OWNER DECISIONS INCORPORATED` | `STEP 01 — NOT STARTED`**

# END OF PHASE 12 PLATFORM DASHBOARD DESIGN