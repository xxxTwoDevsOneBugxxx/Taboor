# Taboor — Phase 12 / Step 03: Dashboard Backend APIs & Metrics Aggregation

> **Status:** `ACCEPTED WITH NON-BLOCKING OBSERVATIONS` *(pending final owner sign-off)*  
> **Branch:** `feature/platform-dashboard`  
> **Scope:** Backend-only read-only Platform Dashboard APIs (`GET /api/platform/dashboard/{summary,actions,trends,activity,health}`), fail-closed Test Preview audit, strict Live/Test & multi-currency isolation, Cairo date range resolution, and automated tests.  
> **Database Migrations:** **None** (reuses existing schema and `UX_TenantSubscriptions_Tenant_ActiveOrTrialing` invariant).
> **Verification:** `dotnet build apps/api/Taboor.Tests/Taboor.Tests.csproj --no-restore` (`0 Warning(s), 0 Error(s)`); `PlatformDashboardTests` (`49/49` effective on real SQL Server LocalDB: `48/49` full run + `1/1` rerun after `Live = 2` alias assertion fix); EF Core `has-pending-model-changes`: none.
> **Remediated Blockers:**
> - **A-01a (Mandatory Test Preview InteractionId):** Removed the actor/section/UTC-minute fallback ID from `PlatformDashboardHelpers.TryRecordTestPreviewAuditAsync`; helper fails closed when `InteractionId` is null/empty/whitespace-only. Added `IsTestEnvironment` (supporting both `"Test"` and numeric alias `"1"`) and enforced non-whitespace `InteractionId` in `Summary`, `Actions`, and `Trends` validators when `Environment` is `Test` (HTTP 400).
> - **Trends SQL Aggregation & Activity Keyset Scanning:** Pushed `SubscriptionDistribution` grouping and hourly `(Year, Month, Day, Hour)` buckets for `TenantGrowth`/payments/refunds into SQL; replaced fixed `.Take(50)` in Activity with bounded keyset scanning (`10 × 50`).
> - **P11 (Activity Environment Isolation):** Billing-module events are strictly filtered in-memory via `MetadataJson`/`NewValuesJson` `Environment` matching `env` (fail-closed for unscoped/ambiguous Billing events; `MetadataJson`/`NewValuesJson` never exposed). Non-Billing global events carry `EnvironmentScope = "Global"`.
> - **P12 (Cancellation Propagation):** Added `catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }` across all 5 handlers and `PlatformDashboardHelpers.TryRecordTestPreviewAuditAsync`.
> - **P13 (Unsupported Currency in Actions):** `GetPlatformDashboardActionsQuery` now enforces `currencySupported` (including ISO-4217 allowlist check in `ResolveCurrency`) and returns `Unavailable`/`UNSUPPORTED_CURRENCY` for Billing without breaking Support actions.
> - **Active Trials & Hardening:** Added `s.StartDate <= utcNow` to `ActiveTrials`; hardened `Actions` envelope to `Stale` when Test Preview audit fails alongside Support actions; wired optional `IHistoryLocalizer` for Activity titles. Note: `Payment Success Rate` remains in `GetBillingOverviewQuery` and is not one of the 6 Dashboard Summary Cards.

## 1. Endpoints Implemented (`PlatformDashboardController`)

Base route: `api/platform/dashboard`, `[Authorize(Policy = Permissions.Dashboard.View)]`.

| Endpoint | Query Slice | Key Parameters |
|---|---|---|
| `GET /api/platform/dashboard/summary` | `GetPlatformDashboardSummaryQuery` | `period`, `environment`, `currency`, `interactionId`, `previousEnvironment` |
| `GET /api/platform/dashboard/actions` | `GetPlatformDashboardActionsQuery` | `environment`, `currency`, `limit` (`1..20`), `interactionId`, `previousEnvironment` |
| `GET /api/platform/dashboard/trends` | `GetPlatformDashboardTrendsQuery` | `period`, `environment`, `currency`, `interactionId`, `previousEnvironment` |
| `GET /api/platform/dashboard/activity` | `GetPlatformDashboardActivityQuery` | `limit` (`1..5`), `environment` |
| `GET /api/platform/dashboard/health` | `GetPlatformDashboardHealthQuery` | None (`includeStorageWriteProbe: false`) |

## 2. History Registry Registration

- Added `HistoryEventKeys.DashboardTestPreviewAccessed = "Dashboard.TestPreviewAccessed"` in `HistoryKeys.cs`.
- Registered in `HistoryEventRegistry.cs` with `HistoryActionKeys.View`, `HistoryModuleKeys.Billing`, `HistoryScope.Platform`, `Permissions.Billing.View`, `isViewEvent: true`.

## 3. Fail-Closed Test Preview Audit Policy

- Reuses `IAuditLogService.WriteViewIfAbsentAsync` via `PlatformDashboardHelpers.TryRecordTestPreviewAuditAsync` with **mandatory caller-supplied `InteractionId`** (no fallback ID generation).
- On deduplication (`WriteViewIfAbsentAsync` returns `false`), verifies persisted row matches `Dashboard.TestPreviewAccessed`, expected actor, `InteractionId`, `ActionKey == "view"`, `Scope == Platform`, and `ModuleKey == Billing`; fails closed otherwise.
- Persists audit event **before** returning Test financial data on `summary`, `actions`, and `trends`.
- On persistence failure, returns `State = "Error"`, `ReasonCode = "AUDIT_PERSISTENCE_FAILED"`, `Data = null` for Test financial sections only; non-billing widgets continue functioning normally.
- Deduplicates via `InteractionId`; never logs API keys, credentials, payment tokens, card data, or HMAC secrets.

## 4. Metric & Data Isolation Rules

- **Active Paid Subscriptions:** `!s.Tenant.IsDeleted && s.Status == Active && s.StartDate <= utcNow && s.EndDate > utcNow && s.AgreedPrice > 0m` (verified `UX_TenantSubscriptions_Tenant_ActiveOrTrialing` invariant).
- **Net Collections:** `Gross Collections - Confirmed Refunds` (preserved Phase 11 formula; disputes not subtracted; complimentary/free excluded).
- **Live Disabled:** Returns `State = "Unavailable"`, `ReasonCode = "LIVE_MODE_DISABLED"`, `Data = null` — never `0`.
- **Multi-Currency:** Separate `CurrencyMetricValueDto` entries per ISO-4217 currency; never aggregates distinct currencies.
- **Date Range:** Explicit Cairo-resolved `FromUtc`/`ToUtc` from `ReportDateRangeResolver`.
