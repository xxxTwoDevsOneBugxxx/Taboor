# Phase 12 — Step 01: Architecture & Dashboard Contracts

> **Status:** `PHASE 12 — STEP 01 ACCEPTED FOR OWNER SIGN-OFF` | `STEP 02 — NOT STARTED`  
> **Scope:** Documentation and architecture-contract finalization ONLY. **Zero production or test code modified.**

---

## 1. Resolution of All 10 Architecture Contracts

| # | Contract | Status | Existing Implementation (`VERIFIED IN SOURCE`) | Finalized Contract |
|---|---|---|---|---|
| 1 | **Exact API endpoint paths** | `PROPOSED` | `NOT IMPLEMENTED` | `GET /api/platform/dashboard/{summary,actions,trends,activity,health}` on `PlatformDashboardController` (`[Authorize(Policy = Permissions.Dashboard.View)]`). |
| 2 | **Request query parameters** | `PROPOSED` | Reuses `ReportPeriodPreset` & `BillingEnvironment` | `period=Last7Days|Last30Days|Last90Days` (default `Last30Days`), `environment=Live|Test` (optional; defaults to configured policy per `PD-12-04`), `currency=EGP` (optional ISO-4217 uppercase; defaults to `BillingSettings.DefaultCurrency`), plus capped `limit` on `actions`/`activity`. |
| 3 | **Response DTO contracts** | `PROPOSED` | Wraps `ApiResponse<T>` | Each section returns `DashboardWidgetEnvelope<T>` (`State`, `Data`, `ReasonCode?`, `DataAsOfUtc?`). Unauthorized widgets are omitted (`null` / excluded server-side). |
| 4 | **Metric source-of-truth definitions** | `VERIFIED IN SOURCE` | `GetTenantSummaryQuery`, `GetCommercialReportQuery`, `GetSubscriptionsReportQuery`, `GetBillingOverviewQuery` | Documented verbatim in [`../METRIC_DEFINITIONS.md`](../METRIC_DEFINITIONS.md). Includes dashboard-safe `Active Paid Subscriptions` query and preserved Phase 11 `Net Collections = Gross Collections - Confirmed Refunds`. |
| 5 | **Stale thresholds & refresh intervals** | `PROPOSED` | `IMemoryCache` pattern (`GetCommercialReportQuery.cs:45`) | MonsterASP-safe: `summary` (`staleTime: 2m`, server cache `60s`), `actions` (`staleTime: 60s`, active-tab focus refetch only), `trends` (`staleTime: 5m`, no polling), `activity` (`staleTime: 2m`, focus refetch), `health` (`staleTime: 60s`, read-only snapshot). |
| 6 | **Partial failure behavior** | `PROPOSED` | Independent TanStack Query hooks | Per-widget isolated `try/catch` returns `state: "Error"` with safe `reasonCode` (zero stack traces or restricted data leaks) so one failing module never breaks the dashboard. |
| 7 | **Cache keys & invalidation contracts** | `PROPOSED` | `SystemCacheVersions` + `IMemoryCache` | `pdash:{section}:{userId}:{permVersion}:{settingsVersion}:{lang}:{tz}:{period}:{env}:{currency}`. Strictly partitioned by user, effective permissions, environment, and currency. |
| 8 | **Safe `returnTo` validation rules** | `PROPOSED` | `NOT IMPLEMENTED` (`login.tsx:9-24` only validates `email`, `status`) | Allow only single-leading-`/` relative URLs; reject `//`, `\`, URI schemes, `/login`, `/api/*`, and cross-workspace paths. On invalid input, fall back to `/platform-dashboard` (Admin) or `/dashboard` (Tenant). |
| 9 | **Detailed per-widget authorization matrix** | `VERIFIED IN SOURCE` / `PROPOSED` | `Permissions.cs` + `PermissionRegistry.cs` | See §3 below. `Platform.Dashboard.View` is entry gate only. |
| 10 | **Test Preview access & audit policy** | `APPROVED` *(access)* / `PROPOSED` *(audit event key)* | `Permissions.Billing.View` + `IAuditLogService.WriteViewIfAbsentAsync` | See §4 below. Never logs API keys, credentials, payment tokens, or HMAC secrets. |

---

## 2. Detailed API Contracts (`PROPOSED`)

All 5 endpoints live on `PlatformDashboardController` (`[Route("api/platform/dashboard")]`, `[ApiController]`, `[Authorize(Policy = Permissions.Dashboard.View)]`), returning `ApiResponse<T>.SuccessResponse(...)` (`AGENTS.md` §5–6).

| Endpoint | Query Parameters | Data Ownership | Pagination / Cap | Error Behavior |
|---|---|---|---|---|
| `GET /api/platform/dashboard/summary` | `period` (`Last7Days\|Last30Days\|Last90Days`, default `Last30Days`), `environment` (`Live\|Test`), `currency` (optional ISO-4217) | Tenants, Subscriptions, Reports (Commercial), Billing | Single snapshot (no paging) | `401`/`403` if missing `Platform.Dashboard.View`; unauthorized cards omitted (`null`); `Live` billing returns `state: "Unavailable"` when disabled. |
| `GET /api/platform/dashboard/actions` | `environment` (`Live\|Test`), `currency` (optional), `limit` (`1..20`, default `10` per scope) | Support Tickets, Billing (payments/invoices/refunds/disputes/reconciliation/jobs) | Bounded cap (`limit <= 20` per scope: `assignedToMe`, `platformWide`) | Unauthorized items omitted; source failures return safe `Error` envelope per scope. |
| `GET /api/platform/dashboard/trends` | `period` (`Last7Days\|Last30Days\|Last90Days`, default `Last30Days`), `environment` (`Live\|Test`), `currency` (optional) | Reports (Tenants, Subscriptions), Billing (Collections) | Daily/bucketed series bounded by `period` (`<= 90` points) | Unauthorized charts omitted (`null`); `Live` collections return `state: "Unavailable"` when disabled. |
| `GET /api/platform/dashboard/activity` | `limit` (`1..5`, default `5`), `environment` (`Live\|Test`) | History (`AuditLogs`) filtered by event module permission | Hard-capped at **max 5** deduplicated non-noise events | Requires `Platform.History.View` **AND** underlying event module View permission; no sensitive payloads serialized. |
| `GET /api/platform/dashboard/health` | None | `ISystemHealthService` (`includeStorageWriteProbe: false`) | Read-only component summary (no paging) | Requires `Platform.Settings.SystemHealth.View` (omitted/`403` otherwise); `Unknown` never reported as `Healthy`. |

**Validation & Errors:** Invalid `period`, `environment`, `currency`, or out-of-range `limit` returns HTTP `400` via FluentValidation / `ValidationBehavior`. `401` (unauthenticated) and `403` (missing `Platform.Dashboard.View`) are enforced by ASP.NET Core authorization middleware.

---

## 3. Per-Widget Authorization Matrix (`PD-12-03`)

| Widget / Section | Required Entry Gate | Required Underlying Module Permission(s) | Unauthorized Behavior |
|---|---|---|---|
| Dashboard Shell (`/platform-dashboard`) | `Platform.Dashboard.View` | — | Route guard redirects/denies |
| **Active Tenants** card | `Platform.Dashboard.View` | `Platform.Tenants.View` | Omitted server-side |
| **Active Paid Subscriptions** card | `Platform.Dashboard.View` | `Platform.Subscriptions.View` | Omitted server-side |
| **Active Trials** card | `Platform.Dashboard.View` | `Platform.Subscriptions.View` | Omitted server-side |
| **MRCV** card | `Platform.Dashboard.View` | `Platform.Reports.ViewCommercial` | Omitted server-side |
| **Net Collections** card | `Platform.Dashboard.View` | `Platform.Billing.View` | Omitted server-side |
| **Outstanding Balance** card | `Platform.Dashboard.View` | `Platform.Billing.View` | Omitted server-side |
| **Action Needed — Assigned to me** | `Platform.Dashboard.View` | `Platform.Support.ViewAssigned` | Omitted server-side |
| **Action Needed — Platform support backlog** | `Platform.Dashboard.View` | `Platform.Support.ViewAll` or `Platform.Support.ViewUnassigned` | Omitted server-side |
| **Action Needed — Billing items** (failed/overdue/pending refunds/disputes/reconciliation/jobs) | `Platform.Dashboard.View` | `Platform.Billing.View` | Omitted server-side |
| **Tenant Growth** chart | `Platform.Dashboard.View` | `Platform.Reports.ViewTenants` | Omitted server-side |
| **Collections Trend** chart | `Platform.Dashboard.View` | `Platform.Billing.View` | Omitted server-side |
| **Subscription Distribution** chart | `Platform.Dashboard.View` | `Platform.Reports.ViewSubscriptions` | Omitted server-side |
| **Recent Important Activity** (max 5) | `Platform.Dashboard.View` | `Platform.History.View` **AND** event module's View permission | Filtered out per event |
| **Operational Health Warnings** | `Platform.Dashboard.View` | `Platform.Settings.SystemHealth.View` | Omitted server-side |
| **Quick Actions** | `Platform.Dashboard.View` | Target route's View/Create permission | Shortcut hidden |

---

## 4. Test Preview Audit Specification (`PD-12-04`)

Reuses the existing **`IAuditLogService.WriteViewIfAbsentAsync`** (`apps/api/Taboor_Application/ServiceInterfaces/IAuditLogService.cs:26-31`) — **no new audit subsystem**.

- **Trigger:** Authorized request to `summary`, `actions`, or `trends` with `environment=Test` (or explicit switch from `Live` → `Test`).
- **Event Registration (`PROPOSED`):**
  - `EventKey`: `HistoryEventKeys.DashboardTestPreviewAccessed` (`"Dashboard.TestPreviewAccessed"`)
  - `ActionKey`: `HistoryActionKeys.View`
  - `ModuleKey`: `HistoryModuleKeys.Billing`
  - `Scope`: `HistoryScope.Platform`
  - `TenantId`: `null` (platform-wide scope)
  - `RequiredPermission`: `Permissions.Billing.View`
- **Recorded Payload (strictly non-sensitive):**
  - `UserId` (authenticated actor)
  - `TimestampUtc` (`DateTime.UtcNow`)
  - `PreviousEnvironment` (`"Live"` or `"None"`)
  - `SelectedEnvironment` (`"Test"`)
  - `Section` (`"summary"` / `"actions"` / `"trends"`)
  - `InteractionId` (idempotency deduplication key for `WriteViewIfAbsentAsync`)
- **Strict Redaction Rule:** **Never** log API keys, credentials, payment tokens, card data, or HMAC secrets.
- **Permission Validation:** If caller lacks `Permissions.Billing.View`, omit all Billing widgets (never execute Test Preview queries and never emit a Test Preview success audit event).
- **Failure Behavior (Fail-Closed for Test Preview Section Only):** **Test Preview data MUST NOT be returned unless its required audit event has been successfully persisted.** If `WriteViewIfAbsentAsync` throws or fails to persist, return `state: "Error"` with a safe `reasonCode` (`"AUDIT_PERSISTENCE_FAILED"`) **for the Test Preview financial section only** — never return Test financial figures and never expose secrets or stack traces. Other independent Dashboard widgets (Tenants, Subscriptions, Support, Health, non-Billing Activity) **continue working normally**.
- **Retry & Deduplication:** `WriteViewIfAbsentAsync` deduplicates repeated loads within the same view window using `InteractionId` (`IAuditLogService.cs:30`). If a client retries after a transient audit write failure, the handler re-attempts persistence before returning Test Preview data; duplicate records are prevented once persisted.

---

## 5. Proposed API DTO Shapes (`PROPOSED`)

```csharp
public sealed record DashboardWidgetEnvelope<T>(
    string State, // "Available" | "Empty" | "Unavailable" | "Stale" | "Error"
    T? Data,
    string? ReasonCode = null,
    DateTime? DataAsOfUtc = null);

public sealed record CurrencyMetricValueDto(
    string Currency,
    decimal Amount);

public sealed record PlatformDashboardSummaryDto(
    DateTime GeneratedAtUtc,
    string Period,
    string Environment, // "Live" | "Test"
    string Currency,
    bool IsTestPreview,
    DashboardWidgetEnvelope<int>? ActiveTenants,
    DashboardWidgetEnvelope<int>? ActivePaidSubscriptions,
    DashboardWidgetEnvelope<int>? ActiveTrials,
    DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>? MonthlyRecurringContractedValue,
    DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>? NetCollections,
    DashboardWidgetEnvelope<IReadOnlyList<CurrencyMetricValueDto>>? OutstandingBalance);
```

- **Action Needed (`PlatformDashboardActionsDto`):** `{ generatedAtUtc, assignedToMe[], platformWide[] }` with `{ id, priority, category, count, labelKey, targetRoute, filterParams }`.
- **Trends (`PlatformDashboardTrendsDto`):** `{ generatedAtUtc, period, environment, currency, tenantGrowth?, collectionsTrend?, subscriptionDistribution? }` mapped to `ReportChartSeries` for `ReportChartCard`.
- **Activity (`PlatformDashboardActivityDto`):** `{ generatedAtUtc, items[] }` (hard cap max `5`, no sensitive payloads).
- **Health (`PlatformDashboardHealthDto`):** `{ generatedAtUtc, hasWarnings, overallState, components[] }` (read-only snapshot, `includeStorageWriteProbe: false`).

---

## 6. Test Scenarios (Required in Steps 02–07)

1. **Routing (Step 02):** Ordinary admin login → `/platform-dashboard`; tenant login → `/dashboard`; safe same-workspace `returnTo`; cross-workspace/open-redirect rejection; no redirect loops; `PLATFORM_PATHS` includes `/platform-dashboard`.
2. **Metrics & Multi-Currency (Step 03):** Stock vs. flow invariance across `7d`/`30d`/`90d`; Cairo timezone boundaries; Test/Live strict isolation; Live `Unavailable` (never `0`) while disabled; `EGP` and `USD` returned separately (never summed); `Active Paid Subscriptions` excludes free/zero-value/expired/future-start/canceled-out-of-period subscriptions and verifies `UX_TenantSubscriptions_Tenant_ActiveOrTrialing` invariant (including `CancelAtPeriodEnd` still valid when `EndDate > utcNow`); `Net Collections = Gross Collections - Confirmed Refunds`.
3. **Auth, Audit & Cache (Steps 04–07):** Support-only user receives zero Billing fields; `Platform.Dashboard.View` alone returns empty authorized widgets; **Test Preview audit fail-closed** (when `WriteViewIfAbsentAsync` fails, Test Preview section returns `state: "Error"` with zero Test data while non-financial widgets continue working); retry succeeds after recovery and deduplicates via `InteractionId`; History events double-gated; cache key isolation across users/permission versions/environments/currencies.
