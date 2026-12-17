# 1. Step Title
Step 05 — Manual Billing

# 2. Objective
Implement Online Payment Links, Manual Payment collections (`Cash`, `Bank Transfer`, `InstaPay`, `Mobile Wallet`, `Other`), Partial Payments, Administrative Activation Before Collection (with mandatory reason & audit), and Complimentary / Free Plan handling.

# 3. Implementation Status
`NOT STARTED`

# 4. Approved Business Requirements
- Support 4 billing workflows: Automatic online billing (Step 08), Online Payment Link, Manual Payment, and Complimentary.
- **Online Payment Link:** Subscription activates only after verified successful payment (unless authorized admin override applies); creating/opening a link never activates a subscription.
- **Manual Payments:** Record amount, currency, payment date, method (`Cash`, `Bank Transfer`, `InstaPay`, `Mobile Wallet`, `Other`), transaction reference, notes, recording admin, and optional proof attachment.
- **Partial Payments:** Track total, collected, and remaining outstanding invoice amounts; route genuine overpayments to Account Credits (Step 10).
- **Admin Activation Before Collection:** Requires special permission (`Platform.Billing.Override`), mandatory reason, audit history, and independent tracking of `Unpaid` / `PartiallyPaid` / `Paid` / `Complimentary` status.
- **Free Plans & Complimentary:** Zero-priced plans do not require paid transactions; `Complimentary` is a commercial classification and never counted as cash collection; no fake gateway transactions.

# 5. Verified Existing Repository State
- `TenantsController` & `SubscriptionsController` currently activate subscriptions immediately on `Create` / `Renew` without an invoice or payment check, and `RenewTenantSubscriptionCommand` has an optional `ExternalPaymentId` string.
- `SupportAttachmentStorage` (`App_Data/SupportAttachments/`) demonstrates secure private file storage outside `wwwroot`.

# 6. Proposed Implementation Architecture
- Separate private proof-of-payment storage (`App_Data/BillingProofs/`, reusing validation rules: size/MIME/extension/no path traversal) — do not mix with Support attachments.
- Commands: `CreateOnlinePaymentLinkCommand`, `RecordManualPaymentCommand`, `AuthorizeActivationBeforeCollectionCommand`, `MarkInvoiceComplimentaryCommand`.
- Update `CreateSubscription` / `AssignSubscription` / `Renew` administrative flows to support selecting the billing workflow (`ManualPayment`, `OnlinePaymentLink`, `ActivateBeforeCollection`, `Complimentary`, `FreePlan`) while preserving backward compatibility.

# 7. Required Database Changes
- Add `OnlinePaymentLink` entity/table (token, expiry, invoice ref, gateway link URL, status) and `ManualPaymentProof` metadata columns on `Payment` (or attachment table).

# 8. Required Backend Changes
- Handlers & validators under `Taboor_Application/Features/Billing/ManualBilling/` and `PaymentLinks/`.
- Secure file upload/download endpoint for manual payment proofs.

# 9. Required API Contracts
- `POST /api/platform/billing/invoices/{id}/manual-payment`
- `POST /api/platform/billing/invoices/{id}/payment-link`
- `POST /api/platform/billing/subscriptions/{id}/activate-override`
- `POST /api/platform/billing/invoices/{id}/complimentary`
- `GET /api/platform/billing/payments/{id}/proof`

# 10. Required Frontend Changes
- None in Step 05 (UI in Step 13).

# 11. Permissions
- `Platform.Billing.Collect` (manual payments, payment links), `Platform.Billing.Override` (activation before collection, complimentary), `Platform.Billing.View` (proof download).

# 12. Validation Rules
- Manual payment amount `> 0`, valid `ManualPaymentMethod`, valid proof file type/size; mandatory `Reason` (`>= 10` chars or repo standard) for `Override` / `Complimentary`.

# 13. State Transitions
- `OnlinePaymentLink`: `Active -> Paid | Expired | Canceled`.
- `Invoice`: `Unpaid -> PartiallyPaid -> Paid` as manual/partial allocations are recorded.

# 14. Transaction Boundaries
- Manual payment + allocation + invoice update + receipt generation + optional subscription activation + `AuditLog` commit atomically. Failed DB commits must clean up orphaned proof files.

# 15. Concurrency Requirements
- Lock `Invoice` during manual collection to prevent concurrent admins from over-collecting or duplicating references.

# 16. Idempotency Requirements
- Reject duplicate `(ManualPaymentMethod, ExternalReference)` where provided; idempotency key on `RecordManualPaymentCommand`.

# 17. Security Requirements
- Proof attachments stored outside `wwwroot`, authorized via `Platform.Billing.View` only, sanitized filenames, no executable uploads.

# 18. Localization Requirements
- Localized EN/AR manual method names, override audit descriptions, and payment-link messages.

# 19. Error Handling
- `AppException.Validation`, `AppException.Conflict`, `AppException.Forbidden`.

# 20. Edge Cases
- Overpayment on manual payment (e.g., paid 1,100 EGP on 1,000 EGP invoice) allocates 1,000 EGP to invoice and routes 100 EGP to Account Credit (Step 10) or rejects until Step 10 is active.
- Zero-priced free plan creates `0.00` entitlement with no `Receipt` and no fake `Payment`.

# 21. Dependencies
- Steps 01–04.

# 22. Acceptance Criteria
- All 4 workflows operational at API/application layer; partial payments & proof uploads work safely; complimentary & free plans produce zero fake cash collections.

# 23. Automated Test Plan
- Integration tests for partial payments, payment link non-activation until paid, override reason enforcement, complimentary exclusion from collections, and proof upload security.

# 24. Regression Test Plan
- Existing `Tenants` and `Subscriptions` creation/renewal tests.

# 25. Expected Affected Files
- `Taboor_Application/Features/Billing/ManualBilling/`
- `Taboor_Infrastructure/Storage/BillingProofStorage.cs`
- `Taboor_API/Controllers/`

# 26. Explicitly Excluded Functionality
- Live Paymob gateway HTTP calls (Step 06), Tenant self-service payment links UI.

# 27. Unresolved Decisions
- `PD-08`: Final route/entity names.

# 28. External Blockers
- None for manual workflows; online payment link execution depends on Step 06 gateway.

# 29. Implementation Checklist
- [ ] Implement manual payment recording & partial allocations
- [ ] Implement private proof storage
- [ ] Implement admin activation-before-collection override + audit
- [ ] Implement online payment link entity & complimentary handling
- [ ] Write unit & integration tests

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Next Step:** Step 06 — Paymob Integration.
