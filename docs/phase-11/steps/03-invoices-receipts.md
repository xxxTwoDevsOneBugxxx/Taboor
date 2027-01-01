# 1. Step Title
Step 03 — Invoices & Receipts

# 2. Objective
Implement immutable Invoices, Invoice Line Items, Payment Receipts, Credit Notes, atomic sequential document numbering, and bilingual EN/AR (LTR/RTL) Taboor-branded PDF generation.

# 3. Implementation Status
`READY FOR REVIEW`

> **Implementation & Audit Notes (2026-12-17):** Implemented `BillingDocumentSequence` + `sp_getapplock` allocator (`TEST-` prefix isolation, strict platform timezone validation, Live creation/issuance blocked), `InvoiceFinancialCalculator`, `InvoiceDueDatePolicy` (7-day manual default), `BillingInvoice` / `BillingReceipt` / `BillingCreditNote` snapshots, `IBillingDocumentIssuanceService` (allocation-derived `IssueReceiptAsync`, mandatory `Confirmed` `refundId` + original-invoice allocation verification for `IssueCreditNoteAsync`, atomic audit logging via `saveChanges: false`, canonical lock ordering), `ApplicationDbContext` `SaveChanges` / `SaveChangesAsync` immutability & issued-invoice deletion guard (protecting issued/void/zero-value invoices even without dependent records; `ExecuteDeleteAsync`/raw SQL remains outside EF change-tracker scope), SHA-256 `RequestFingerprint` idempotency conflict checks, `Platform.Billing.Override` guard on draft discounts, `Draft -> Void` block & `Void` guards, `TaxEnabled`/`!IsTaxInclusive` operational blocks (`PD-04`/`D-08`), EN/AR `SkiaSharp.HarfBuzz` `BillingDocumentPdfGenerator` (official Taboor vector mark, deterministic `[LTR numeric] [currency]` `DrawMoneyText`, `DRAFT`/`VOID` stamps, complimentary/free-plan callout without implying collection, Arabic payment-method localization, 15 final sample PDFs + ZIP in `artifacts/phase-11-step-03-pdf-samples-final/`), `/api/platform/billing/{invoices,receipts,credit-notes}` controllers, and migration `20261217111735_AddBillingInvoicesAndReceiptsPhase11`. `PD-04` legal/tax certification and MonsterASP runtime PDF verification remain open.

# 4. Approved Business Requirements
- Invoice statuses: `Draft`, `Unpaid`, `PartiallyPaid`, `Paid`, `Overdue`, `Void`.
- Required invoice data: unique invoice number, tenant ID, business billing info snapshot, subscription ref, line items, billing period, issue/due dates, currency, subtotal, discounts, tax breakdown, total, amount paid, outstanding balance, adjustments.
- **Immutability:** Issued invoices preserve historical commercial terms and cannot be silently edited, deleted, or recalculated from current plan prices. Corrections use Void or linked Credit Notes. Failed payments must not auto-void invoices. Refunds remain separate events.
- **Receipts:** Generated only for actual confirmed collections (never for unpaid invoices or complimentary subscriptions).
- **PDFs:** Bilingual EN/AR, LTR/RTL, Taboor-branded, respecting currency/date formatting; no unverified statutory e-invoicing claims.

# 5. Verified Existing Repository State
- `SkiaSharp` (`3.119.0`) + `SkiaSharp.HarfBuzz` (`3.119.0`) with `Tajawal` Arabic shaping are already licensed (MIT) and used by `Taboor_Infrastructure` for PDF exports (`AGENTS.md` L424).
- `platform-format.ts` and `ReportDateRangeResolver` establish `Africa/Cairo` / platform-configured formatting conventions.

# 6. Proposed Implementation Architecture
- Domain entities: `Invoice`, `InvoiceLineItem`, `Receipt`, `CreditNote` with `private set;` and state-transition methods.
- Concurrency-safe sequential numbering service (SQL sequence or `Serializable`/`UPDLOCK` counter table per document type/year) to guarantee gap-free or unique numbers without race conditions.
- PDF generator reusing `SkiaSharp` + `SkiaSharp.HarfBuzz` (`Tajawal` + `Inter`) streamed synchronously with `PlatformBranding` identity.

# 7. Required Database Changes
- Tables: `Invoices`, `InvoiceLineItems`, `Receipts`, `CreditNotes`, and `BillingDocumentSequences` (with unique indexes on `InvoiceNumber`, `ReceiptNumber`, `CreditNoteNumber`).

