# Taboor — Phase 11: Decisions Register

---

## Part A — Approved Decisions Register

| ID | Category | Approved Decision |
|---|---|---|
| **D-01** | Scope | Phase 11 implements **Platform Admin Billing UI + supporting backend financial infrastructure only**. Tenant Panel billing UI, public checkout/registration, landing/pricing pages, mobile billing UI, and Phase 12 Platform Dashboard are excluded. |
| **D-02** | Scope | Phase 11 covers **B2B SaaS payments from tenants to Taboor** only (not tenant-to-customer payments). |
| **D-03** | Architecture | Provider-independent payment engine; **Paymob** is the initial provider candidate, not a hardwired architectural dependency. |
| **D-04** | Architecture | Strict separation of Subscription, Invoice, Payment, Payment Attempt, Allocation, Payment Method, Gateway, Refund, Credit Note, Account Credit Ledger, Dispute, Reconciliation, Webhook, and Audit History. |
| **D-05** | Architecture | Billing is a core platform capability and must **never** be gated via `FeatureRegistry`. |
| **D-06** | Migration | Preserve all existing tenants, subscriptions, commercial snapshots, trial history, and grandfathering terms; **never** fabricate historical invoices/receipts/payments or auto-charge/auto-enroll existing subscriptions. |
| **D-07** | Currency | Initial operational currency is **`EGP`**; every financial record retains its currency for future multi-currency support; no cross-currency summation without explicit FX. |
| **D-08** | Pricing / Tax | Customer-facing pricing is **tax-inclusive** (final payable price displayed); architecture prepares configurable tax rates and breakdowns. |
| **D-09** | Billing Cycles | Preserve **calendar-based billing** (`AddMonths(1)`, `AddYears(1)`); do not substitute fixed 30/360-day cycles. |
| **D-10** | Auto-Renewal | Auto-renewal is **optional** and requires **explicit customer consent** + consent history. |
| **D-11** | Grace Period | Default **3-day** configurable grace period on failed renewal, with **24-hour** retry interval (subject to provider support) and **Full** access during grace period. |
| **D-12** | Access Control | Expired or unpaid-post-grace subscriptions enter **`Restricted`** mode; administrative suspension (`TenantStatus.Suspended`) returns **`Denied`** and always takes precedence over payment. |
| **D-13** | Cancellation | Cancellation is **end-of-period** (`CancelAtPeriodEnd = true`), reversible before execution, with **no automatic refund**. |
| **D-14** | Trials | Preserve **14-day** default trial and **1 initial trial per tenant** (`WasTrial`). Customer-initiated trials require a payment method (provider-dependent) + explicit auto-conversion consent + 3d/1d reminders; admin trials do not require a payment method; free plans do not require a payment method. |
| **D-15** | Upgrades | Paid upgrades take effect after verified payment and start a **new billing cycle**; uses **Smart Upgrade Offer** compensating for remaining value with **no double compensation**. |
| **D-16** | Downgrades | Downgrades take effect at **end of current paid period**, enforce existing quota checks (`SubscriptionPlanChangeEvaluator`), are cancellable before execution, and issue **no automatic refund**. |
| **D-17** | Cycle Switch | Monthly-to-Yearly takes effect after payment (new annual cycle); Yearly-to-Monthly is scheduled at current annual period end (no refund). |
| **D-18** | Grandfathering | Preserve `KeepExistingTerms` and `ApplyCurrentPlanTerms`; applying current terms requires **>= 30 days advance notice** (delaying if insufficient). |
| **D-19** | Collection Modes | Support 4 workflows: Automatic Online Billing, Online Payment Link, Manual Payment (`Cash`, `Bank Transfer`, `InstaPay`, `Mobile Wallet`, `Other`), and `Complimentary`. Support partial payments and admin activation before collection (special permission + mandatory reason + audit). |
| **D-20** | Documents | Issued invoices/credit notes are **immutable**; receipts are generated only for confirmed collections; bilingual EN/AR (LTR/RTL) branded PDF documents. |
| **D-21** | Refunds | Full and partial refunds supported; requested via Support, executed by authorized Platform Admin with mandatory reason & audit; full refund terminates associated entitlement; partial refund preserves entitlement. |
| **D-22** | Credits | Tenant-scoped **Account Credit Ledger**: auto-applied to next eligible invoice; **non-withdrawable, non-transferable**, never counted as new cash collection. |
| **D-23** | Disputes & Recon | Pending disputes do not auto-terminate access; confirmed lost full chargeback terminates associated entitlement. Idempotent scheduled + manual reconciliation; never silently overwrite records. |
| **D-24** | Hosting & Jobs | Durable DB-backed automation compatible with **MonsterASP shared IIS** (startup catch-up, `sp_getapplock`, request-time access enforcement, future dedicated-worker compatibility). |
| **D-25** | Notifications | Prepare configurable notification architecture across **Web in-app, Email, and Mobile Push** (implementing only Platform Admin & backend scope in Phase 11). |
| **D-26** | UI / UX | Add **Billing** under `Business Management` in `AppSidebar` (`/billing` route); strictly preserve Taboor's cream/paper/ink/teal design tokens, `Inter Variable`/`Tajawal` fonts, existing shared UI components, and fix Arabic horizontal table overflow. |
| **D-27** | Reporting | Separate **actual financial collections** (Phase 11 Billing Overview/Reports) from **contracted recurring value** (MRCV/ARCV/ACV in existing Commercial Reports). |

