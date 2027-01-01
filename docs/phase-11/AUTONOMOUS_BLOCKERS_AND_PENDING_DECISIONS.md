# Taboor — Phase 11 Autonomous Blockers & Pending Owner Decisions

> **Rule:** Never invent financial business policies or silently mark unresolved items complete. Record every blocker, its impact, and what continues independently.

| ID / Item | Category | Affected Steps | Description & Options | Safe Interim Behavior |
|---|---|---|---|---|
| `PD-01` | Financial Business Decision | Step 09 | Exact Smart Upgrade Offer remaining-value formula & validity rules | Extensible offer-override hook; block unapproved formula execution |
| `PD-02` | Financial Business Decision | Step 09 | Standard non-offer upgrade pricing/proration behavior | Block unapproved immediate proration; support scheduled end-of-term changes |
| `PD-03` | Financial Business Decision | Step 10 | Historical full-refund entitlement handling when a newer paid subscription exists | Preserve financial refund; block ambiguous historical entitlement cancellation |
| `PD-04` | Legal / Tax Blocker | Steps 02–03, 14 | Applicable VAT/tax rates & Egyptian ETA e-invoicing compliance | `TaxEnabled = true` and `IsTaxInclusive = false` blocked (`409`) |
| `PD-05` | Financial Business Decision | Step 14 | Exact Gross vs. Net Collections formula (fees, tax, chargebacks, credit notes) | Report raw verified aggregations separately with explicit labels |
| `PD-06` | Financial Business Decision | Steps 10, 14 | Account credit source accounting distinction in reports | Track `SourceType` on ledger entries; separate from cash collections |
| `PD-09` | Deployment / Domain | Step 06 | Final production domain & `/api/webhooks/paymob` / `/billing/payment-result` URLs | Use relative routes + local signed webhook test fixtures |
| `PD-11` | Financial Business Decision | Steps 08, 12 | Maximum automatic payment retry count (`MaxPaymentRetryAttempts = null`) | `null` never treated as unlimited; auto-retry execution blocked until configured |
| `PD-13` (`S02-MED-002`) | Policy Gate | Step 12 | Mandatory notification event classification, defaults, and nullable channel semantics | Configurable catalog & dry-run/test sink; no live customer sends |
| `S02-INFO-001` | Production Release Gate | Step 15 / Prod | MonsterASP Data Protection key-ring path, ACLs, recycle & multi-worker verification | Preserved `SetApplicationName("Taboor")` & purpose string |
