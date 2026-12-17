# Phase 11 — Step 12 Report: Automation & Notifications

**Status:** `READY FOR REVIEW` (`S02-MED-002` notification delivery & `PD-13` retry execution remain gated on owner approval)  
**Branch:** `feature/billing-system`  
**Date:** 2026-12-17  
**Migration:** `20261217144406_AddBillingAutomationJobsPhase11`  

## 1. Implemented Components
- **Domain & Database:** `BillingScheduledJob` (`Scheduled`, `Pending`, `Running`, `Completed`, `Failed`) with `IdempotencyKey` unique index, `AttemptCount`, `MaxAttempts`, `LockedByInstance`, `LockedAtUtc`, and `LastErrorSafe`.
- **Worker (`BillingAutomationBackgroundService`):**
  - MonsterASP/IIS-safe `sp_getapplock` (`Taboor_BillingAutomationSweep`) with attached EF transaction.
  - Startup catch-up, stale `Running` lease recovery (`> 10 min`), bounded batch execution (`25`).
  - Enforces **`PD-13`**: when `MaxPaymentRetryAttempts` is `null`, `PaymentRetry` jobs never execute automated charges and fail safely with a `PD-13` message.
  - Executes `GracePeriodExpiration` and `ScheduledPlanChangeExecution` (re-checking `SubscriptionPlanChangeEvaluator`).
- **API:** `PlatformBillingJobsController` (`GET /api/platform/billing/jobs`, `GET /api/platform/billing/jobs/summary`, `POST /api/platform/billing/jobs/{id}/retry`).

## 2. Verification Evidence
- `BillingAutomationJobsTests`: **1/1 passed** (`sp_getapplock` sweep, `PD-13` null-retry guard, `GracePeriodExpiration` expiring `PastDue` subscription, Jobs summary & retry endpoints).
