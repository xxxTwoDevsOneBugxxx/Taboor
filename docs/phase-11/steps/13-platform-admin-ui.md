# 1. Step Title
Step 13 — Platform Admin UI

# 2. Objective
Implement the complete Platform Admin Billing UI inside `apps/dashboard` under `Business Management -> Billing` in `AppSidebar`, strictly preserving Taboor's design tokens, typography, layout shell, shared components, EN/AR RTL/LTR support, and zero horizontal overflow at `1440px`.

# 3. Implementation Status
`NOT STARTED`

# 4. Approved Business Requirements
- **Sidebar Navigation:** Expandable `Billing` section under `Business Management` (`Overview`, `Invoices`, `Payments`, `Refunds`, `Account Credits`, `Disputes`, `Reconciliation`, `Automation`, and `Settings` -> `Payment Gateways`, `General Settings`, `Tax & Currency`, `Notifications`).
- **Visual Consistency:** Preserve Ink `#0B4C56`, Deep Teal `#103F4B`, Teal `#159F99`, Soft Teal `#E3F3EE`, Indigo `#6B72CD`, Amber `#F6A253`, Cream `#F5F0E7`, Paper `#FFFDF8`, `Inter Variable` / `Tajawal`, `14px` body, `10px` radius, Lucide icons, `DashboardShell`, `AppSidebar`, `ShellHeader`, `PageHeader`.
- **Reuse Components:** `SummaryCards`, `DataTable`, `DataTableToolbar`, `DataTablePagination`, `ResponsiveRowActions`, `ReportChartCard`, `SettingsWorkspace`, `Dialog`, `ExpandableDialog`, `AlertDialog`, `Sheet`, `Badge`, `Toast`, `Skeleton`, `ExportDialog`.
- **Compact Tables:** Avoid excessive columns and horizontal overflow (explicitly avoid the AR `SubscriptionsTable` overflow).
- **Formatting & Dark Mode:** Use `formatPlatformCurrency` & `formatPlatformDateTime`; remain compatible with existing `.dark` tokens without adding a global dark-mode toggle.
- **Excluded UI:** Tenant Billing UI, Public Checkout UI, Landing/Pricing pages, Mobile Billing UI, Phase 12 Platform Dashboard.

# 5. Verified Existing Repository State
- `sidebarConfig.ts` (L169–173) currently has flat item `{ key: 'billing', url: '/billing', isFuture: true }` inside `platformNavConfig`'s `businessManagement` group; `AppSidebar.tsx` currently renders `collapsible` groups at top level (`SidebarCollapsibleGroup`) vs `flat` groups (`SidebarFlatGroup`). Nested `Billing` sub-items under `Business Management` will require extending `AppSidebar` / `sidebarConfig.ts` cleanly while preserving collapse persistence.
- `DashboardShell.tsx` already provides `p-4 sm:p-6 lg:p-8` (do not double-pad pages).
- `styles.css` defines all exact color/typography/dark-mode tokens; `@base-ui/react` v1.7.0 powers all overlays.

# 6. Proposed Implementation Architecture
- Feature module at `apps/dashboard/src/feature/billing/` (note: existing codebase uses singular `src/feature/`, not `features/`, verified across all 16 existing feature folders): `api/`, `hooks/`, `types/`, `components/`, `__tests__/`.
- Routes under `apps/dashboard/src/routes/_authenticated/_platformAdmin/billing/` (`index.tsx` Overview, `invoices.tsx`, `payments.tsx`, `refunds.tsx`, `credits.tsx`, `disputes.tsx`, `reconciliation.tsx`, `automation.tsx`, `settings.tsx`).
- Dedicated `billing` i18n namespace in `src/locales/{en,ar}/billing.json` + `src/lib/i18n/resources.ts`.
- Shared Axios error extractor; cross-query invalidation (`billingKeys`, `subscriptionKeys`, `tenantKeys`, `reportKeys`).

# 7. Required Database Changes
- None (UI step; consumes backend APIs from Steps 02–12).

# 8. Required Backend Changes
- None (beyond any minor DTO/filter refinements needed by UI tables).

# 9. Required API Contracts
- Consumes `/api/platform/billing/*` endpoints defined in Steps 02–12 & 14.

