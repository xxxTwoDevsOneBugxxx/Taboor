# 1. Step Title
Step 12 — Automation & Notifications

# 2. Objective
Implement durable, MonsterASP/IIS-compatible database-backed Billing Job orchestration (with startup catch-up, `sp_getapplock`, retry tracking, and Platform Admin Jobs Monitor) and configurable Billing Notification events across Web in-app, Email, and future Mobile Push architecture.

# 3. Implementation Status
`NOT STARTED`

# 4. Approved Business Requirements
- **Hosting Reality (MonsterASP Shared IIS):** App pools recycle when idle; background workers cannot guarantee exact-time execution while stopped; never require Redis or a separate worker service unless separately approved; prepare clean migration path to dedicated workers.
- **Durable Operations:** Upcoming renewals, renewal payment attempts, failed payment retries (24h), grace period expiration (3d), trial expiration, scheduled plan changes, subscription expiration, reconciliation, notification delivery, recovery of interrupted operations.
- **Billing Jobs Monitor:** Platform Admin visibility into Scheduled, Pending, Running, Completed, Failed operations, retry attempts, next/last execution, and safe failure messages (never log secrets).
- **Notification Events:** Renewal (7d, 1d before), Trial (3d, 1d before), Payment (success, failure, retry attempts), Grace Period (24h before expiration), Subscription (expiration, cancellation, scheduled/executed plan change, 30d price change notice), Financial Docs (invoice issued, receipt available, refund confirmed), Payment Methods (upcoming card expiry), Admin Events (disputes, chargebacks, reconciliation discrepancies, automation failures).
- **Channels:** Web in-app, Email, and Mobile Push architecture (implement only Platform Admin & backend scope; no Tenant Panel notification screens or mobile apps).
- **Mandatory Pre-Step 12 Acceptance Gate (`S02-MED-002` — Deferred Audit Finding):** Before notification delivery is implemented, complete owner review of the 19-event catalog, obtain owner approval for mandatory vs. optional events and default channels, define nullable channel semantics (null must never be treated as enabled), enforce at least one active delivery channel on mandatory events in domain/validators/persistence, and add full domain/validator/persistence/delivery tests.

# 5. Verified Existing Repository State
- All 5 existing `BackgroundService`s (`SubscriptionLifecycleBackgroundService`, `PlatformOperationsBackgroundService`, etc.) use `sp_getapplock` + startup catch-up + bounded batches.
- `NotificationService` (`Phase 9`) handles `PlatformNotification` + `NotificationPreference` + SignalR + EmailTemplate (`Phase 10`).

# 6. Proposed Implementation Architecture
- `BillingScheduledJob` table (`JobType`, `TargetEntityId`, `ScheduledForUtc`, `Status`: Scheduled/Pending/Running/Completed/Failed, `AttemptCount`, `MaxAttempts`, `NextRetryAtUtc`, `LastErrorSafe`, `LockedByInstance`, `LockedAtUtc`, `IdempotencyKey`).
- `BillingAutomationBackgroundService` using `sp_getapplock` (`Taboor_BillingAutomationSweep`) with startup catch-up and stale-lock recovery (for jobs interrupted by IIS recycle).
- Register Billing notification events in Phase 10's Notification Registry & Email Template catalog (`EmailTemplate`).

# 7. Required Database Changes
- `BillingScheduledJobs` table with indexes on `(Status, ScheduledForUtc)` and unique `IdempotencyKey`.

# 8. Required Backend Changes
- `BillingJobDispatcher` / `BillingAutomationBackgroundService`, manual retry/recovery command (`RetryBillingJobCommand`), `GetBillingJobsQuery`, and Billing notification event publishers.

# 9. Required API Contracts
- `GET /api/platform/billing/jobs`, `GET /api/platform/billing/jobs/summary`, `POST /api/platform/billing/jobs/{id}/retry`.

# 10. Required Frontend Changes
- Billing Automation Jobs Monitor page in Step 13 UI.

# 11. Permissions
- `Platform.Billing.View`, `Platform.Billing.Override` (manual job retry/recovery).

# 12. Validation Rules
- Prevent duplicate job scheduling via `IdempotencyKey` (e.g. `Renewal7dReminder:{SubId}:{EndDate:yyyyMMdd}`).

# 13. State Transitions
- `Scheduled -> Pending -> Running -> Completed | Failed` (`Failed -> Scheduled` on retry; interrupted `Running` jobs past lease timeout recover to `Pending`).

# 14. Transaction Boundaries
- Job claim + execution + completion update commit cleanly; external gateway HTTP calls must not hold DB locks across network I/O.

# 15. Concurrency Requirements
- `sp_getapplock` + atomic lease claim (`ExecuteUpdateAsync`) preventing overlapping worker execution across restarts/instances.

# 16. Idempotency Requirements
- Every job handler is idempotent even if executed twice after an IIS crash mid-sweep.

# 17. Security Requirements
- Sanitize `LastErrorSafe` so gateway secrets/tokens/PII never enter job logs or UI.

# 18. Localization Requirements
- EN/AR billing email templates & in-app notification templates.

# 19. Error Handling
- Exponential/24h retry backoff with dead-letter `Failed` state triggering admin alert.

# 20. Edge Cases
- IIS process killed mid-job: stale `Running` lease is detected on next startup catch-up and safely recovered without double-charging.

# 21. Dependencies
- Steps 01–11.

# 22. Acceptance Criteria
- Durable DB job queue survives simulated restarts; stale locks recover idempotently; all billing notification events registered; zero secrets in logs.

# 23. Automated Test Plan
- Integration tests for startup catch-up, stale-lock recovery, `IdempotencyKey` deduplication, notification suppression/mandatory security handling.

# 24. Regression Test Plan
- Existing `NotificationService` and `SubscriptionLifecycleBackgroundService` tests.

# 25. Expected Affected Files
- `Taboor_Domain/Entities/BillingScheduledJob.cs`
- `Taboor_Infrastructure/Services/Billing/BillingAutomationBackgroundService.cs`
- `Taboor_Application/Features/Billing/Automation/`

# 26. Explicitly Excluded Functionality
- Redis/Hangfire external brokers unless approved; Tenant Panel notification UI; live Mobile Push delivery.

# 27. Unresolved Decisions
- None (except provider retry behavior `PENDING PROVIDER CONFIRMATION`).

# 28. External Blockers
- Paymob recurring retry behavior (`PENDING PROVIDER CONFIRMATION`).

# 29. Implementation Checklist
- [ ] Implement `BillingScheduledJob` & stale-lock recovery
- [ ] Implement `BillingAutomationBackgroundService` (`sp_getapplock`)
- [ ] Register Billing notification events & EN/AR templates
- [ ] Expose Jobs Monitor API & manual retry

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Next Step:** Step 13 — Platform Admin UI.