---

## Part B — Pending Decisions (`PENDING DECISION`)

| ID | Topic | Open Question | Blocker? |
|---|---|---|---|
| **PD-01** | Smart Upgrade Offer Formula | Exact mathematical formula for Smart Upgrade Offer compensation (remaining days/value calculation) and offer validity rules. | Blocker for Step 09 |
| **PD-02** | Standard Non-Offer Upgrade Pricing | Exact pricing/cycle behavior when a tenant upgrades without an active promotional offer. | Blocker for Step 09 |
| **PD-03** | Historical Refund Edge Cases | Treatment of a confirmed full refund on a historical period when a newer independently paid subscription entitlement already exists. | Blocker for Step 10 |
| **PD-04** | Tax & Legal Invoice Compliance | Applicable VAT/tax rate(s), legal entity fields, and whether Egyptian ETA e-invoicing integration/fields are required at launch. | Blocker for Steps 02–03 |
| **PD-05** | Financial Metric Accounting Formulas | Exact treatment of chargebacks, gateway fees, taxes, and credit-note adjustments in Gross vs. Net Collections. | Blocker for Step 14 |
| **PD-06** | Account Credit Accounting | Accounting distinction between admin compensation credits vs. previously collected overpayment credits in reports. | Blocker for Steps 10 & 14 |
| **PD-07** | Tenant Panel Billing Permissions | Exact delegation rules between `TenantRole.Owner` and `TenantRole.Admin` for future self-service billing actions. | Deferred to Tenant Panel |
| **PD-08** | Final Domain & API Naming | Core Step 01–02 entities/tables, `Platform.Billing.*` permissions, and `/api/platform/billing/{settings,gateways}` endpoints implemented; remaining invoice/payment/refund/report routes remain for Steps 03–14. | Partially resolved (Steps 01–02 complete) |
| **PD-09** | Public Domain & Callback URLs | Final production domain and public endpoints for `/api/webhooks/paymob` and `/billing/payment-result`. | Deployment blocker |
| **PD-10** | `PastDue` & Filtered Index | Confirm whether `PastDue` counts toward `UX_TenantSubscriptions_Tenant_ActiveOrTrialing` or uses an updated filtered index predicate. | Blocker for Steps 01 & 08 |
| **PD-11** | Maximum Payment Retry Attempts | `BillingSettings.MaxPaymentRetryAttempts` is `null` (unconfigured); `null` must never be treated as unlimited retries. Final maximum attempt count and provider compatibility remain open. | Blocker for Steps 08 & 12 |
| **PD-12** | Financial Document Numbering & Due Days | **Application-level policies approved in Step 03:** Prefixes `INV`/`RCP`/`CN`/`RFN`, `IncludeYear = true`, `Padding = 6`, annual reset, independent per document type & environment (`TEST-` prefix in Test mode); Due dates: Automatic & OnlinePaymentLink = immediate, Manual = `7` days default (configurable), Complimentary = no amount due. Legal/tax accounting certification remains under `PD-04`. | Application policy approved (Legal review `PD-04` open) |
| **PD-13** | Mandatory Notification Channel Policy (`S02-MED-002`) | Owner approval required for the 19-event notification catalog, mandatory vs. optional classification, default channels, and nullable channel semantics before Step 12 delivery. Null channels must never be treated as enabled. | Blocker for Step 12 |
| **PD-14** | Manual Refund Confirmation Policy | **Approved in Batch 01 Round 02:** Manual refunds (`WorkflowType == Manual`, `GatewayKey == "manual"`) may continue immediate confirmation without mandatory uploaded receipt/proof, while enforcing permission, mandatory reason, allocation/amount limits, atomic audit, credit-note integrity, and tenant/env isolation. Online payments must never bypass provider verification. | **Approved** |

---

## Part C — External Provider Blockers (`PENDING PROVIDER CONFIRMATION`)

1. Paymob recurring payment support & Subscription API availability.
2. Test MOTO Integration ID availability.
3. Card verification / zero-amount authorization without subscription collection.
4. Tokenization and saved payment method charging (MIT / CIT).
5. Backup payment method charging support.
6. Provider recurring webhook payload & event behavior.
7. Provider-managed vs. merchant-triggered retry capabilities.
8. Calendar-based monthly/yearly billing compatibility vs. fixed 30/360-day frequencies.
9. Production merchant onboarding approval & KYC completion.
10. Production credential rotation (API keys, HMAC secret, Integration IDs).
11. Provider-specific dispute/chargeback webhook & evidence capabilities.
