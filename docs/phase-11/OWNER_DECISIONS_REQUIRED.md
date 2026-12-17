# Taboor — Owner Decisions & External Confirmations Required

1. **Paymob Sandbox & Production Credentials (Step 06):**
   - Provide Paymob Sandbox `ApiKey` and `HmacSecret` via `.NET User Secrets` or encrypted gateway credentials (`PUT /api/platform/billing/gateways/{id}/credentials`) to execute live HTTP sandbox checkout/inquiry tests against `accept.paymob.com`.
   - Confirm Paymob recurring/MOTO/tokenization/refund/dispute API capabilities (`PENDING PROVIDER CONFIRMATION`) before enabling those capability flags on `PaymentGateway`.
2. **`PD-13` — Maximum Payment Retry Attempts (Steps 02 & 12):**
   - Approve a specific integer `MaxPaymentRetryAttempts` (currently `null` by design so automated retry charges cannot execute an unapproved policy).
3. **`S02-MED-002` — Billing Notification Catalog (Step 12):**
   - Review and approve mandatory vs. optional status and default delivery channels for the 19 billing notification events.
4. **Live Environment Activation (`PD-09`, `PD-04`):**
   - Confirm final public domain, live Paymob callback URLs, legal/tax compliance (`TaxEnabled`, `IsTaxInclusive`, `TaxRegistrationNumber`), and explicit `ActivateLiveBillingEnvironment` authorization before enabling `BillingEnvironment.Live`.
