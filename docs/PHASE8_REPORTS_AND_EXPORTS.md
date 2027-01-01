# Taboor — Phase 8: Platform Reports, Analytics & Centralized Export System

## 1. Reports Architecture
Phase 8 follows Taboor's Vertical Slice Architecture (VSA) + CQRS (`MediatR`) + Clean Architecture boundaries:
- **API**: `ReportsController` (`/api/platform/reports/*`) and `ExportsController` (`/api/exports/metadata/{moduleKey}`, `POST /api/exports/download`), protected by `PermissionAuthorizationHandler` and `AnalyticsActivityFilter`.
- **Application**: `Taboor_Application/Features/Reports/` (`Landing`, `Tenants`, `Subscriptions`, `Plans`, `Users`, `Features`, `Commercial`) and `Taboor_Application/Features/Exports/` (`Commands/DownloadExportCommand`, `Queries/GetExportMetadataQuery`, `Providers`, `Common`).
- **Infrastructure**: `AnalyticsInstrumentationService`, `SkiaChartRenderer`, and format generators (`CsvExportFileGenerator`, `ExcelExportFileGenerator`, `PdfExportFileGenerator`, `WordExportFileGenerator`).
- **Frontend**: `apps/dashboard/src/feature/reports/`, `apps/dashboard/src/feature/exports/`, and independent routes under `/platform-reports/*`.

## 2. Metric Definitions & Calculation Formulas
- **Tenants Report**:
  - `Total Companies`, `Active Companies`, `Pending Companies`, `Suspended Companies`: current non-deleted tenant state counts.
  - `New Companies`: tenants created within `[StartUtc, EndUtcExclusive)`.
  - `Company Growth Rate`: `((CurrentNew - PreviousNew) / PreviousNew) * 100`; returns `Unavailable` when `PreviousNew == 0`.
  - `Branch Size Ranges`: `0`, `1`, `2-5`, `6-20`, `20+`.
- **Subscriptions Report**:
  - `Active`, `Trialing`, `Expired`, `Canceled`, `PastDue`: current subscription states.
  - `Scheduled Cancellations`: `Status == Active && CancelAtPeriodEnd == true`.
  - `Expiring Soon`: active/trialing subscriptions with `EndDate <= utcNow.AddDays(14)`.
- **Plans & Quota Utilization Report**:
  - Evaluates each active/trialing tenant's **contracted subscription snapshot limits** (`TenantSubscription.*Snapshot`, not live `Plan` edits) against actual usage (`BranchesCount`, `ServicesCount`, `MembersCount`).
  - Unimplemented operational counters (`MaxStaffPerBranch`, `MaxCounters`, `MaxCountersPerBranch`, `MaxMonthlyTickets`, `MaxMonthlyAppointments`) explicitly report `Unavailable`.
  - `Approaching`: usage `>= approachingThresholdPercent` (default `80%`) and `< 100%`; `Exceeded`: usage `>= 100%`.
- **Users Report**:
  - `Account Lifecycle`: `Total`, `Active`, `Blocked`, `Unconfirmed`, `Deleted`, `New Users`.
  - `Authenticated Engagement`: `DAU`, `WAU`, `MAU`, `Returning Users`, `User Return Rate` derived from `UserDailyActivities`.
- **Features Report**:
  - Excludes `Planned` and `Retired` features from operational adoption denominators.
  - Distinguishes `Entitled` (subscription snapshot), `Permitted` (after global/tenant/branch resolution), and `Using` (`FeatureDailyUsages`).
- **Commercial Report**:
  - `Estimated MRR Equivalent (EGP)`: `Monthly` agreed price + (`Yearly` agreed price / `12`).
  - `Estimated ARR Equivalent (EGP)`: `MRR * 12`.
  - **Contractual Boundary**: Excludes trial subscriptions and explicitly states values are contracted recurring equivalents in `EGP`, **not** collected cash revenue, invoices, or cash flow.

