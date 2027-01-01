# Taboor — Phase 12: Metric Definitions

All six default Platform Owner Summary Metrics are mapped to **actual verified repository sources**. **No Phase 11 billing calculations or shared reporting logic are modified.**

| # | Metric | Time Scope | Source Entity / Table | Authoritative Definition / Source | Permission Gate | Status |
|---|---|---|---|---|---|---|
| 1 | **Active Tenants** | `Now` (Stock) | `Tenants` | `GetTenantSummaryQuery.cs:22` (`!x.IsDeleted && x.Status == TenantStatus.Active`) | `Platform.Tenants.View` | `VERIFIED IN SOURCE` |
| 2 | **Active Paid Subscriptions** | `Now` (Stock) | `TenantSubscriptions` | **Dashboard-specific safe read-only query** (see below): `!s.Tenant.IsDeleted && s.Status == Active && s.StartDate <= utcNow && s.EndDate > utcNow && s.AgreedPrice > 0m` (`UX_TenantSubscriptions_Tenant_ActiveOrTrialing` DB invariant) | `Platform.Subscriptions.View` | `VERIFIED IN SOURCE` *(shared `GetCommercialReportQuery.cs:78` unchanged)* |
| 3 | **Active Trials** | `Now` (Stock) | `TenantSubscriptions` | `!s.Tenant.IsDeleted && s.Status == Trialing && s.StartDate <= utcNow && (s.TrialEndsAt ?? s.EndDate) > utcNow` (excludes future-dated trials) | `Platform.Subscriptions.View` | `VERIFIED IN SOURCE` |
| 4 | **Monthly Recurring Contracted Value (MRCV)** | `Now` (Stock) | `TenantSubscriptions` | `GetCommercialReportQuery.cs:29-35, 83` (`Yearly -> AgreedPrice / 12m`, rounded away-from-zero 2dp; `Trialing` or `<= 0` -> `0m`), grouped per currency | `Platform.Reports.ViewCommercial` | `VERIFIED IN SOURCE` |
| 5 | **Net Collections** | Selected Period (`7d`/`30d`/`90d`) | `BillingPayments`, `BillingRefunds` | `GetBillingOverviewQuery.cs:79-139`: **`Net Collections = Gross Collections - Confirmed Refunds`** (`PaidAtUtc ?? CreatedAtUtc` for `Succeeded\|PartiallyRefunded\|Refunded`; `ConfirmedAtUtc` for `RefundStatus.Confirmed`; excludes `Complimentary`/`FreePlan`; does **not** subtract disputes; does **not** double-count refunds/credits) | `Platform.Billing.View` | `VERIFIED IN SOURCE` |
| 6 | **Outstanding Balance** | `Now` (Stock) | `BillingInvoices` | `GetBillingOverviewQuery.cs:141-163` (`Sum(OutstandingBalance)` for `Unpaid \| PartiallyPaid \| Overdue`, env & currency isolated; excludes `Draft`/`Void`) | `Platform.Billing.View` | `VERIFIED IN SOURCE` |

## Active Paid Subscriptions — Verified DB Invariant & Authoritative Query

- **Database Invariant (`VERIFIED IN SOURCE`):** `TenantSubscriptionConfiguration.cs:134-137` enforces the filtered unique index **`UX_TenantSubscriptions_Tenant_ActiveOrTrialing`** on `TenantId` WHERE `[Status] IN ('Active', 'Trialing', 'PastDue')`. Overlapping active, trialing, or past-due subscriptions for the same tenant are therefore **prevented at the SQL Server level**.
- **Lifecycle Behavior (`VERIFIED IN SOURCE`):**
  - **Scheduled cancellation (`CancelAtPeriodEnd == true`):** Keeps `Status == SubscriptionStatus.Active` until `EndDate` elapses or cancellation executes; remains valid while `EndDate > utcNow`.
  - **Expiry / Cancellation:** Transitions to `Expired` or `Canceled` (`TenantSubscription.cs:688, 710-719`); excluded automatically.
  - **Renewals:** Mutates `StartDate`/`EndDate` in place and rotates `CurrentEntitlementId` (`TenantSubscription.cs:751-756`); historical terms move to `TenantSubscriptionTermHistories`.
  - **Future-dated records:** Guarded explicitly by `s.StartDate <= utcNow`.
