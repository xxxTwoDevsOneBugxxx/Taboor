# Phase 11 — Step 05 Report: Manual Billing

**Status:** `READY FOR REVIEW`  
**Branch:** `feature/billing-system`  
**Date:** 2026-12-17  
**Migration:** `20261217142322_AddBillingManualBillingPhase11`  

## 1. Implemented Components
- **Domain:**
  - `OnlinePaymentLink` (`Taboor_Domain/Entities/Billing/OnlinePaymentLink.cs`) & `OnlinePaymentLinkStatus` (`Active`, `Used`, `Expired`, `Revoked`).
  - `BillingInvoice.MarkComplimentary(...)` & `TenantSubscription.ActivateByOverride(...)`.
- **Application & Infrastructure:**
  - `IBillingProofStorage` / `BillingProofStorage` (`App_Data/BillingProofs/`) with extension/MIME validation (`pdf`, `png`, `jpg`, `jpeg`, `webp`), 10 MB limit, and path-traversal protection.
  - `RecordManualPaymentCommand` (supports partial payments when enabled, proof upload, idempotency keys, allocation-backed receipt issuance via `IPaymentConfirmationProcessor`).
  - `CreateOnlinePaymentLinkCommand` (cryptographic URL-safe token, configurable expiry, optional gateway checkout link).
  - `MarkInvoiceComplimentaryCommand` (requires `Platform.Billing.Override` + mandatory reason; voids unpaid invoice & issues zero-value `Complimentary` settlement invoice without artificial receipts, preserving `EnforceBillingDocumentImmutability`).
  - `ActivateSubscriptionOverrideCommand` (requires `Platform.Billing.Override` + mandatory reason; records `AdminActivationOverride` term history + audit log).
  - `GetPaymentProofQuery` for streaming stored payment proofs.
- **API:**
  - `POST /api/platform/billing/invoices/{id}/manual-payment` (`multipart/form-data`)
  - `POST /api/platform/billing/invoices/{id}/payment-link`
  - `POST /api/platform/billing/invoices/{id}/complimentary`
  - `GET /api/platform/billing/payments/{id}/proof`
  - `POST /api/platform/billing/subscriptions/{id}/activate-override`

## 2. Verification Evidence
- `BillingManualBillingTests`: **2/2 passed** (partial manual payments with PNG proof upload + streaming, idempotency after `Paid`, payment links, `Platform.Billing.Override` enforcement, complimentary zero-receipt settlement, and `PastDue` subscription activation override).