## 3. Historical Coverage Limitations & Current-State vs Historical Metrics
- Engagement (`UserDailyActivities`) and feature adoption (`FeatureDailyUsages`) instrumentation began at Phase 8 deployment (`AnalyticsCoverageStates.StartedAtUtc`).
- Periods starting before `StartedAtUtc` report `HasFullPeriodCoverage = false` with an explicit UI notice, and historical intervals without instrumentation return `Unavailable` rather than fabricated numbers.
- Current-state metrics (e.g., `Total Companies`, `Active Subscriptions`) reflect live database state; period metrics (`New Companies`, `DAU`, `New Subscriptions`) support previous-period comparison (`Compare = true`).

## 4. Date & Timezone Rules (`Africa/Cairo`)
- `ReportDateRangeResolver` resolves all presets (`Today`, `Last7Days`, `Last30Days`, `Last90Days`, `ThisMonth`, `LastMonth`, `ThisYear`, `AllTime`, `Custom`) in `Africa/Cairo`.
- Egypt's spring-forward DST transition skips `00:00` (`IsInvalidTime == true`). `CairoStartOfDayToUtc` advances past invalid local times (`local = local.AddMinutes(30)`) to avoid `ArgumentException`.

## 5. User Engagement & Feature Adoption Instrumentation
- `AnalyticsActivityFilter` records at most one `UserDailyActivity` row per `(UserId, ActivityDateCairo)` (deduplicated via `IMemoryCache` + DB `ExecuteUpdateAsync` + unique index fallback).
- Excludes unauthenticated requests, failed responses (`StatusCode >= 400`), auth token refreshes (`/api/Auth/refresh-token`, `/api/Auth/csrf-token`), and intentional view tracking (`/api/platform/history/views`).
- `FeatureDailyUsage` records deduplicated daily tenant usage at actual backend enforcement points (`CreateBranchCommandHandler`, `CreateServiceCommandHandler`, `UpdateMyTenantCommandHandler`).

## 6. Centralized Export Engine & Library Licenses
- **Architecture**: `IExportDatasetProvider` (13 providers: 6 reports + 7 admin modules: `Roles`, `Users`, `Plans`, `Tenants`, `Subscriptions`, `History`, `Features`) + `IExportFileGenerator` (4 formats).
- **Selected Libraries (all MIT)**:
  - `ClosedXML` (`0.105.0`, MIT) — Excel `.xlsx`
  - `DocumentFormat.OpenXml` (`3.3.0`, MIT) — Word `.docx`
  - `SkiaSharp` (`3.119.0`, MIT) & `SkiaSharp.HarfBuzz` (`3.119.0`, MIT) — PDF `.pdf` + embedded PNG charts
  - Built-in UTF-8 BOM writer — CSV `.csv`
- **Arabic & RTL Rendering**:
  - **CSV**: UTF-8 BOM (`0xEF 0xBB 0xBF`) + RFC 4180 quoting + `SpreadsheetSanitizer` formula-injection neutralization (`'=` / `'+` / `'-` / `'@` / tab / CR).
  - **Excel**: `RightToLeft` worksheet property enabled for `ar`, native numeric/date cell types, auto-fit column widths, `SpreadsheetSanitizer` text neutralization, separate Summary / Data / Charts sheets.
  - **PDF**: `SkiaSharp.HarfBuzz` with `Tajawal` font for Arabic glyph shaping, RTL table column ordering, repeated headers on multi-page tables, page numbering, and Taboor branding.
  - **Word**: Native editable OOXML `<w:tbl>` / `<w:p>` elements with `<w:bidi/>` / `<w:rtl/>` for Arabic, headers/footers, page numbers, and embedded chart images when `IncludeCharts = true`.

