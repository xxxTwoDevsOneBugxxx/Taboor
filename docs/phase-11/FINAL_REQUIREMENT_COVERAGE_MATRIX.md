# Taboor — Phase 11 Requirement Coverage Matrix

| Step | Core Capabilities | Migration | Verification | Status |
|---|---|---|---|---|
| 01 | Provider-independent billing domain, Test/Live isolation, composite FKs, SQL 2627/4060 hardening | `AddBillingArchitectureFoundationPhase11` + Round 1 & 2 | 42/42 Foundation/Settings/Invoices/Perms | `READY FOR REVIEW` |
| 02 | `BillingSettings`, `MaxPaymentRetryAttempts = null`, `ActivateLiveBillingEnvironment`, encrypted credentials | `AddBillingSettingsAndPermissionsPhase11` | Included in 42/42 | `READY FOR REVIEW` |
| 03 | Draft/Issue/Void invoices, sequential numbering, allocation-backed receipts, EN/AR PDFs | `AddBillingInvoicesAndReceiptsPhase11` | Included in 42/42 | `READY FOR REVIEW` |
| 04 | `WebhookEventLog`, `PaymentGatewayRegistry`, `PaymentConfirmationProcessor`, `/api/platform/billing/payments` | `AddBillingPaymentEnginePhase11` | `BillingPaymentEngineTests` (6/6) | `READY FOR REVIEW` |
| 05 | `OnlinePaymentLink`, `BillingProofStorage`, manual payment + proof upload, complimentary, override | `AddBillingManualBillingPhase11` | `BillingManualBillingTests` (2/2) | `READY FOR REVIEW` |
| 06 | `PaymobHmacVerifier`, `PaymobPaymentGatewayProvider`, `PaymobWebhookController`, gateway test & result | — | `BillingPaymobTests` (2/2) | `READY FOR REVIEW` |
| 07 | `TenantPaymentMethod`, masked DTOs, filtered unique default index, backup/remove | `AddBillingPaymentMethodsPhase11` | `BillingPaymentMethodsTests` (2/2) | `READY FOR REVIEW` |
| 08 | `SubscriptionBillingConsent`, `GracePeriodEndsAtUtc`, `SubscriptionAccessPolicy`, renewal extension | `AddBillingSubscriptionLifecyclePhase11` | `BillingSubscriptionLifecycleTests` (2/2) | `READY FOR REVIEW` |
| 09 | `ScheduledPlanChange`, `PriceChangeNotice` (>=30d), paid upgrade with compensating offer | `AddBillingSubscriptionChangesPhase11` | `BillingSubscriptionChangesTests` (2/2) | `READY FOR REVIEW` |
| 10 | `S01-MED-002` allocation-provenance refunds, credit notes, `PD-03`, concurrent credit ledger | — | `BillingRefundsAndCreditsTests` (2/2) | `READY FOR REVIEW` |
| 11 | `PaymentDispute` (chargeback fee separated), `ReconciliationRun` & discrepancies | `AddBillingDisputesAndReconciliationPhase11` | `BillingDisputesAndReconciliationTests` (2/2) | `READY FOR REVIEW` |
| 12 | `BillingScheduledJob`, `BillingAutomationBackgroundService` (`sp_getapplock`, `PD-13`), Jobs Monitor | `AddBillingAutomationJobsPhase11` | `BillingAutomationJobsTests` (1/1) | `READY FOR REVIEW` |
| 13 | Collapsible `/billing/*` sidebar, 8 admin pages, EN/AR translations | — | `tsc=0`, `eslint=0`, `vitest=3/3`, `vite build=0` | `READY FOR REVIEW` |
| 14 | `GET /api/platform/billing/overview` & `BillingOverviewPage` | — | `dotnet build=0`, `vitest=3/3` | `READY FOR REVIEW` |
| 15 | Cross-step verification, EF pending check, NuGet/npm checks, power restoration | — | Verified | `READY FOR REVIEW` |
