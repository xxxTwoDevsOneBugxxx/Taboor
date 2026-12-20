# Taboor — Phase 11: Authoritative Business Rules

All rules below are derived from the Phase 11 Master Specification and verified against existing `development` branch behavior. Items not yet finalized are marked `PENDING DECISION` or `PENDING PROVIDER CONFIRMATION`.

---

## 1. Currency & Pricing Rules
- **Initial Currency:** `EGP` (3-letter ISO 4217 uppercase). Architecture must retain `Currency` on every financial record to support future currencies.
- **No Silent Cross-Currency Aggregation:** Never combine amounts from different currencies into a single total without an explicit conversion mechanism; never label non-EGP amounts as `EGP`.
- **Tax-Inclusive Customer Pricing:** Customer-facing displayed prices represent the final payable amount (tax-inclusive model). Tax rates, breakdowns, and legal tax-invoice requirements are `PENDING DECISION` (requires business/accounting confirmation).
- **Zero-Priced (Free) Plans:** `PlanPrice.Amount == 0` is valid (`PlanPrice.cs`). Free plans must not require a payment method or generate fake gateway payment transactions.

## 2. Billing Cycles & Calendar Math
- **Supported Cycles:** `BillingCycle.Monthly` and `BillingCycle.Yearly`.
- **Calendar Calculations:** Preserve `AddMonths(1)` and `AddYears(1)` (`TenantSubscription.AddBillingCycle`, `TenantSubscription.cs` L224–227). Never replace with fixed 30-day or 360-day periods without explicit owner approval.
- **Paymob Discrepancy (`PENDING PROVIDER CONFIRMATION`):** Verify whether Paymob recurring frequencies use fixed 30/360-day intervals and how calendar billing reconciles with provider scheduling.

## 3. Invoices, Receipts & Credit Notes
- **Invoice States:** `Draft`, `Unpaid`, `PartiallyPaid`, `Paid`, `Overdue`, `Void`. (`Draft -> Void` is blocked; delete drafts instead. `Void` is blocked if any collection, allocation, receipt, credit note, or non-failed payment exists. `MarkOverdue` requires `OutstandingBalance > 0` and passed `DueAtUtc`.)
- **Document Numbering & Due Dates (`PD-12` Approved Application Policy):** Sequential per-document-type (`INV`, `RCP`, `CN`, `RFN`) and per-environment (`TEST-` prefix in Test mode, annual reset in configured platform timezone, 6-digit zero-padding) via `BillingDocumentSequences` + `sp_getapplock`. Payment terms: Automatic/Link = immediate (`0` days), Manual = `7` days default (overridable), `Complimentary` = no amount due (`DueAtUtc = null`).
- **Immutability:** Issued invoices, issued receipts, and issued credit notes preserve historical commercial terms and must never be recalculated from current plan prices, silently edited, or deleted (enforced at domain, `SaveChangesAsync`, and SQL Server FK `DeleteBehavior.Restrict` layers). Corrections require voiding (only when uncollected/unlinked) or linked credit notes.
- **Failed Attempts:** Failed payment attempts must never automatically void an invoice.
- **Receipts:** Generated **only** for actual confirmed collections backed by persisted `BillingPaymentAllocation` evidence on the target invoice (never caller-supplied amount overrides, never for `Draft`/`Void` invoices, `Complimentary` subscriptions, zero-value invoices, or unconfirmed payments).
- **Credit Notes:** Linked to original financial documents and backed by a mandatory `Confirmed` `BillingRefund` whose payment is allocated to the target invoice, with aggregate credit notes bounded by the refund amount, invoice total, and original-invoice allocation.
- **Tax Policy (`PD-04` / `D-08`):** Operational `TaxEnabled = true` and `IsTaxInclusive = false` are blocked (`409 Conflict`) until statutory tax rules are approved under `PD-04`.
- **PDFs:** Bilingual (EN/AR), LTR/RTL, Taboor-branded, respecting `platform-format.ts` currency and date conventions, with explicit `DRAFT` / `VOID` watermarks and Test-mode banner. Do not claim statutory e-invoicing (e.g. ETA) compliance without explicit verification (`PENDING DECISION`).

## 4. Payments, Manual Billing & Overrides
- **Four Principal Billing Workflows:**
  1. Automatic online billing (preferred long-term).
  2. Online Payment Link (subscription activates only after verified successful payment, unless an authorized admin override applies).
  3. Manual Payment (`Cash`, `Bank Transfer`, `InstaPay`, `Mobile Wallet`, `Other`) recording amount, currency, payment date, method, transaction reference, notes, recording admin, and optional proof attachment.
  4. `Complimentary` (commercial classification; never counted as cash collection).
- **Partial Payments & Overpayments:** Invoices track total, collected, and remaining outstanding amounts. Genuine overpayments flow into the tenant's Account Credit Ledger.
- **Administrative Activation Before Collection:** Authorized admins (special permission + mandatory reason + audit log) may activate a subscription before full collection while tracking the unpaid/partially paid invoice balance independently.
- **Monetary Precision & Positivity (`S01-MED-001`):** `BillingMoney.RequirePositive` rounds `decimal(18,2)` (`MidpointRounding.AwayFromZero`) **before** validating `> 0m`, backed by SQL Server `> 0` check constraints (including `CK_BillingPaymentAttempts_PositiveAmount`) and `BillingMigrationPreflight.EnsureSafeToMigrateAsync` for legacy upgrades.
- **Test vs. Live Isolation:** Test Mode transactions must never appear in real business collections or live financial totals.
- **Idempotency & Unknown Outcomes:** Never blindly retry an unknown payment outcome; verify/reconcile with the provider before initiating another charge. Never trust browser redirects as proof of payment.