## 7. Direct-Download Delivery, Row Limits & Hosting Boundaries
- **Synchronous Direct Download**: Clicking **Download** (`تنزيل`) in `<ExportDialog />` posts directly to `POST /api/exports/download` (`DownloadExportCommand`), generates the requested file in memory during the HTTP request, and returns a binary file response (`FileContentResult`) with `Content-Type` and `Content-Disposition` (exposed via CORS). The browser downloads the file immediately without background queues, polling, or server-side file retention.
- **Format-Specific Maximum Row Limits**: To protect shared hosting memory and HTTP timeouts, limits are enforced **before and after** dataset assembly with a localized validation error (never silently truncated):
  - **PDF (`.pdf`)**: **2,000 rows**
  - **Word (`.docx`)**: **2,000 rows**
  - **Excel (`.xlsx`)**: **25,000 rows**
  - **CSV (`.csv`)**: **50,000 rows**
- **Request Cancellation & Cleanup**: Cancellation tokens propagate through EF Core queries and file generators; closing the dialog aborts the in-flight `AbortController` request and releases temporary browser object URLs (`URL.revokeObjectURL`).
- **MonsterASP / RunASP.net IIS Hosting Notes**:
  - Exports execute within the HTTP request lifecycle, so IIS request timeouts and shared app-pool memory ceilings apply. Datasets exceeding the format limits require narrowing filters or exporting `CurrentPage`.
  - No server-side export directory persistence or shared storage is required.

## 8. Security, Permissions & Audit Integration
- **Permissions**: 8 `Platform.Reports.*` permissions + 7 `Platform.<Module>.Export` permissions.
- **Permission & Column Validation**: Module access and selected columns (`RequiredSensitivePermission`) are validated before dataset generation and revalidated immediately before returning the file response. Even `PlatformAdmin` cannot request invalid/nonexistent column keys.
- **Injection & Error Hygiene**: User-entered values are neutralized against spreadsheet formula injection (`SpreadsheetSanitizer`), filenames are sanitized, and unexpected generation failures return a generic localized error without leaking internal paths or stack traces.
- **Audit Logging**: Intentional views (`ReportsLandingViewed`, `ReportViewed`) use idempotent `InteractionId`. Successful exports record `ReportExported` or `ModuleExported` in `AuditLogs` (with `delivery: direct_download`, format, scope, date range, authorized columns, and exported row count) only after file generation and permission revalidation succeed. Failed or canceled requests never emit success events.

## 9. Platform Admin Sidebar Reorganization
- Centralized in `apps/dashboard/src/components/layout/sidebarConfig.ts` and `AppSidebar.tsx`:
  - **Overview** (`نظرة عامة`): Reports & Analytics (`/platform-reports`, future Dashboard entry prepared)
  - **Business Management** (`إدارة الشركات`): Tenants, Plans, Subscriptions (future Billing & Payments entry prepared)
  - **Access Management** (`إدارة الوصول`): Users, Roles & Permissions
  - **Platform Management** (`إدارة المنصة`): Feature Flags, History, Support Tickets, Platform Settings
- Groups default to expanded, persist collapse preferences in `localStorage` (`taboor.sidebar.platformGroups`), auto-expand when navigating to a child route, hide unauthorized items and empty groups, and support compact icon-only mode with separators and tooltips.

## 10. Migrations & Verification Commands
- **Phase 8 Migrations**:
  1. `20261212003357_AddReportsAndExportsPhase8`: Adds `UserDailyActivities`, `FeatureDailyUsages`, and `AnalyticsCoverageStates` instrumentation tables (originally also created `ExportJobs`).
  2. `20261213173012_RemoveExportJobsDirectDownload`: Drops the obsolete `ExportJobs` table while preserving all analytics instrumentation, `AuditLogs`, and existing application data.
- **Apply Migrations Locally** (PMC, Default Project `Taboor_Infrastructure`):
  ```powershell
  Update-Database -Project Taboor_Infrastructure -StartupProject Taboor_API
  ```
  *(Or via CLI: `dotnet ef database update --project apps/api/Taboor_Infrastructure --startup-project apps/api/Taboor_API`)*
- **Verify Solution & Tests**:
  ```powershell
  dotnet build apps/api/Taboor.slnx
  dotnet test apps/api/Taboor.slnx --no-build
  ```
- **Verify Frontend**:
  ```powershell
  Set-Location apps/dashboard
  npx tsc --noEmit
  npx vitest run
  npm run build
  ```