# 8. Required Backend Changes
- Commands/Queries under `Taboor_Application/Features/Billing/Invoices/`, `Receipts/`, `CreditNotes/`: `CreateDraftInvoice`, `IssueInvoice`, `VoidInvoice`, `CreateCreditNote`, `GetInvoices`, `GetInvoiceById`, `DownloadInvoicePdf`, `DownloadReceiptPdf`, `DownloadCreditNotePdf`.

# 9. Required API Contracts
- `GET /api/platform/billing/invoices`, `GET /api/platform/billing/invoices/{id}`, `POST /api/platform/billing/invoices`, `POST /api/platform/billing/invoices/{id}/issue`, `POST /api/platform/billing/invoices/{id}/void`, `GET /api/platform/billing/invoices/{id}/pdf`, `GET /api/platform/billing/receipts/{id}/pdf`, `POST /api/platform/billing/credit-notes`, `GET /api/platform/billing/credit-notes/{id}/pdf`.

# 10. Required Frontend Changes
- None in Step 03 (consumed in Step 13 UI).

# 11. Permissions
- `Platform.Billing.View` (read/PDF download), `Platform.Billing.ManageInvoices` (create/issue/void/credit notes), `Platform.Billing.Export`.

# 12. Validation Rules
- `Total == Subtotal - Discounts + TaxAmount` (`>= 0`); `AmountPaid <= Total` (overpayments routed to Account Credit in Step 10); cannot void an invoice with unreversed collections without credit note/refund rules.

# 13. State Transitions
- `Draft -> Unpaid` (on Issue) | `Void`
- `Unpaid -> PartiallyPaid | Paid | Overdue | Void`
- `PartiallyPaid -> Paid | Overdue | Void` (if adjusted)
- `Overdue -> PartiallyPaid | Paid | Void`
- `Paid` & `Void` are terminal for collection (refunds/credit notes attach separately).

# 14. Transaction Boundaries
- Invoice issuance + sequence allocation + `AuditLog` commit in a single transaction.

# 15. Concurrency Requirements
- `ConcurrencyStamp` on `Invoice`; atomic sequence increment preventing duplicate document numbers under parallel requests.

# 16. Idempotency Requirements
- Issuing an already-issued invoice or generating a receipt for the same confirmed payment allocation is idempotent.

# 17. Security Requirements
- Tenant isolation for future Tenant Panel endpoints; Platform Admin endpoints enforce `Platform.Billing.*`; PDFs never expose gateway secrets.

# 18. Localization Requirements
- Full EN/AR PDF templates with RTL layout mirroring (`Tajawal` font) and localized line-item descriptions.

# 19. Error Handling
- `409 Conflict` on illegal state transitions (e.g., editing an issued invoice) or stale `ConcurrencyStamp`.

# 20. Edge Cases
- Zero-total (`0.00 EGP`) free/complimentary invoices must not generate a Receipt.
- Partial payments must reflect accurate `OutstandingBalance = Total - AmountPaid`.

# 21. Dependencies
- Steps 01–02.

# 22. Acceptance Criteria
- Unique sequential document numbers under concurrency, immutable issued invoices, accurate receipts only on confirmed collections, bilingual RTL/LTR PDFs verified.

# 23. Automated Test Plan
- Unit tests for state machine & tax-inclusive math; SQL Server LocalDB concurrency tests for numbering; PDF byte/header verification tests.

# 24. Regression Test Plan
- Existing `ExportsController` PDF tests and `dotnet test Taboor.slnx`.

# 25. Expected Affected Files
- `Taboor_Domain/Entities/` (`Invoice`, `InvoiceLineItem`, `Receipt`, `CreditNote`)
- `Taboor_Application/Features/Billing/`
- `Taboor_Infrastructure/Services/Billing/` (PDF generator)
- `Taboor_API/Controllers/PlatformBillingInvoicesController.cs` (or unified Billing controller)

# 26. Explicitly Excluded Functionality
- Statutory ETA e-invoicing submission (`PENDING DECISION`), customer-facing invoice UI.

# 27. Unresolved Decisions
- `PD-04`: Tax breakdown fields & legal invoice compliance requirements.

# 28. External Blockers
- Accounting/legal confirmation on invoice format & tax rules.

# 29. Implementation Checklist
- [x] Implement Invoice/Receipt/CreditNote entities & state machines
- [x] Implement atomic document numbering
- [x] Implement EN/AR SkiaSharp PDF generator
- [x] Write unit & SQL Server integration tests

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Next Step:** Step 04 — Payment Engine.
