# 1. Step Title
Step 09 — Subscription Changes

# 2. Objective
Implement paid upgrade billing (with Smart Upgrade Offer / promotional snapshot hooks), end-of-period scheduled downgrades, Monthly ↔ Yearly conversion rules, and 30-day advance notice enforcement for `ApplyCurrentPlanTerms` grandfathering changes.

# 3. Implementation Status
`NOT STARTED`

# 4. Approved Business Requirements
- **Paid Upgrades:** Effective after verified successful payment; starts a new billing cycle; supports Smart Upgrade Offer compensating for remaining paid value (e.g., 300 EGP -> 600 EGP with 300 EGP offer for 1st month valid 15 days, then 600 EGP) with **no double compensation**.
- **Offers Infrastructure:** Prepare discount/offer reference, eligibility snapshot, and redemption-tracking hooks without building the full independent Offers & Promotions module.
- **Downgrades:** Scheduled for end of current paid period; preserve existing quota validation (`SubscriptionPlanChangeEvaluator`); cancellable before execution; no automatic refund.
- **Monthly → Yearly:** Effective after confirmed payment; starts new annual cycle.
- **Yearly → Monthly:** Scheduled for end of current annual period; no automatic refund.
- **Grandfathering (`KeepExistingTerms` vs `ApplyCurrentPlanTerms`):** Applying current plan terms at renewal requires **>= 30 days advance customer notice** (delaying change if insufficient notice) and consent where required.
- Preserve existing admin manual/custom-day plan changes cleanly alongside paid workflows.

# 5. Verified Existing Repository State
- `ChangeTenantPlanCommandHandler` currently applies upgrades/downgrades immediately while preserving `EndDate` and checks `SubscriptionPlanChangeEvaluator`.
- `RenewTenantSubscriptionCommandHandler` supports `KeepExistingTerms` and `ApplyCurrentPlanTerms` without a 30-day notice check.

# 6. Proposed Implementation Architecture
- Add `ScheduledPlanChange` entity/fields on `TenantSubscription` (target `PlanId`, `PlanPriceId`, `EffectiveAtUtc`, `Status`: Pending/Executed/Canceled) for end-of-period downgrades and Yearly → Monthly switches.
- Add `PromotionalOfferRedemption` / discount snapshot fields on `Invoice` & `InvoiceLineItem` (`OfferCode`, `OriginalAmount`, `DiscountAmount`, `IsCompensatingUpgradeOffer`) preventing repeated redemption or double-discounting.
- Add `PriceChangeNotice` tracking (`NotifiedAtUtc`, `EffectiveAfterUtc >= NotifiedAtUtc + 30 days`) for `ApplyCurrentPlanTerms`.

# 7. Required Database Changes
- `ScheduledPlanChanges` table (or columns on `TenantSubscription`), `OfferRedemptionRecords` (tenant + offer uniqueness/limits), and `PriceChangeNotices` table.

# 8. Required Backend Changes
- `InitiatePaidUpgradeCommand`, `ScheduleDowngradeCommand`, `CancelScheduledDowngradeCommand`, `SendPriceChangeNoticeCommand`, `ExecuteScheduledPlanChangesCommand`.
- Update `ChangeTenantPlanCommandHandler` to distinguish paid/scheduled customer-style flows from authorized admin immediate overrides.

# 9. Required API Contracts
- `POST /api/platform/billing/subscriptions/{id}/upgrade`
- `POST /api/platform/billing/subscriptions/{id}/schedule-downgrade`
- `POST /api/platform/billing/subscriptions/{id}/cancel-scheduled-downgrade`
- `POST /api/platform/billing/subscriptions/{id}/price-change-notice`

# 10. Required Frontend Changes
- Scheduled downgrade & price-change notice visibility in Step 13 UI.

# 11. Permissions
- `Platform.Subscriptions.ChangePlan`, `Platform.Billing.Collect`, `Platform.Billing.Override`.

# 12. Validation Rules
- Downgrades must pass `SubscriptionPlanChangeEvaluator` both at scheduling and execution; `ApplyCurrentPlanTerms` price increases blocked if `< 30 days` notice was given; compensating upgrade offer cannot stack with a second remaining-value discount.

# 13. State Transitions
- `ScheduledPlanChange`: `Pending -> Executed | Canceled | Superseded` (e.g., if tenant upgrades before period end).

# 14. Transaction Boundaries
- Upgrade payment confirmation + cycle reset + entitlement snapshot + offer redemption record commit atomically.

# 15. Concurrency Requirements
- Lock `Tenant -> Plans -> TenantSubscription -> ScheduledPlanChange`.

# 16. Idempotency Requirements
- Offer redemption unique per `(TenantId, OfferId, SubscriptionPeriod)` as configured; scheduled change execution idempotent.

# 17. Security Requirements
- Server-side offer eligibility & quota validation; never trust client-submitted promotional amounts.

# 18. Localization Requirements
- EN/AR 30-day price change notice templates and downgrade summaries.

# 19. Error Handling
- `AppException.Conflict` on quota violations or insufficient notice window.

# 20. Edge Cases
- Usage grows above target downgrade limits between scheduling and period-end execution (block execution & notify admin/tenant).
- Admin immediate plan change vs. scheduled downgrade coexistence.

# 21. Dependencies
- Steps 01–08; `PD-01` & `PD-02`.

# 22. Acceptance Criteria
- Paid upgrades start new cycle after payment; downgrades & Yearly→Monthly execute at period end with quota checks; 30-day notice enforced on `ApplyCurrentPlanTerms`.

# 23. Automated Test Plan
- Tests for Smart Upgrade Offer non-double-compensation, scheduled downgrade + cancellation, quota re-check at execution, and 30-day notice delay rule.

# 24. Regression Test Plan
- Existing `ChangeTenantPlan` and `SubscriptionPlanChangeEvaluator` tests.

# 25. Expected Affected Files
- `Taboor_Application/Features/Billing/SubscriptionChanges/`
- `Taboor_Application/Features/Tenants/Commands/ChangeTenantPlan/`

# 26. Explicitly Excluded Functionality
- Full Offers & Promotions management module; Tenant self-service upgrade UI.

# 27. Unresolved Decisions
- **`PD-01`:** Exact Smart Upgrade Offer mathematical formula.
- **`PD-02`:** Standard non-offer upgrade pricing rule.

# 28. External Blockers
- Stakeholder sign-off on `PD-01` and `PD-02`.

# 29. Implementation Checklist
- [ ] Resolve `PD-01` and `PD-02`
- [ ] Implement `ScheduledPlanChange` & `OfferRedemption` hooks
- [ ] Implement 30-day `PriceChangeNotice` guard
- [ ] Write unit & integration tests

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Next Step:** Step 10 — Refunds & Account Credits.
