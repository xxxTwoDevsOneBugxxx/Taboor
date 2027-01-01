# 1. Step Title
Step 01 — Architecture & Foundation

# 2. Objective
Establish a provider-independent, concurrency-safe financial domain and persistence foundation in `Taboor_Domain`, `Taboor_Application`, and `Taboor_Infrastructure` without breaking or fabricating data for existing subscriptions.

# 3. Implementation Status
`READY FOR REVIEW` *(Independent Audit Remediation — previously approved prior to Codex audit; awaiting independent re-review and owner re-approval)*

> **Audit Remediation Notes (2026-12-17):** `S01-MED-001` fixed (`BillingMoney.RequirePositive` rounds away-from-zero before `> 0` check; `CK_BillingPaymentAttempts_PositiveAmount` added in migration `20261217122119_AddBillingFoundationAuditRemediationPhase11`). `S01-MED-002` (refund-to-invoice allocation provenance) is `DEFERRED — MANDATORY STEP 10 ACCEPTANCE GATE`.

# 4. Approved Business Requirements
- Strictly separate: Subscription entitlement, Subscription billing terms, Invoice, Invoice line items, Payment, Payment attempts, Payment allocations, Payment method, Payment gateway, Refund, Credit note, Account credit ledger, Dispute, Reconciliation, Webhook processing, Scheduled billing operations, and Billing audit history.
- Core truths: Subscription != Payment; Invoice != Payment; Attempt != Collection; Redirect != Proof of payment; Refund request != Completed refund; Contracted revenue != Collected revenue; Account credits != Withdrawable wallet.
- Use `decimal(18,2)` for monetary amounts (never floating-point); retain currency on all financial records.
- Preserve all existing tenants, subscriptions, commercial snapshots, trial history, grandfathering terms, and cancellation settings; never fabricate historical financial records or auto-charge/auto-enroll existing tenants.
- Enforce tenant access (`SubscriptionAccessPolicy`) at request time, independent of background worker execution.

# 5. Verified Existing Repository State
- `TenantSubscription` (`Taboor_Domain/Entities/TenantSubscription.cs`) already snapshots `PlanId`, `PlanPriceId`, `AgreedPrice`, `Currency`, `PlanNameSnapshot`, `BillingCycle`, 9 `Max*` limits, `TermsCapturedAt`, `AutoRenew`, `CancelAtPeriodEnd`, `WasTrial`, `ExternalSubscriptionId`, `ConcurrencyStamp`.
- `SubscriptionStatus` (`SubscriptionStatus.cs`) has `Trialing = 1`, `Active = 2`, `PastDue = 3`, `Canceled = 4`, `Expired = 5`; `MarkPastDue()` exists but is unused.
- `TenantSubscriptionConfiguration.cs` (L119–122) defines `UX_TenantSubscriptions_Tenant_ActiveOrTrialing` (`[Status] IN ('Active', 'Trialing')`).
- `SubscriptionLockHelper.cs` (L10–35) enforces lock order: `Tenant -> Plan(s) sorted by Id -> TenantSubscription`.
- `SubscriptionAccessPolicy.cs` (L11–40) evaluates `Normal` / `Restricted` / `Denied`.
- Zero financial entities (`Invoice`, `Payment`, etc.) exist in `ApplicationDbContext.cs`.

# 6. Proposed Implementation Architecture
- Create `Taboor_Application/Features/Billing/` vertical-slice folder alongside `Plans/`, `Subscriptions/`, `Tenants/`.
- Model rich domain entities (`private set;`, private parameterless constructors, static `Create(...)` factories) in `Taboor_Domain/Entities/Billing/` (exact entity names subject to `PD-08`).
- Add `DbSet<T>` properties to `IApplicationDbContext` and `ApplicationDbContext`, plus EF Core `IEntityTypeConfiguration<T>` classes.
- Separate `ExternalSubscriptionId` (gateway subscription agreement) from `ExternalPaymentId` / provider transaction references on `Payment` and `PaymentAttempt`.
- Review `UX_TenantSubscriptions_Tenant_ActiveOrTrialing` if `PastDue` becomes an operational live status (`PD-10`).

# 7. Required Database Changes
- Foundation schema design/migration for core financial boundaries (or staged per Steps 02–12), ensuring:
  - `decimal(18,2)` precision on all monetary columns.
  - `Currency` (`nvarchar(3)`) on all financial tables.
  - `ConcurrencyStamp` concurrency tokens on mutable financial aggregates.
  - Non-destructive migration: zero backfill of fake invoices, receipts, or payments for existing `TenantSubscriptions`.

# 8. Required Backend Changes
- Define domain enums (`BillingWorkflowType`, `FinancialEnvironment` Test/Live, etc.) and base value/audit helpers.
- Extend `SubscriptionLockHelper` conventions to include financial aggregates in deterministic lock order (`Tenant -> Plan -> TenantSubscription -> Invoice -> Payment/CreditLedger`) to prevent deadlocks.
- Register Billing `HistoryKeys` and `HistoryEventRegistry` entries (`HistoryScope.Platform`, plus future `HistoryScope.Tenant` compatibility).

# 9. Required API Contracts
- No public or admin endpoints required in Step 01 beyond internal foundation; endpoints are exposed in Steps 02–14.

# 10. Required Frontend Changes
- None in Step 01 (UI begins in Step 13).

# 11. Permissions
- Architecture must enforce `Permissions.Billing.*` via `PermissionPolicyProvider` and `FeatureRegistry` exclusion (Billing is never a tenant feature flag).