- **Authoritative Dashboard Query (leaves shared `GetCommercialReportQuery.cs:78` and Phase 11 unchanged):**
  - `!s.Tenant.IsDeleted && s.Status == SubscriptionStatus.Active && s.StartDate <= utcNow && s.EndDate > utcNow && s.AgreedPrice > 0m`
  - Counts active paid subscriptions directly (no artificial `GroupBy().First()` heuristic that could drop a record in non-indexed test environments; `UX_TenantSubscriptions_Tenant_ActiveOrTrialing` guarantees at most 1 per tenant in SQL Server).
  - **Excludes:** Free subscriptions, zero-value subscriptions (`AgreedPrice <= 0m`), expired subscriptions (`EndDate <= utcNow`), future-start subscriptions (`StartDate > utcNow`), canceled/expired historical records, `PastDue` (grace-period), and `Trialing` subscriptions.
- **Required Edge-Case Tests (Step 03):** (1) Active paid (`AgreedPrice > 0m`, valid window) counted; (2) Free/zero-value (`AgreedPrice == 0m`) excluded; (3) Expired (`EndDate <= utcNow`) excluded; (4) `CancelAtPeriodEnd == true` with `EndDate > utcNow` included; (5) `Canceled` outside valid period excluded; (6) Future `StartDate > utcNow` excluded; (7) `Trialing` and `PastDue` excluded; (8) Soft-deleted tenant excluded; (9) In-place renewal does not double-count; (10) `UX_TenantSubscriptions_Tenant_ActiveOrTrialing` verified on SQL Server.

## Net Collections — Preserved Phase 11 Formula

`Net Collections = Gross Collections - Confirmed Refunds` (`GetBillingOverviewQuery.cs:79-139`):
- Uses authoritative `BillingPayments` and `BillingRefunds` rows only.
- Respects selected `BillingEnvironment` (`Test` vs `Live`) and `Currency`.
- Does **not** subtract disputes automatically.
- Does **not** double-count refunds or account credits.
- Does **not** introduce a new financial calculation engine.

## Mandatory Multi-Currency Isolation Rules

- **Never** aggregate `EGP` and `USD` (or any two distinct currencies) into a single monetary total without an approved exchange-rate source.
- Every monetary widget **must** display its ISO-4217 currency code beside the value.
- Currency selection and filtering must remain consistent across all related financial widgets on the page.
- In the absence of an approved exchange-rate source, return **separate per-currency values** (`IReadOnlyList<CurrencyMetricValueDto>`) — never invent or estimate exchange rates.

## Verified Source Limitations (Documented — NOT Modified in Step 01)

1. **`GetCommercialReportQuery.cs:78`:** Does not filter `AgreedPrice > 0m` (addressed for the Dashboard via the dashboard-specific safe query above; shared Report query intentionally left unchanged).
2. **Timezone alignment (`GetBillingOverviewQuery.cs:47-48`):** Uses rolling UTC `toUtc.AddDays(-30)` when `FromUtc`/`ToUtc` are null. Step 03 will pass explicit Cairo-resolved `fromUtc`/`toUtc` from `ReportDateRangeResolver.Resolve(..., timeZoneId: loc.DefaultTimeZone)`.
3. **Upcoming renewals soft-delete filter (`GetBillingOverviewQuery.cs:167-175`):** Omits `!s.Tenant.IsDeleted`. Documented for awareness; Phase 11 query left untouched.
4. **Disabled Live mode (`PD-12-04`):** While Live gateway configuration is disabled, `Net Collections` and `Outstanding Balance` return `state: "Unavailable"` in `Live` mode — **never `0`**.
5. **Historical Data:** Pre-Phase-11 subscriptions are never synthesized into historical collections.
