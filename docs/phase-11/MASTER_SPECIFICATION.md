# Taboor — Phase 11: Billing & Payments Master Specification

---

## 1. Product Context

**Taboor (طابور)** is a bilingual (English / Arabic, LTR / RTL), multi-tenant SaaS platform for **Smart Queue Management & Appointment Management**.

- **Target Businesses (`BusinessCategory` in `apps/api/Taboor_Domain/Entities/BusinessCategory.cs`, L6–16):** Clinics, medical centers (`Healthcare`), salons, auto repair workshops, offices, service centers, `Banking`, `Telecommunications`, `Government` service organizations, `Retail`, `Restaurants`, and `Other`.
- **Billing Boundary:** Phase 11 exclusively covers **B2B SaaS payments made by tenant businesses to Taboor** for platform subscriptions. It does **not** cover marketplace payments, appointment payments, or payments between end-customers and tenant businesses.

---

## 2. Verified Repository Baseline (`development` Branch)

Inspected directly against the `development` branch:

- **Latest EF Core Migration:** `20261215191342_AddPhase10OperationsAndPublishing` (in `apps/api/Taboor_Infrastructure/Migrations/`).
- **Completed Platform Admin Phases:** Phases 1–10 are implemented in the codebase (Auth, Roles & Permissions, Users, Plans, History & Audit Logs, Tenants, Subscriptions, Feature Flags & Entitlements, Reports & Direct-Download Exports, Support Tickets & Notifications, and Platform Settings).
- **Existing Plans & Subscriptions State:**
  - `Plan` (`Taboor_Domain/Entities/Plan.cs`) & `PlanPrice` (`Taboor_Domain/Entities/PlanPrice.cs`): `BillingCycle` (`Monthly = 1`, `Yearly = 2`), `Amount` (`decimal(18,2)` >= 0), `Currency` (3-letter ISO 4217, default `"EGP"`), 9 nullable `PlanResourceLimits`.
  - `TenantSubscription` (`Taboor_Domain/Entities/TenantSubscription.cs`): Commercial snapshot (`PlanId`, `PlanPriceId`, `AgreedPrice`, `Currency`, `PlanNameSnapshot`, `BillingCycle`, 9 `Max*` limits, `TermsCapturedAt`), `Status` (`Trialing = 1`, `Active = 2`, `PastDue = 3`, `Canceled = 4`, `Expired = 5`), `AutoRenew`, `CancelAtPeriodEnd`, `WasTrial`, `ExternalSubscriptionId`, `ConcurrencyStamp`.
  - Filtered unique index `UX_TenantSubscriptions_Tenant_ActiveOrTrialing` (`TenantSubscriptionConfiguration.cs`, L119–122) enforces at most one `Active` or `Trialing` subscription per tenant.
  - `TenantSubscriptionTermHistory` (`Taboor_Domain/Entities/TenantSubscriptionTermHistory.cs`) stores immutable term snapshots across lifecycle events.
  - `SubscriptionAccessPolicy` (`Taboor_Application/Features/Subscriptions/Common/SubscriptionAccessPolicy.cs`) & `TenantContext` (`Taboor_Infrastructure/Services/TenantContext.cs`) enforce `Normal` / `Restricted` / `Denied` access at request time.
  - `SubscriptionLifecycleBackgroundService` (`Taboor_Infrastructure/Services/SubscriptionLifecycleBackgroundService.cs`) runs bounded-batch sweeps using SQL Server `sp_getapplock` (`Taboor_SubscriptionLifecycleSweep`).
  - `SubscriptionLockHelper` (`Taboor_Application/Features/Subscriptions/Common/SubscriptionLockHelper.cs`) enforces deterministic lock order: `Tenant -> Plan(s) sorted by Id -> TenantSubscription`.
  - `GetCommercialReportQuery` (`Taboor_Application/Features/Reports/Queries/GetCommercialReport/GetCommercialReportQuery.cs`) calculates contracted recurring value (**MRCV**, **ARCV**, **ACV**) in `EGP` excluding trials and cash collections.
  - **Existing Financial Entities:** None. Zero `Invoice`, `Payment`, `Transaction`, `Receipt`, `Refund`, `CreditNote`, `AccountCredit`, `Dispute`, or `Webhook` tables/services exist. Only `TenantSubscription.ExternalSubscriptionId` and `RenewTenantSubscriptionCommand.ExternalPaymentId` exist as optional reference strings.
- **Existing Hosting & Infrastructure Constraints:**
  - Deployed to **MonsterASP / RunASP.net shared IIS** (`.github/workflows/deploy-api.yml`, `site86834-WebDeploy.pubxml`).
  - Shared IIS recycles idle worker processes; `BackgroundService` loops do not run while idle. All sweepers require startup catch-up, `sp_getapplock`, and request-time access enforcement.
  - Caching uses in-process `IMemoryCache` with DB version checks (no Redis / distributed broker).
  - Synchronous PDF/Word/Excel/CSV exports (`ExportsController`) enforce row limits (`2,000` PDF/Word, `25,000` Excel, `50,000` CSV) using `SkiaSharp` + `SkiaSharp.HarfBuzz` (MIT), `DocumentFormat.OpenXml` (MIT), and `ClosedXML` (MIT).