# 12. Validation Rules
- Reject negative monetary amounts where invalid, invalid 3-letter ISO 4217 currency codes, and mismatched currencies between linked entities.

# 13. State Transitions
- Establish explicit state machines per aggregate (Invoices, Payments, Refunds, Disputes, Billing Jobs) rather than overloading `SubscriptionStatus`.

# 14. Transaction Boundaries
- Financial state changes + `AuditLog` writes commit atomically within EF Core `ReadCommitted` or `Serializable` transactions; external gateway HTTP calls must never hold long DB transactions open.

# 15. Concurrency Requirements
- Optimistic `ConcurrencyStamp` on mutable aggregates + deterministic row locking via `SubscriptionLockHelper` / `ExecuteUpdateAsync` + `sp_getapplock` for background sweepers.

# 16. Idempotency Requirements
- Unique constraints on provider transaction/webhook event IDs and idempotency keys on financial commands to prevent duplicate allocations or extensions.

# 17. Security Requirements
- Never store raw card PAN/CVV or unmasked gateway secrets; redact sensitive fields in `AuditLogService`.

# 18. Localization Requirements
- Register `BillingResources.resx` / `BillingResources.ar.resx` (or extend `HistoryResources` for audit descriptions) for EN/AR error and audit messages.

# 19. Error Handling
- Throw typed `AppException` (`NotFound`, `Conflict`, `Validation`, `Forbidden`) handled by `GlobalExceptionHandler`.

# 20. Edge Cases
- Existing `TenantSubscription` rows with `AutoRenew = true` and `ExternalSubscriptionId != null` must not trigger automatic charges until explicit Phase 11 consent/agreement exists.
- `PastDue` uniqueness against `UX_TenantSubscriptions_Tenant_ActiveOrTrialing` (`PD-10`).

# 21. Dependencies
- None (first step of Phase 11).

# 22. Acceptance Criteria
- Domain foundation compiles with 0 warnings/errors, follows `AGENTS.md` VSA/encapsulation rules, preserves all existing Phase 1–10 subscription data untouched, and defines clear concurrency/lock order.

# 23. Automated Test Plan
- Unit tests for domain entity factories, currency normalization, decimal rounding (`MidpointRounding.AwayFromZero`), and lock-order invariants.

# 24. Regression Test Plan
- Full `dotnet test Taboor.slnx` verifying existing Phases 1–10 (`Plans`, `Subscriptions`, `Tenants`, `Features`, `Reports`) remain green.

# 25. Expected Affected Files
- `apps/api/Taboor_Domain/Entities/` (new Billing entities/enums)
- `apps/api/Taboor_Application/Common/Interfaces/IApplicationDbContext.cs`
- `apps/api/Taboor_Infrastructure/Data/ApplicationDbContext.cs`
- `apps/api/Taboor_Infrastructure/Configurations/`

# 26. Explicitly Excluded Functionality
- Payment gateway HTTP calls, UI screens, Tenant Panel billing, public checkout, historical financial backfills.

# 27. Unresolved Decisions
- `PD-08`: Final entity/table/API naming.
- `PD-10`: `PastDue` interaction with `UX_TenantSubscriptions_Tenant_ActiveOrTrialing`.

# 28. External Blockers
- None for foundation modeling.

# 29. Implementation Checklist
- [x] Verify `PD-08` (resolved for Step 01 entities/tables; API routes remain for Steps 02–14) and preserve `PD-10` (`UX_TenantSubscriptions_Tenant_ActiveOrTrialing` untouched)
- [x] Create domain entities & enums with `private set;` and factories (`Taboor_Domain/Entities/Billing/`)
- [x] Configure EF Core mappings & precision `(18,2)` (`BillingConfigurations.cs`) + migration `20261216230557_AddBillingArchitectureFoundationPhase11`
- [x] Verify `dotnet build` & `dotnet test` (`BillingFoundation` + full `Taboor.slnx`)

# 30. Completion Report Template
- **Status:** `COMPLETED`
- **Implemented Entities & Tables:** `PaymentGateway` (`PaymentGateways`), `BillingInvoice` (`BillingInvoices`), `BillingInvoiceLineItem` (`BillingInvoiceLineItems`), `BillingPayment` (`BillingPayments`), `BillingPaymentAttempt` (`BillingPaymentAttempts`), `BillingPaymentAllocation` (`BillingPaymentAllocations`), `BillingReceipt` (`BillingReceipts`), `BillingCreditNote` (`BillingCreditNotes`), `BillingRefund` (`BillingRefunds`), `TenantAccountCreditBalance` (`TenantAccountCreditBalances`), `TenantAccountCreditLedgerEntry` (`TenantAccountCreditLedgerEntries`).
- **Intentionally Deferred Entities:** `BillingWebhookEvent` (Step 04/06), `OnlinePaymentLink` (Step 05), `TenantPaymentMethod` (Step 07), `SubscriptionBillingConsent` / `ScheduledPlanChange` / `OfferRedemption` / `PriceChangeNotice` (Steps 08–09), `PaymentDispute` / `ReconciliationRun` / `ReconciliationDiscrepancy` (Step 11), `BillingScheduledJob` (Step 12).
- **Migrations:** `20261216230557_AddBillingArchitectureFoundationPhase11` (consolidated with composite tenant/env/currency FKs, `DeleteBehavior.Restrict` on line items/attempts/ledger entries, environment-isolated credits, gateway-scoped refund uniqueness, and default gateway uniqueness)
- **Next Step:** `Step 02 — Billing Settings & Permissions`
