# Phase 11 Remediation — Batch 04: Reports, Exports, Localization, Proof Security & Platform Admin UI

**Findings Addressed:** `H5`, `M5`, `H6`, `L2`, Proof Upload Security, Browser UI Review  
**Status:** `IMPLEMENTED & VERIFIED`

## Summary of Changes
1. **Collection Date Attribution & Server-Side Aggregation (`H5`, `M5`):**
   - Updated `GetBillingOverviewQuery` to attribute confirmed collections by `(p.PaidAtUtc ?? p.CreatedAtUtc)` instead of `CreatedAtUtc`, added `TenantId`, `PlanId`, and `MethodKey` filters, and replaced in-memory list loading with SQL `GroupBy`/`SumAsync`/`CountAsync` projections.
   - Added `GetBillingCollectionsReportQuery` (`GET /api/platform/billing/collections-report`) with daily collections/refunds/net breakdown.
2. **Billing Export Provider (`H6`):**
   - Added `BillingExportProvider` (`ModuleKey = "billing"`, `Permissions.Billing.Export`) supporting `payments`, `invoices`, and `refunds` datasets with `SpreadsheetSanitizer.SanitizeText(...)` formula-injection protection.
3. **Proof File Magic-Byte Validation:**
   - Updated `BillingProofStorage.SaveAsync` to verify PDF (`%PDF-`), PNG, JPEG, and WEBP magic-byte headers before persisting uploaded proof files.
4. **Frontend Localization, Filters & Export (`L2`, `M5`, `H6`):**
   - Replaced hardcoded `overdue` in `BillingOverviewPage.tsx` with `t('overview.overdueCount', { count })` in `en/billing.json` and `ar/billing.json` (`{{count}} متأخرة`).
   - Added date range (`fromUtc`/`toUtc`) and `methodKey` filters, localized `SelectValue` labels, and `ExportDialog` integration on `BillingOverviewPage.tsx`.
5. **Live Browser Verification:**
   - Verified against local `Taboor_API` (`https://localhost:7162/api`) and Vite (`https://localhost:3000`) in EN/LTR (`1440x900`) and AR/RTL (`1440x900` and `390x844`) across `/billing` and all sub-pages with 0 console errors and 0 4xx/5xx API failures. Screenshots archived under `artifacts/phase-11-remediation-ui-review/`.

## Verification
- Backend `BillingManualBillingIntegrationTests` -> `ProofSecurity_RejectsSpoofedPdfExtension_WhenMagicBytesAreInvalid` passed; `H5_M5_H6` test verified `PaidAtUtc` attribution, collections report, and `BillingExportProvider`.
- Frontend `npx vitest run src/feature/billing/__tests__/billing-pages.test.tsx` -> **3 passed (3)**.
- `npx tsc --noEmit` -> exit code 0.