- **Existing Frontend Baseline (`apps/dashboard`):**
  - React 19, TypeScript, Vite, TanStack Router, TanStack Query, Tailwind CSS v4, `shadcn` (`base-nova`, `@base-ui/react` v1.7.0), `react-hook-form` + `zod`, `lucide-react`, `axios`, `react-i18next` (EN/AR, LTR/RTL).
  - Brand tokens in `apps/dashboard/src/styles.css`: Ink `#0b4c56`, Deep Teal `#103f4b`, Teal `#159f99`, Soft Teal `#e3f3ee`, Indigo `#6b72cd`, Amber `#f6a253`, Cream `#f5f0e7`, Paper `#fffdf8`; fonts `Inter Variable` / `Tajawal`; base radius `10px`; `.dark` CSS variables defined (no runtime dark-mode toggle UI).
  - Reserved sidebar item: `billing` (`/billing`, `isFuture: true`) in `apps/dashboard/src/components/layout/sidebarConfig.ts` (L169–173).
  - Reusable UI: `DashboardShell`, `AppSidebar`, `ShellHeader`, `PageHeader`, `SummaryCards`, `DataTable`, `DataTableToolbar` (`@container/toolbar`), `DataTablePagination`, `ResponsiveRowActions`, `ReportChartCard` (custom SVG), `SettingsWorkspace`, `Dialog`, `ExpandableDialog`, `AlertDialog`, `Sheet`, `Badge`, `Toast`, `Skeleton`, `ExportDialog`.

---

## 3. Technology Stack (Mandatory Preservation)

### Backend
- .NET 10, ASP.NET Core, Entity Framework Core, SQL Server (`IApplicationDbContext`, Central Package Management in `Directory.Packages.props`).
- MediatR, Vertical Slice Architecture (`Taboor_Application/Features/`), CQRS, FluentValidation (`ValidationBehavior<,>`), `AppException` + `GlobalExceptionHandler`.
- `PermissionPolicyProvider` / `PermissionAuthorizationHandler` (`Platform.*` claims), `IAuditLogService` (`AuditLog` + `HistoryEventRegistry`), `IPlatformSettingsService`, `INotificationService`, `BackgroundService` + `sp_getapplock`.

### Frontend
- React 19, TypeScript, Vite, TanStack Router, TanStack Query, Tailwind CSS v4, existing `shadcn` + `@base-ui/react` primitives, React Hook Form + Zod, Lucide icons, existing `apiClient` (Axios with CSRF + JWT refresh), `react-i18next`, `platform-format.ts`.

---

## 4. Phase 11 Scope

### Included
- Platform Admin Billing module (`/billing` sidebar section + sub-views).
- Supporting backend financial infrastructure (provider-independent).
- Subscription billing, payment processing, manual collections, online payment links.
- Payment gateway integration (Paymob initial candidate, subject to `PENDING PROVIDER CONFIRMATION`).
- Invoices, line items, receipts, credit notes, bilingual branded PDF documents.
- Refunds (full & partial), tenant account credit ledger.
- Disputes / chargebacks & reconciliation (scheduled & manual).
- Durable database-backed billing automation & billing notifications infrastructure.
- Billing-specific dashboard (`/billing` overview) & financial reporting (separated from contracted MRCV/ARCV).
- Granular `Platform.Billing.*` permissions & Billing settings.

### Excluded
- Tenant Panel billing UI (deferred to Tenant Panel phases).
- Public checkout UI, public business registration UI, landing page, pricing page.
- Native mobile app (`apps/android`, `apps/ios`) billing implementation.
- Phase 12 main Platform Dashboard (`/platform-dashboard`).
- Complete independent Offers & Promotions module (Phase 11 only prepares discount/offer snapshot hooks).
- Payments between tenants and their end-customers.
- Unconfirmed production recurring payment functionality.

---

## 5. Approved Future Customer Journeys (Backend Compatibility Required)

1. **Journey A (Public Self-Service):** Landing Page → Pricing → Select Plan → Login or Register → Checkout → Payment Confirmation → Subscription Activation.
2. **Journey B (Tenant Dashboard Self-Service):** Login or Register → Tenant Dashboard → Select Plan → Checkout → Payment Confirmation → Subscription Activation.
3. **Journey C (Admin-Assisted):** Platform Admin → Create or Select Tenant → Assign Subscription → Select Billing Method → Collect Payment or Authorize Activation → Subscription Activation.

Tenant billing management will eventually be available to `TenantRole.Owner` and authorized users with delegated billing permissions (detailed Tenant Panel permissions are `PENDING DECISION` for the Tenant Panel phase).

---

## 6. High-Level Financial Architecture Principles

