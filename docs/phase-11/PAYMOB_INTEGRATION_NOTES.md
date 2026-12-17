# Taboor — Phase 11: Paymob Integration Notes

> **Provider Status:** Initial payment gateway candidate under evaluation (`PENDING PROVIDER CONFIRMATION`).  
> **Production Readiness:** Merchant onboarding is **not** completed; Taboor has **not** publicly launched. Do **not** assume production approval or recurring enablement.

---

## 1. Known Test Configuration (Non-Secret Metadata Only)

| Setting | Value |
|---|---|
| Environment | Test Mode (Sandbox) |
| Merchant ID | `1255704` |
| Test Card Integration ID | `6052506` |
| Test MOTO Integration ID | `6114054` (confirmed created by Paymob Integration Support) |
| Card iFrame ID | `1096362` |
| Installment iFrame ID | `1096361` |
| Currency | `EGP` |
| Sandbox Testing Fees | No fees (confirmed by Paymob Integration Support) |

- **Reported Integration Type:** VPC
- **Automatic Callback Configuration:** Reported as disabled
- **Support Follow-Up:** Paymob Integration Support confirmed Test MOTO Integration ID `6114054` creation and zero Sandbox testing fees, and requested a screenshot of the reported error through the support chat for further investigation.
- **Currently Supplied Paymob-Hosted Callback URLs:**
  - Webhook URL: `https://accept.paymobsolutions.com/api/acceptance/post_pay`
  - Redirect URL: `https://accept.paymobsolutions.com/api/acceptance/post_pay`
  - *(These are Paymob-hosted test defaults, not final Taboor endpoints.)*

---

## 2. Proposed Taboor Callback Endpoints (`PENDING DECISION` / Deployment Config)

- **Webhook Endpoint:** `/api/webhooks/paymob` (`[AllowAnonymous]`, HMAC-verified, idempotent)
- **Payment Result Redirect Route:** `/billing/payment-result` (communicates status to UI only; **never** authorizes activation or records financial collection)
- Final public domain and live callback URLs remain `PENDING DECISION` until deployment configuration is finalized.

---

## 3. Mandatory Security & Secret-Management Rules

1. **Zero Secrets in Repo/Docs/Logs:** Never store API keys, HMAC secrets, secret keys, or raw gateway credentials in source code, Git, Markdown files, frontend bundles, logs, or test fixtures.
2. **Storage & Masking:** Use environment variables / `appsettings.production.json` (via CI secrets), .NET User Secrets in development, and encrypted DB credential storage if gateway settings are admin-managed. Always mask secrets in UI/API responses.
3. **Credential Rotation:** Any previously shared Paymob test/sandbox secrets **must be rotated** prior to production use.
4. **Test vs. Live Isolation:** Strictly isolate Test Mode and Live Mode transactions; Test transactions must never appear in real financial collections or reports.

---

## 4. `PENDING PROVIDER CONFIRMATION` Checklist

Paymob support has routed Taboor's inquiry to the specialized team. Do **not** implement unconfirmed recurring behavior based on one-time Test Mode checkout success:

- [x] Test MOTO Integration ID availability (`6114054` confirmed created in Sandbox; recurring/MIT capability still unconfirmed)
- [ ] Recurring payment enablement & Subscription API availability
- [ ] Saved card tokenization & merchant-initiated charging (MIT)
- [ ] Card verification (zero-amount / small auth) without subscription collection
- [ ] Backup payment method charging support
- [ ] Recurring webhook payload structure & retry behavior
- [ ] Automatic payment retry behavior vs. merchant-triggered retries
- [ ] **Calendar Billing Compatibility:** Confirm whether Paymob recurring schedules only support fixed day counts (e.g., `30` or `360` days) vs. Taboor's `AddMonths(1)` / `AddYears(1)` calendar billing
- [ ] Dispute / chargeback webhook & API capabilities
- [ ] Production merchant onboarding requirements & live activation

---

## 5. Alternative Provider Research Note

- **Kashier:** Sandbox testing previously demonstrated an `UNSCHEDULED` token charge, while recurring agreement enablement remains a separate provider requirement. Kashier has **not** been selected as the initial provider; do not implement a second gateway merely because sandbox token charging succeeded.