# 10. Required Frontend Changes
- Update `sidebarConfig.ts` & `AppSidebar.tsx` to support the expandable `Billing` sub-navigation under `Business Management` with permission-based item filtering.
- Build Billing pages & dialogs: Invoice detail/create/void/PDF, Manual Payment & Proof upload, Payment Link modal, Admin Override modal (mandatory reason), Refund modal, Credit Adjustment modal, Dispute/Reconciliation review, Jobs Monitor, and Billing Settings workspace (masking secrets).

# 11. Permissions
- Gate routes, sidebar items, `SummaryCards`, buttons, and `ResponsiveRowActions` with `useHasPlatformPermission('Platform.Billing.*')`.

# 12. Validation Rules
- React Hook Form + Zod schemas mirroring backend FluentValidation rules (mandatory reason lengths, positive amounts, valid file types for proofs).

# 13. State Transitions
- Reflect `Invoice`, `Payment`, `Refund`, `Dispute`, and `Job` states using shared `Badge` semantic variants (`success`, `warning`, `info`, `destructive`, `muted`, `outline`).

# 14. Transaction Boundaries
- Frontend mutation hooks disable submit buttons during `isPending` and invalidate related query caches on success.

# 15. Concurrency Requirements
- Pass `expectedConcurrencyStamp` on mutable operations; handle HTTP `409 Conflict` with localized error toast + automatic query refetch.

# 16. Idempotency Requirements
- Generate/pass client `idempotencyKey` on payment/refund/manual-collection submissions to prevent double-submit duplicates.

# 17. Security Requirements
- Mask gateway secrets in `BillingSettings` forms; never render raw tokens/PANs; enforce server-side auth (UI gating is convenience only).

# 18. Localization Requirements
- 100% EN/AR translated strings in `billing.json` + `navbar.json`; logical CSS (`ms-*`, `me-*`, `ps-*`, `pe-*`, `text-start`) and `.icon-flip`.

# 19. Error Handling
- Shared `AxiosError` parser surfacing backend RFC 7807 / `AppException` validation/conflict messages via `toast.add` and `FieldError`.

# 20. Edge Cases
- Compact table columns (`<= 7–8` columns) verified at `1440×900`, `1280×800`, `768×1024`, and `390×844` in both EN/LTR and AR/RTL without horizontal overflow.
- Loading `Skeleton`, empty states, and permission-denied views consistent across all `/billing/*` routes.

# 21. Dependencies
- Steps 02–12.

# 22. Acceptance Criteria
- All `/billing/*` pages operational, permission-gated, RTL/LTR clean, zero horizontal overflow, dark-mode token compatible, and visually indistinguishable from native Taboor modules.

# 23. Automated Test Plan
- Vitest + React Testing Library + MSW tests for Billing pages, dialogs, permission gating, 409 handling, EN/AR rendering, and `AppSidebar` navigation.

# 24. Regression Test Plan
- Full `vitest run`, `tsc --noEmit`, scoped `eslint`, `vite build`, and `app-sidebar.test.tsx`.

# 25. Expected Affected Files
- `apps/dashboard/src/components/layout/sidebarConfig.ts` & `AppSidebar.tsx`
- `apps/dashboard/src/feature/billing/**`
- `apps/dashboard/src/routes/_authenticated/_platformAdmin/billing/**`
- `apps/dashboard/src/locales/{en,ar}/billing.json` & `navbar.json`

# 26. Explicitly Excluded Functionality
- Tenant Panel Billing UI, Public Checkout UI, Landing/Pricing pages, Mobile UI, Phase 12 Platform Dashboard, new chart libraries.

# 27. Unresolved Decisions
- `PD-04` (tax display breakdown), `PD-08` (final routes).

# 28. External Blockers
- Gateway configuration UI depends on Step 06 Paymob details.

# 29. Implementation Checklist
- [ ] Extend `sidebarConfig.ts` & `AppSidebar.tsx` for nested Billing nav
- [ ] Build `src/feature/billing/` API, hooks, types, and `en/ar` locales
- [ ] Build `/billing/*` routes & dialogs using shared UI primitives
- [ ] Verify EN/LTR & AR/RTL responsiveness (no overflow) and Vitest suite

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Next Step:** Step 14 — Billing Dashboard & Reports.