1. **Strict Separation of Concerns:** Separate subscription entitlement, subscription billing terms, invoice, invoice line items, payment, payment attempts, payment allocations, payment method, payment gateway, refund, credit note, account credit ledger, dispute, reconciliation, webhook processing, scheduled billing operations, and billing audit history.
2. **Core Financial Truths:**
   - A subscription is not a payment.
   - An invoice is not a payment.
   - A payment attempt is not a successful collection.
   - A payment redirect is not proof of payment.
   - A refund request is not a completed refund.
   - Contracted revenue (MRCV/ARCV) is not actual collected revenue.
   - Account credits are not a withdrawable or transferable wallet.
3. **Monetary Precision & Currency:** Use `decimal(18,2)` (never floating-point). Every financial record retains its currency (`EGP` initial); never sum across different currencies without explicit FX conversion.
4. **Non-Destructive Existing Data Migration:** Never fabricate historical invoices, receipts, or payments for pre-Phase-11 subscriptions, never assume they were financially collected, and never auto-charge or auto-enroll existing tenants without explicit consent.
5. **Request-Time Access Enforcement:** Tenant access (`SubscriptionAccessPolicy`) must remain enforceable at request time regardless of whether IIS recycled background workers.

---

## 7. Step 03 Financial Document & PDF Standards (`READY FOR REVIEW`)

- **Approved Numbering (`PD-12` Application Policy):** Sequential per document type (`INV`, `RCP`, `CN`, `RFN`) and per environment (`TEST-` prefix in Test mode, annual reset in configured platform timezone, 6-digit padding) via `BillingDocumentSequences` + `sp_getapplock`. Payment due dates: Automatic/Link = immediate (`0` days), Manual = `7` days default, `Complimentary` = no amount due (`DueAtUtc = null`).
- **Persistence Immutability Boundary:** `ApplicationDbContext.SaveChanges` and `SaveChangesAsync` block modification or deletion of issued `BillingReceipt` and `BillingCreditNote` records, block modification/deletion of non-`Draft` `BillingInvoiceLineItem` records, block modification of immutable snapshot fields on non-`Draft` `BillingInvoice` records, and block deletion of any non-`Draft` `BillingInvoice` (even with zero dependent records). SQL Server `DeleteBehavior.Restrict` FKs enforce relational integrity against bulk/raw paths that bypass EF change tracking (privileged DBA raw SQL remains outside application-level control).
- **Arabic Currency & PDF Rendering:** `BillingDocumentPdfGenerator` (`SkiaSharp` `3.119.0` + `SkiaSharp.HarfBuzz` `3.119.0`) renders the official Taboor vector mark (`#0B4C56` / `#F6A253`), deterministic `[LTR numeric] [currency]` monetary runs (`DrawMoneyText` without Unicode LRE/PDF control chars), localized Arabic payment methods, `DRAFT`/`VOID` stamps, and explicit `COMPLIMENTARY` / `FREE PLAN` (`اشتراك مجاني` / `باقة مجانية`) non-collection callouts.
- **Hosting Validation Requirement:** `win-x64` IIS deployment requires `libSkiaSharp.dll`, `libHarfBuzzSharp.dll`, and Arabic-capable system fonts (`Segoe UI`, `Tahoma`, or `Arial`); runtime execution on MonsterASP remains a deployment-time verification requirement.

---

## 8. Governing Consistency, Versioning & Migration Preflight Rules (Audit Remediation Round 2)

- **Atomic Mutations, Audit & Cache Versioning:** All billing settings, gateway mutations, and permission-affecting Role/User/Startup mutations must execute business changes, transactional audit records (`saveChanges: false`), and SQL Server `SystemCacheVersions` increments (`IncrementVersionAsync`) atomically inside the same database transaction; process-local `InvalidateLocalCache()` runs only after `CommitAsync`.
- **Bounded Fail-Closed Authorization & Settings Reads:** `PlatformPermissionService.GetEffectivePermissionsAsync` and `BillingSettingsService.GetCurrentAsync` perform up to `3` version-checked read attempts and fail closed with `AppException.ServiceUnavailable` (`503`) under continuous contention (never returning unvalidated snapshots or silently authorizing when `SystemCacheVersions` rows are missing). Sensitive financial operations always use `BillingSettingsService.GetAuthoritativeAsync`.
- **Gateway Initialization & Capabilities:** `GET /api/platform/billing/gateways` is strictly read-only; seeding runs idempotently via `BillingGatewayRegistryInitializer` in `DbInitializer.InitializeAsync`, and all unverified Paymob capabilities remain `false` until Step 06 verification (`20261217132402_AddBillingFoundationAuditRemediationRound2Phase11`).
- **Legacy Migration Preflight & Data Protection Gate:** `BillingMigrationPreflight.EnsureSafeToMigrateAsync` blocks `MigrateAsync()` if any legacy `BillingPaymentAttempts` record has `Amount <= 0` before `CK_BillingPaymentAttempts_PositiveAmount`, preserving financial evidence without silent deletion/rewriting. Data Protection (`SetApplicationName("Taboor")`, `"Taboor.Billing.PaymentGatewayCredentials.v1"`) remains gated on MonsterASP release verification (`INDEPENDENT_AUDIT_REMEDIATION.md` Section 5).
