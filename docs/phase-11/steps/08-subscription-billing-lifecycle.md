# 1. Step Title
Step 08 — Subscription Billing Lifecycle

# 2. Objective
Integrate the Invoice/Payment engine with `TenantSubscription` for calendar-based renewals, optional consented `AutoRenew`, 3-day `PastDue` grace period & 24h retries, cancellation, trial billing rules, and the access matrix (`Full` / `Restricted` / `Denied`).

# 3. Implementation Status
`NOT STARTED`

# 4. Approved Business Requirements
- **Calendar Billing:** `AddMonths(1)` and `AddYears(1)` (never 30/360-day fixed counts).
- **Auto-Renewal:** Optional; requires explicit customer consent + consent history; existing `AutoRenew` flags must not auto-enroll pre-Phase-11 tenants.
- **Failed Renewal & Grace Period:** Default 3-day configurable grace period; **Full** access during grace period; retry every 24h (where provider-supported); **Restricted** access after grace period expires (preserving data & billing recovery); **Administrative suspension always returns `Denied`** and is never overridden by payment.
- **Cancellation:** End-of-period (`CancelAtPeriodEnd`), reversible before execution, no automatic refund.
- **Free Trials:** 14-day default, 1 initial trial per tenant. Customer-initiated trials require valid payment method (provider-dependent), charge `0`, require explicit auto-conversion consent, send 3d & 1d reminders, and cancellation stops auto-conversion without cutting trial short. Admin trials & free plans require no payment method.

# 5. Verified Existing Repository State
- `TenantSubscription.cs` has `AddBillingCycle`, `RenewKeepingTerms`, `RenewApplyingCurrentTerms`, `MarkPastDue()`, `ScheduleCancellation`, `UndoScheduledCancellation`, `ExecuteScheduledCancellation`, `Expire()`.
- `SubscriptionAccessPolicy.cs` currently checks `IsActiveOrInTrial(utcNow)` (`Status == Active || Trialing` and not expired).
- `UX_TenantSubscriptions_Tenant_ActiveOrTrialing` only includes `('Active', 'Trialing')` (`PD-10`).

# 6. Proposed Implementation Architecture
- Add `AutoRenewConsent` entity/record (`ConsentedAtUtc`, `ConsentedByUserId`, `ConsentSource`, `RevokedAtUtc`) and `GracePeriodEndsAtUtc` on `TenantSubscription`.
- Update `SubscriptionAccessPolicy.Evaluate` so `Status == PastDue && GracePeriodEndsAtUtc > utcNow` grants `SubscriptionAccessMode.Normal`, and `GracePeriodEndsAtUtc <= utcNow` returns `SubscriptionAccessMode.Restricted` (while `TenantStatus != Active` always returns `Denied`).
- Wire verified payment confirmation (`PaymentConfirmationProcessor`) to issue renewal invoices, record `TenantSubscriptionTermHistory`, extend `EndDate` via `AddBillingCycle`, and restore `Restricted`/`PastDue` tenants to `Normal` (unless administratively suspended).

# 7. Required Database Changes
- Add `GracePeriodEndsAtUtc`, `AutoRenewConsentId` (or consent table `SubscriptionBillingConsents`) to `TenantSubscriptions`.
- Review/update `UX_TenantSubscriptions_Tenant_ActiveOrTrialing` if `PastDue` is included in the live-subscription uniqueness constraint (`PD-10`).

# 8. Required Backend Changes
- `ProcessSubscriptionRenewalBillingCommand`, `EnterGracePeriodCommand`, `ExpireGracePeriodCommand`, `RecordAutoRenewConsentCommand`.
- Update `SubscriptionLifecycleBackgroundService` / Step 12 durable jobs to transition due subscriptions safely.

# 9. Required API Contracts
- Admin endpoints to view consent/grace status and trigger recovery invoice/payment link for `PastDue` / `Restricted` subscriptions.

# 10. Required Frontend Changes
- Surface `PastDue`, grace-period countdown, and consent status in Step 13 UI.

# 11. Permissions
- `Platform.Billing.Collect`, `Platform.Subscriptions.Renew`, `Platform.Billing.Override`.

# 12. Validation Rules
- Cannot execute automated recurring charge without valid `SubscriptionBillingConsent` and confirmed provider capability.

# 13. State Transitions
- `Active` (renewal fails) -> `PastDue` (grace period) -> `Active` (on verified payment) OR `Expired` (`Restricted` access) after grace period.
- `Trialing` (customer-initiated with consent) -> `Active` (on verified payment) OR `Canceled`/`Expired`.

# 14. Transaction Boundaries
- Payment confirmation + invoice `Paid` + subscription extension + `TermHistory` + `AuditLog` commit atomically.

# 15. Concurrency Requirements
- Lock order `Tenant -> Plan -> TenantSubscription -> Invoice -> Payment`.

# 16. Idempotency Requirements
- Renewal billing job keys on `(TenantSubscriptionId, BillingPeriodEndDate)` so duplicate sweeps or webhooks never double-extend `EndDate`.

# 17. Security Requirements
- Never expose card tokens or consent IP/metadata beyond authorized billing audit views.

# 18. Localization Requirements
- EN/AR grace period, `PastDue`, and trial reminder messages.

# 19. Error Handling
- `AppException.Conflict` on duplicate renewal for same period or suspended tenant.

# 20. Edge Cases
- **Month-end & leap-year calendar math:** e.g., Jan 31 + `AddMonths(1)` = Feb 28/29; Feb 29 + `AddYears(1)` = Feb 28. Document anchor behavior clearly.
- **Suspended tenant pays overdue invoice:** Financial collection is recorded, but `Tenant.Status == Suspended` keeps access `Denied`.

# 21. Dependencies
- Steps 01–07; `PD-10`; Paymob recurring/calendar confirmations.

# 22. Acceptance Criteria
- Access matrix verified across all 8 conditions; grace period transitions and idempotent renewal extension verified; existing pre-Phase-11 `AutoRenew` flags never auto-charged.

# 23. Automated Test Plan
- Unit & SQL Server integration tests for calendar boundaries (Jan 31, leap year), grace-period `Normal` -> `Restricted`, suspension precedence, and duplicate-callback non-double-extension.

# 24. Regression Test Plan
- Existing `SubscriptionsManagementTests` and `TenantContext` access tests.

# 25. Expected Affected Files
- `Taboor_Domain/Entities/TenantSubscription.cs`
- `Taboor_Application/Features/Subscriptions/Common/SubscriptionAccessPolicy.cs`
- `Taboor_Application/Features/Billing/Lifecycle/`

# 26. Explicitly Excluded Functionality
- Self-service Tenant Panel renewal/cancellation UI; unconfirmed Paymob auto-charging.

# 27. Unresolved Decisions
- `PD-10`: `PastDue` in filtered unique index `UX_TenantSubscriptions_Tenant_ActiveOrTrialing`.

# 28. External Blockers (`PENDING PROVIDER CONFIRMATION`)
- Paymob recurring API, calendar billing compatibility vs. 30/360 days, card verification for trials, and 24h auto-retry capability.

# 29. Implementation Checklist
- [ ] Resolve `PD-10` (`PastDue` unique index)
- [ ] Add `AutoRenewConsent` & `GracePeriodEndsAtUtc`
- [ ] Update `SubscriptionAccessPolicy` for grace period
- [ ] Wire idempotent renewal extension on verified payment
- [ ] Write calendar & access-matrix tests

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Next Step:** Step 09 — Subscription Changes.
