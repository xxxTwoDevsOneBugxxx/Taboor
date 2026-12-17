# 1. Step Title
Step 07 — Payment Methods

# 2. Objective
Implement tokenized, provider-referenced saved payment method infrastructure per tenant (multiple cards, default selection, optional backup method, expiration tracking/reminders) without storing raw card credentials.

# 3. Implementation Status
`NOT STARTED`

# 4. Approved Business Requirements
- Support multiple saved payment methods per tenant, adding/removing methods, changing default method, optional backup payment methods, expiration tracking, and expiration reminders.
- Store only non-sensitive metadata: Provider, Token reference, Card brand, Last 4 digits, Expiration month/year, Default status, Active status.
- **Never store full PAN, CVV, or raw card credentials.**
- **Backup Payment Methods:** May only be charged when explicitly authorized by customer, supported by provider, original payment outcome is definitively `Failed` (not `Unknown`), and duplicate-charge prevention is enforced. Never auto-charge every saved card on failure.
- Backend capabilities only in Phase 11 (Tenant UI is deferred).

# 5. Verified Existing Repository State
- Zero payment-method or tokenization entities exist in `Taboor_Domain`.

# 6. Proposed Implementation Architecture
- `TenantPaymentMethod` entity in `Taboor_Domain/Entities/` with `IsDefault`, `IsBackup`, `BackupAuthorized`, `ProviderKey`, `ProviderTokenReference`, `CardBrand`, `Last4`, `ExpMonth`, `ExpYear`, `IsActive`, `ConcurrencyStamp`.
- Application commands/queries under `Taboor_Application/Features/Billing/PaymentMethods/`, gated by provider capability `SupportsTokenization`.

# 7. Required Database Changes
- `TenantPaymentMethods` table with FK to `Tenants`, filtered unique index ensuring at most one `IsDefault = 1` active method per `(TenantId, Environment)`.

# 8. Required Backend Changes
- `RegisterTokenizedPaymentMethodCommand` (from verified provider callback), `SetDefaultPaymentMethodCommand`, `SetBackupPaymentMethodCommand`, `RemovePaymentMethodCommand`, `GetTenantPaymentMethodsQuery`.

# 9. Required API Contracts
- `GET /api/platform/billing/tenants/{tenantId}/payment-methods` (masked metadata only)
- `POST/PATCH/DELETE` administrative management endpoints as appropriate.

# 10. Required Frontend Changes
- Read-only masked payment methods list inside Platform Admin Tenant Billing History (Step 13/14). No Tenant Panel card-management UI.

# 11. Permissions
- `Platform.Billing.View` (masked metadata), `Platform.Billing.ManageGateways` / `Platform.Billing.Collect`.

# 12. Validation Rules
- `Last4` length == 4 digits; `ExpMonth` 1..12; `ExpYear >= currentYear`; cannot set `IsBackup = true` and `IsDefault = true` on the same record.

# 13. State Transitions
- `Active -> Expired` (when past `ExpYear/ExpMonth`) | `Removed` (soft-deactivated, preserving historical `Payment` FK references).

# 14. Transaction Boundaries
- Switching `IsDefault` clears previous default and sets new default atomically inside one transaction.

# 15. Concurrency Requirements
- `ConcurrencyStamp` + filtered unique index on `(TenantId, Environment) WHERE IsDefault = 1 AND IsActive = 1`.

# 16. Idempotency Requirements
- Deduplicate repeated tokenization callbacks by `(ProviderKey, ProviderTokenReference)`.

# 17. Security Requirements
- Zero PAN/CVV fields in domain, DTOs, logs, or audit snapshots; `ProviderTokenReference` redacted in audit logs.

# 18. Localization Requirements
- EN/AR card status & expiration reminder strings.

# 19. Error Handling
- `AppException.Validation` / `AppException.Conflict` when provider does not support tokenization (`PENDING PROVIDER CONFIRMATION`).

# 20. Edge Cases
- Removing a default payment method when auto-renew is active must warn/clear default safely without corrupting past payment records.
- Backup method must never be charged if primary payment is `Unknown`.

# 21. Dependencies
- Steps 01, 04, 06; Paymob tokenization confirmation.

# 22. Acceptance Criteria
- Tokenized metadata persistence, single-default constraint, explicit backup-charge authorization flags, and zero PAN/CVV storage verified.

# 23. Automated Test Plan
- Unit & SQL Server integration tests for single-default uniqueness, expiration detection, backup-charge guard (`Failed` vs `Unknown`), and audit redaction.

# 24. Regression Test Plan
- Full `dotnet test Taboor.slnx`.

# 25. Expected Affected Files
- `Taboor_Domain/Entities/TenantPaymentMethod.cs`
- `Taboor_Application/Features/Billing/PaymentMethods/`
- `Taboor_Infrastructure/Configurations/TenantPaymentMethodConfiguration.cs`

# 26. Explicitly Excluded Functionality
- Tenant-facing payment method UI; unconfirmed Paymob MIT/CIT live charging.

# 27. Unresolved Decisions
- `PD-07`: Future Tenant Owner vs. Admin payment-method permissions.

# 28. External Blockers (`PENDING PROVIDER CONFIRMATION`)
- Paymob tokenization, card verification without collection, saved-card charging, and backup-method charging support.

# 29. Implementation Checklist
- [ ] Create `TenantPaymentMethod` entity & EF config
- [ ] Implement tokenization registration & default/backup commands
- [ ] Enforce backup-charge safety guards
- [ ] Write unit & SQL Server concurrency tests

# 30. Completion Report Template
- **Status / Files / Migrations / Tests / Next Step:** Step 08 — Subscription Billing Lifecycle.
