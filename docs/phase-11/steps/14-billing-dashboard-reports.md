# 1. Step Title
Step 14 — Billing Dashboard & Reports

# 2. Objective
Implement the `/billing` Overview Dashboard, Financial Reports (Gross/Net Collections, Outstanding Receivables, Refunds, Failed Payments, Upcoming Renewals, Payment Success Rate, Method Distribution), Tenant Financial History timeline, and Excel/CSV Exports—strictly separated from existing contracted MRCV/ARCV Commercial Reports.

# 3. Implementation Status
`NOT STARTED`

# 4. Approved Business Requirements
- **Separate from Phase 12:** Billing Overview lives inside `/billing` and is separate from Phase 12 Platform Dashboard (`/platform-dashboard`).
- **Metrics:** Gross Collections, Net Collections, Outstanding Receivables, Refunds, Failed Payments, Upcoming Renewals, Payment Success Rate, Payment Method Distribution.
- **Strict Accounting Rules:**
  - Exclude Test Mode transactions from real collections.
  - Do **not** count pending payments, failed payments, complimentary subscriptions, unpaid invoices, or internal account-credit applications as cash collections.
  - Preserve existing MRCV / ARCV / ACV (`GetCommercialReportQuery`) as contracted commercial values; never silently redefine them as collected revenue.
  - Multi-currency amounts must not be summed across currencies without explicit conversion.
- **Filters:** Date range, Tenant, Plan, Payment Method, Payment Status, Currency, Gateway.
- **Tenant Billing History:** Chronological timeline of invoices, receipts, payments, attempts, refunds, credit notes, credit movements, balances, masked payment methods.
- **Exports:** Excel & CSV via existing `ExportDialog` / `ExportsController` respecting filters, permissions, and excluding confidential payment data.

# 5. Verified Existing Repository State
- `GetCommercialReportQuery.cs` computes contracted MRCV/ARCV/ACV in `EGP`.
- `ExportsController.cs` + `IExportDatasetProvider` + `ExportDialog.tsx` provide synchronous Excel/CSV exports with row limits (`25,000` Excel, `50,000` CSV).
- `ReportPeriodToolbar`, `ReportKpiGrid`, and `ReportChartCard` (custom inline SVG) exist in `src/feature/reports/components/`.

# 6. Proposed Implementation Architecture
- Backend queries in `Taboor_Application/Features/Billing/Reports/` using `ReportDateRangeResolver` (platform timezone / Cairo DST-safe) and strict `FinancialEnvironment.Live` filtering.
- Register new `IExportDatasetProvider`s for Billing datasets (Invoices, Payments, Refunds, Collections Report).
- Frontend `/billing` overview route reusing `ReportPeriodToolbar`, `ReportKpiGrid`, `ReportChartCard` (SVG), and `ExportDialog`.

# 7. Required Database Changes
- Read-optimized composite indexes on `(Environment, Status, PaidAtUtc)`, `(Currency, IssuedAtUtc)`, etc., if needed for report queries.

# 8. Required Backend Changes
- `GetBillingOverviewQuery`, `GetBillingCollectionsReportQuery`, `GetTenantBillingHistoryQuery`, plus `IExportDatasetProvider` implementations.

# 9. Required API Contracts
- `GET /api/platform/billing/overview`
- `GET /api/platform/billing/reports/collections`
- `GET /api/platform/billing/tenants/{tenantId}/history`
- `POST /api/exports/download` (`moduleKey`: `billing.invoices`, `billing.payments`, `billing.collections`, etc.).

# 10. Required Frontend Changes
- `/billing` Overview page + Tenant Billing History drawer/tab + `ExportDialog` integration.

# 11. Permissions
- `Platform.Billing.View`, `Platform.Billing.Export`.

# 12. Validation Rules
- Require explicit `Currency` filter or group totals per currency when multiple currencies exist; validate date ranges via `ReportDateRangeResolver`.

# 13. State Transitions
- Read-only reporting queries (`.AsNoTracking()`).

# 14. Transaction Boundaries
- Read-only queries; no mutations.

# 15. Concurrency Requirements
- Consistent snapshot reads; export row limits (`25,000` Excel / `50,000` CSV) enforced without silent truncation.

# 16. Idempotency Requirements
- Read-only queries are naturally idempotent.

# 17. Security Requirements
- Never include raw gateway tokens, HMAC payloads, or card credentials in reports or exports; enforce `Platform.Billing.Export`.

# 18. Localization Requirements
- EN/AR KPI labels, chart tooltips, export column headers, and currency/date formatting (`platform-format.ts`).

# 19. Error Handling
- `AppException.Validation` when export exceeds synchronous row limits or invalid date range.

# 20. Edge Cases
- Same-period full refund vs. cross-period refund impact on Net Collections (`PD-05`).
- Complimentary and zero-priced invoices showing `0` in cash collections while remaining visible in commercial/invoice filters.

# 21. Dependencies
- Steps 01–13; `PD-05`, `PD-06`.

# 22. Acceptance Criteria
- Financial totals match verified live collections with zero double-counting, Test Mode excluded, MRCV/ARCV untouched, and Excel/CSV exports verified.

# 23. Automated Test Plan
- Integration tests asserting exact Gross/Net/Outstanding/Refund/SuccessRate math across Live, Test, Failed, Complimentary, Credit-Applied, and Partial-Payment fixtures.

# 24. Regression Test Plan
- Existing `ReportsController` (`CommercialReport`) and `ExportsController` tests.

# 25. Expected Affected Files
- `Taboor_Application/Features/Billing/Reports/`
- `Taboor_Application/Features/Exports/Providers/`
- `apps/dashboard/src/feature/billing/` & `routes/_authenticated/_platformAdmin/billing/index.tsx`

# 26. Explicitly Excluded Functionality
- Phase 12 Platform Dashboard (`/platform-dashboard`), Tenant Panel financial reports, PDF/Word exports for large raw ledgers if out of scope.

# 27. Unresolved Decisions
- **`PD-05`:** Exact accounting treatment of chargebacks, gateway fees, taxes, and adjustments in Gross/Net Collections.
- **`PD-06`:** Account credit source accounting treatment.

# 28. External Blockers
- Stakeholder accounting sign-off on `PD-05` and `PD-06`.

# 29. Implementation Checklist
- [ ] Resolve `PD-05` and `PD-06`
- [ ] Implement Billing Overview, Collections Report & Tenant History queries
- [ ] Implement Billing `IExportDatasetProvider`s
- [ ] Build `/billing` Overview UI with SVG charts & `ExportDialog`
- [ ] Write financial accuracy & export tests

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Next Step:** Step 15 — Final Audit & Hardening.