## 5. Subscription Lifecycle, Trials, Grace Period & Access
- **Auto-Renewal:** Optional; requires explicit customer consent and consent history. Pre-Phase-11 `AutoRenew` flags must not be treated as valid recurring payment agreements.
- **Grace Period on Failed Renewal:**
  - Default **3 days** (configurable in Billing Settings).
  - Retry cadence: every **24 hours** (`PENDING PROVIDER CONFIRMATION` for automated execution).
  - Access during valid grace period: **Full** (`Normal`).
  - Access after unpaid grace period expires: **Restricted** (data preserved, reads/completions allowed, new resource mutations blocked, billing recovery preserved).
  - Administrative Suspension (`TenantStatus.Suspended`): **Denied** (always takes precedence; a successful payment must never override administrative suspension).
- **Cancellation:** End-of-period (`CancelAtPeriodEnd = true`), stops future renewal, retains access until period end, reversible via `UndoScheduledCancellation` before execution, and produces no automatic refund.
- **Free Trials:**
  - Default **14 days** (configurable `1..365`), strictly **one initial trial per tenant** (`WasTrial`).
  - **Customer-initiated trial:** Requires valid payment method (`PENDING PROVIDER CONFIRMATION`), collects `0` during trial, requires explicit auto-conversion consent, sends reminders **3 days** and **1 day** before trial expiration; cancellation stops auto-conversion without cutting short remaining trial days.
  - **Admin-initiated trial:** Does not require a payment method.

## 6. Subscription Changes (Upgrades, Downgrades & Grandfathering)
- **Paid Upgrades:** Effective after verified payment; starts a new billing cycle. Supports a compensating Smart Upgrade Offer (e.g., EGP 300/mo -> EGP 600/mo with EGP 300 offer for first month valid 15 days, then EGP 600/mo) with no double-discounting. Exact smart-offer formula and standard non-offer upgrade pricing are `PENDING DECISION`.
- **Downgrades:** Scheduled for the end of the current paid period; must pass existing quota validation (`SubscriptionPlanChangeEvaluator`); cancellable before execution; no automatic refund of plan difference.
- **Cycle Conversions:** Monthly-to-Yearly is effective after confirmed payment and starts a new annual cycle; Yearly-to-Monthly is scheduled for end of current annual period with no automatic refund.
- **Grandfathering (`KeepExistingTerms` vs `ApplyCurrentPlanTerms`):** Existing commercial snapshots remain untouched; applying current plan terms at renewal requires **>= 30 days advance customer notice** (delaying if insufficient notice) and consent where required.

## 7. Refunds, Account Credits, Disputes & Reconciliation
- **Refunds:** Full and partial refunds supported; customers request via Support, authorized Platform Admins execute (special permission + mandatory reason + audit log + cap at remaining refundable amount). States: `Requested`, `Pending`, `Confirmed`, `Failed`, `Unknown`. Financial totals update only on `Confirmed`.
  - **Manual Refunds (Owner-Approved Policy):** Manual refunds (`WorkflowType == Manual` and `GatewayKey == "manual"`) may continue using the immediate confirmation workflow without mandatory uploaded proof/receipt/transfer reference, while still enforcing `Platform.Billing.Refund`, mandatory reason, financial amount & allocation validation, atomic audit logging, credit-note integrity, and tenant/environment isolation. Online payments must never bypass provider verification via manual classification.
  - Confirmed **full refund** terminates the associated subscription entitlement and stops auto-renewal (historical refund edge cases when a newer paid entitlement exists are `PENDING DECISION`).
  - Confirmed **partial refund** preserves subscription entitlement.
- **Account Credits:** Tenant-scoped ledger (sources: admin compensation, genuine overpayments, financial corrections, approved adjustments). Auto-applied to next eligible invoice before charging external payment methods. **Non-withdrawable, non-transferable**, currency-bound, concurrency-safe (no negative balance), and **never counted as new external cash collection**.
- **Disputes & Chargebacks:** Pending disputes do **not** auto-terminate access; confirmed lost full chargeback terminates associated entitlement per approved policy. Chargeback fees are recorded separately from principal.
- **Reconciliation:** Scheduled and manual idempotent comparison of internal vs. provider records; discrepancies are surfaced for authorized admin review rather than silently overwritten.

## 8. Financial Reporting Separation
- Existing **MRCV / ARCV / ACV** (`GetCommercialReportQuery`) remain **contracted recurring value** metrics and must not be silently redefined as cash collections.
- Phase 11 Billing metrics (**Gross Collections**, **Net Collections**, **Outstanding Receivables**, **Refunds**, **Failed Payments**, **Payment Success Rate**, **Method Distribution**) exclude Test Mode, pending/failed payments, complimentary plans, unpaid invoices, and internal credit applications from cash collections.
